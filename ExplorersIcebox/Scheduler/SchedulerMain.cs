using ExplorersIcebox.Enums;
using ExplorersIcebox.Scheduler.Tasks;
using ExplorersIcebox.Util;
using ExplorersIcebox.Planner;
using static ExplorersIcebox.Enums.IceBoxState;

namespace ExplorersIcebox.Scheduler;

internal static class SchedulerMain
{
    internal static IceBoxState State = Idle;
    internal static bool EnablePlugin()
    {
        IslandHelper.LoopCounter = 0;
        State = Start;
        return true;
    }
    internal static bool DisablePlugin()
    {
        PlannerRun.Reset();
        IslandHelper.LoopCounter = 0;
        P.taskManager.Abort();
        Task_SellItems.Reset();
        State = Idle;
        Safe(() => P.navmesh.Stop());
        return true;
    }

    internal static void Tick()
    {
        if (State == IceBoxState.Planning)
        {
            PlannerRun.Tick();
            return;
        }
        if (Throttles.GenericThrottle && P.taskManager.NumQueuedTasks == 0 && State != Idle)
        {
            switch (State)
            {
                case Start:
                    Task_ReturnToBase.Enqueue();
                    break;
                case CheckSell:
                    Task_SellCheck.Enqueue();
                    break;
                case SellToNpc:
                    Svc.Log.Information("NPC Sell State Active");
                    Task_SellItems.Enqueue();
                    break;
                case LeavingSellNpc:
                    break;
                case RunRoute:
                    Svc.Log.Information("Run Route State");
                    Task_GatherLoop.Enqueue();
                    break;
                default:
                    Svc.Log.Information("Route has been completed, stopping");
                    DisablePlugin();
                    break;
            }
        }
    }
}
