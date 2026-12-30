using Dalamud.Interface.Utility.Raii;
using ExplorersIcebox.Scheduler;
using ExplorersIcebox.Util;
using System.Collections.Generic;

namespace ExplorersIcebox.Planner;

internal static class PlannerUi
{
    private static readonly string[] scopes = ["Next milestone", "Currently obtainable", "Full through rank 20"];
    private static long refresh;
    private static Island? island;
    private static Plan? preview;
    private static bool lastMode;

    private static void Save()
    {
        C.Save();
        refresh = 0;
    }

    internal static void Draw(bool progress)
    {
        if (PlannerRun.Active && ImGui.Button("Stop")) SchedulerMain.DisablePlugin();
        if (PlannerRun.Message.Length != 0) ImGui.TextWrapped(PlannerRun.Message);
        if (!PlannerRun.Available() || PlayerHelper.IsBetweenAreas)
        {
            island = null;
            ImGui.TextWrapped("Enter your own Island Sanctuary to read inventory and unlocks.");
            return;
        }
        try
        {
            if (island == null || preview == null || refresh <= Environment.TickCount64 || progress != lastMode)
            {
                island = PlannerRun.Read();
                preview = PlannerRun.Preview(island, progress, null);
                refresh = Environment.TickCount64 + 1000;
                lastMode = progress;
            }
        }
        catch (Exception e)
        {
            ImGui.TextWrapped("Could not read island requirements: " + e.Message);
            return;
        }

        ImGui.TextWrapped($"Flight {(island.Flight ? "unlocked" : "locked")}   " +
            $"Pasture tools {(island.PastureTools ? "done" : "needed")}   " +
            $"Crop tools {(island.CropTools ? "done" : "needed")}");
        using (ImRaii.Disabled(PlannerRun.Active))
        {
            if (progress) DrawMilestones(island);
            else
            {
                int n = C.StockTarget;
                ImGui.SetNextItemWidth(135);
                if (ImGui.InputInt("Global target", ref n))
                {
                    C.StockTarget = Math.Clamp(n, 0, 999);
                    Save();
                }
                ImGui.TextWrapped("Clear Use to exclude a material. Set an override to -1 to use the global target.");
            }

            if (!PlannerRun.Active)
            {
                ImGui.TextWrapped("Plan: " + preview.Summary);
                using (ImRaii.Disabled(preview.Route == null))
                    if (ImGui.Button("Start")) PlannerRun.Start(progress);
            }
            ImGui.TextWrapped("One loop at a time. Selling disabled.");
            DrawTable(preview.Rows, progress);
        }
    }

    private static void DrawMilestones(Island s)
    {
        int scope = Math.Clamp(C.ProgressScope, 0, 2);
        if (ImGui.BeginCombo("Requirements", scopes[scope]))
        {
            for (int i = 0; i < scopes.Length; i++)
                if (ImGui.Selectable(scopes[i], i == scope)) { C.ProgressScope = i; Save(); }
            ImGui.EndCombo();
        }
        var data = PlannerRun.Data;
        ImGui.TextWrapped($"Rank {s.Rank} / 20   " + data.Visions.GetValueOrDefault(s.Progress, "Unknown vision"));
        ImGui.TextWrapped($"Granary levels {string.Join(", ", s.Granaries)}    Workshop levels {string.Join(", ", s.Workshops)}");
        if (ImGui.IsItemHovered())
        {
            ImGui.BeginTooltip();
            ImGui.TextUnformatted("Paid levels, highest first. Zero means no building detected.\n" + s.FacilityDetails);
            ImGui.EndTooltip();
        }
        var outstanding = data.Steps(s, C.LandmarkChoices).Where(m => !m.Paid).ToList();
        var first = outstanding.FirstOrDefault(m => m.Cost.Count > 0);
        ImGui.TextWrapped(first == null ? "No unpaid material steps." : $"Next material step: R{first.Rank} {first.Name}");
        if (ImGui.CollapsingHeader("Remaining work and landmark choices"))
        {
            for (int i = 0; i < s.Landmarks.Length; i++)
            {
                if (s.Landmarks[i] != 0) continue;
                int choice = C.LandmarkChoices.GetValueOrDefault(i, Progression.Defaults[i]);
                if (!ImGui.BeginCombo($"Plot {i + 1}", data.Landmarks[choice])) continue;
                foreach (var (id, name) in data.Landmarks)
                    if (ImGui.Selectable(name, id == choice)) { C.LandmarkChoices[i] = id; Save(); }
                ImGui.EndCombo();
            }
            ImGui.TextWrapped("Choose planned landmarks for empty plots. Special landmarks may need extra unlocks. Crafting, quests, cowries and construction are manual. Repeatable feed and capture supplies excluded.");
            foreach (var m in outstanding)
                ImGui.TextWrapped($"R{m.Rank}   {m.Name}");
        }
    }

    private static void DrawTable(List<Material> rows, bool progress)
    {
        bool filter = progress && C.ProgressScope == (int)Scope.Obtainable;
        bool blocked(Material r) => r.Status is not ("Queued" or "Met");
        if (filter && rows.Any(blocked))
            ImGui.TextWrapped($"{rows.Count(blocked)} locked or unsupported materials hidden. Select Full to inspect.");
        if (!ImGui.BeginTable("Targets", progress ? 5 : 7, ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY)) return;
        ImGui.TableSetupScrollFreeze(1, 1);
        foreach (var title in new[] { "Material", "Owned", "Target", "Missing", "Status" }) ImGui.TableSetupColumn(title);
        if (!progress) { ImGui.TableSetupColumn("Use"); ImGui.TableSetupColumn("Override"); }
        ImGui.TableHeadersRow();
        foreach (var row in rows)
        {
            if (filter && blocked(row)) continue;
            int id = row.Id;
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            ImGui.TextUnformatted(ItemData.IslandItems.TryGetValue(id, out var item) ? item.ItemName :
                PlannerRun.Data.Names.GetValueOrDefault(id, $"Item {id}"));
            ImGui.TableNextColumn(); ImGui.Text($"{row.Owned}");
            ImGui.TableNextColumn(); ImGui.Text($"{row.Target}");
            ImGui.TableNextColumn(); ImGui.Text($"{row.Missing}");
            ImGui.TableNextColumn(); ImGui.TextUnformatted(row.Status);
            if (progress) continue;
            ImGui.TableNextColumn();
            bool use = !C.StockExcluded.Contains(id);
            if (ImGui.Checkbox($"##use{id}", ref use))
            {
                if (use) C.StockExcluded.Remove(id); else C.StockExcluded.Add(id);
                Save();
            }
            ImGui.TableNextColumn();
            int n = C.StockOverrides.GetValueOrDefault(id, -1);
            ImGui.SetNextItemWidth(110);
            if (ImGui.InputInt($"##amount{id}", ref n))
            {
                if (n < 0) C.StockOverrides.Remove(id); else C.StockOverrides[id] = Math.Min(n, 999);
                Save();
            }
        }
        ImGui.EndTable();
    }
}
