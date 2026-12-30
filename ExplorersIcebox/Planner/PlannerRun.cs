using ExplorersIcebox.Enums;
using ExplorersIcebox.IPC;
using ExplorersIcebox.Scheduler;
using ExplorersIcebox.Scheduler.Tasks;
using ExplorersIcebox.Util;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.MJI;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using System.Collections.Generic;
using Dalamud.Game.ClientState.Conditions;

namespace ExplorersIcebox.Planner;

internal static class PlannerRun
{
    private static Progression? data;
    internal static Progression Data => data ??= new(Svc.Data.Excel);
    internal static string Message { get; private set; } = "";
    internal static bool Active => SchedulerMain.State == IceBoxState.Planning;
    private static bool progression;
    private static Plan? last;
    private static bool pending;
    private static long deadline, settle;

    internal static unsafe bool Available()
    {
        var manager = MJIManager.Instance();
        return Svc.Objects.LocalPlayer != null && manager != null && manager->IsPlayerInSanctuary
            && manager->IslandState.CanEditIsland && manager->IslandState.CurrentRank > 0
            && InventoryManager.Instance() != null;
    }

    internal static unsafe Island Read()
    {
        var m = MJIManager.Instance();
        ref var state = ref m->IslandState;
        var s = new Island
        {
            Rank = state.CurrentRank, Progress = state.CurrentProgress, Village = state.VillageDevelopmentLevel,
            Cabin = state.CabinLevel, Farm = state.Farm.Level, Pasture = state.Pasture.Level,
            FarmCare = state.Farm.EligibleForCare != 0 || state.FarmDailyCareFee > 0,
            PastureCare = state.Pasture.EligibleForCare != 0 || state.PastureUnderCare || state.PastureDailyCareFee > 0,
            ZoneFlight = PlayerState.Instance()->CanFly || Svc.Condition[ConditionFlag.InFlight],
            Mount = PlayerState.Instance()->IsMountUnlocked(1) || Svc.Condition[ConditionFlag.Mounted],
            Dive = QuestManager.IsQuestComplete(2484)
        };
        s.ReadKeys(state.UnlockedKeyItems);
        foreach (int id in Data.Quests.Keys)
            if (QuestManager.IsQuestComplete((ushort)id)) s.Quests.Add(id);
        foreach (int id in ItemData.IslandItems.Keys)
            if (m->IsItemLocked((uint)id)) s.Locked.Add(id);

        // A placed building's level is a zero-based MJIBuilding subrow.
        for (int i = 0; i < s.Workshops.Length; i++)
        {
            var w = state.Workshops[i];
            s.Workshops[i] = Island.PlacedLevel(w.PlaceId, w.BuildingLevel, w.GlamourLevel);
        }
        for (int i = 0; i < s.Granaries.Length; i++)
        {
            var g = state.Granaries[i];
            s.Granaries[i] = Island.PlacedLevel(g.PlaceId, g.BuildingLevel, g.GlamourLevel);
            s.FacilityDetails += $"Granary {i + 1}: plot {g.PlaceId}, raw level {g.BuildingLevel}, appearance {g.GlamourLevel}, construction {g.UnderConstruction}\n";
        }
        for (int i = 0; i < s.Landmarks.Length; i++)
            s.Landmarks[i] = state.LandmarkIds[i];
        var models = m->BuildingPlacements.ToArray().Select(p => (uint)p.SgbId).ToArray();
        s.FacilityDetails += "Plot models: " + string.Join(", ", models);
        Data.ReadModels(s, models);
        return s;
    }

    private static int Owned(int id)
    {
        PlayerHelper.GetItemCount(id, out int count);
        return count;
    }

    internal static Plan Preview(Island s, bool progress, string? current) =>
        Planning.Build(Data, s, progress, C, EmbedRoutes, Owned, current, AtBase());

    private static bool AtBase() => PlayerHelper.GetDistanceToPlayer(IslandHelper.BaseStart) < 5;
    internal static void Start(bool progress)
    {
        if (SchedulerMain.State != IceBoxState.Idle || P.taskManager.IsBusy) return;
        Reset();
        progression = progress;
        SchedulerMain.State = IceBoxState.Planning;
        Message = "Checking inventory...";
        Tick();
    }

    internal static void Reset()
    {
        if (Active) Message = "Stopped.";
        pending = false;
        last = null;
        settle = 0;
    }

    private static void Stop(string why)
    {
        SchedulerMain.DisablePlugin();
        Message = why;
    }

    internal static void Tick()
    {
        try
        {
            long now = Environment.TickCount64;
            if (pending && now > deadline) { Stop("Route timed out."); return; }
            if (PlayerHelper.IsBetweenAreas) return;
            if (!Available()) { Stop("Your own island is required."); return; }
            if (P.taskManager.IsBusy || now < settle) return;
            if (pending) { Stop("Runner interrupted or timed out."); return; }
            if (last != null && !Planning.Advanced(last, Owned))
            {
                Stop("No target increased on " + last.Route + ". Check movement and unlocks.");
                return;
            }
            var island = Read();
            var plan = Preview(island, progression, last?.Route);
            if (plan.Route == null) { Stop(plan.Summary); return; }
            if (island.Progress < 3) { Stop("Unlock Gather mode in the first vision."); return; }
            if (!NavmeshIPC.Installed || !P.navmesh.IsReady()) { Stop("vnavmesh unavailable."); return; }

            bool approach = last?.Route != plan.Route;
            pending = true;
            if (approach && !AtBase())
            {
                deadline = now + 60000;
                Message = "Returning to base for " + plan.Route;
                Task_ReturnToBase.Enqueue(() =>
                {
                    pending = false;
                    last = null;
                });
                return;
            }

            deadline = now + 600000;
            last = plan;
            Message = "Gathering " + plan.Route;
            IslandHelper.CurrentRoute = new(plan.Route, EmbedRoutes.Routes[plan.Route]);
            Task_GatherLoop.EnqueueRoute(1, approach, () =>
            {
                pending = false;
                settle = Environment.TickCount64 + 1500;
                return true;
            });
        }
        catch (Exception ex)
        {
            Svc.Log.Error(ex, "Island planner stopped");
            Stop("Planner stopped: " + ex.Message);
        }
    }
}
