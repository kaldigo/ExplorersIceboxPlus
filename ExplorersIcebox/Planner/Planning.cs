using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ExplorersIcebox.Util;
using ExplorersIcebox.Config;
using static ExplorersIcebox.Util.PathCreation.RouteClass;

namespace ExplorersIcebox.Planner;

internal enum Scope { Next, Obtainable, Full }
internal record Recipe(int Yield, Dictionary<int, int> Inputs);
internal record Milestone(int Rank, string Name, Dictionary<int, int> Cost, bool Paid);
internal record Circuit(string Name, double Approach, double Seconds, Dictionary<int, int> Drops, string? Block);
internal record Material(int Id, int Owned, int Target, string Status)
{
    public int Missing => Math.Max(0, Target - Owned);
}
internal record Plan(List<Material> Rows, string? Route, string Summary);

internal static class Planning
{
    internal static Plan Build(Progression data, Island s, bool progress, GeneralConfig config,
        GatherRoutes embedded, Func<int, int> owned, string? current, bool atBase)
    {
        string? Lock(int id)
        {
            if (!progress && config.StockExcluded.Contains(id)) return "Excluded";
            if (!data.Tools.TryGetValue(id, out int key)) return "Manual / unsupported";
            // Pouch visibility can lag first gathering. Check the tool here
            // and let Measure enforce movement and area access per route.
            return key != 0 && !s.Keys.Contains(key) ? "Tool locked" : null;
        }
        var targets = progress
            ? Requirements(data.Steps(s, config.LandmarkChoices), (Scope)config.ProgressScope, data.Recipes, owned)
            : ItemData.IslandItems.Keys.ToDictionary(i => i, i => Math.Clamp(config.StockOverrides.GetValueOrDefault(i, config.StockTarget), 0, 999));
        var routes = embedded.Routes.Select(r => Measure(r.Key, r.Value, IslandHelper.BaseStart,
            s.Mount, s.Flight, s.Dive, s.Progress, id => Lock(id) == null)).ToList();
        return Choose(targets, owned, routes, Lock, current, atBase);
    }

    // Process each craft once, after all its parents. Shared inventory and batch
    // rounding must apply to the sum, even when parents have different depths.
    internal static Dictionary<int, int> Requirements(IEnumerable<Milestone> steps, Scope scope,
        Dictionary<int, Recipe> recipes, Func<int, int> owned)
    {
        var outstanding = steps.Where(s => !s.Paid && s.Cost.Count > 0).OrderBy(s => s.Rank);
        var need = new Dictionary<int, int>();
        foreach (var step in outstanding)
        {
            foreach (var (id, n) in step.Cost)
                need[id] = need.GetValueOrDefault(id) + n;
            if (scope == Scope.Next) break;
        }

        var ordered = new Stack<int>();
        var visiting = new HashSet<int>();
        var visited = new HashSet<int>();
        void Visit(int id)
        {
            if (!recipes.TryGetValue(id, out var recipe) || visited.Contains(id)) return;
            if (!visiting.Add(id)) throw new InvalidOperationException("Circular island recipe");
            foreach (var child in recipe.Inputs.Keys) Visit(child);
            visiting.Remove(id);
            visited.Add(id);
            ordered.Push(id);
        }
        foreach (var id in need.Keys) Visit(id);
        foreach (var id in ordered)
        {
            var recipe = recipes[id];
            need.Remove(id, out int count);
            int batches = (Math.Max(0, count - owned(id)) + recipe.Yield - 1) / recipe.Yield;
            if (batches == 0) continue;
            foreach (var (child, n) in recipe.Inputs)
                need[child] = need.GetValueOrDefault(child) + batches * n;
        }
        return need;
    }

    internal static Circuit Measure(string name, RouteUtil route, Vector3 start, bool mounted, bool flying,
        bool diving, int progress, Func<int, bool> unlocked)
    {
        var drops = new Dictionary<int, int>();
        string? block = null;
        double Travel(IEnumerable<InteractionUtil> legs, ref Vector3 position)
        {
            double seconds = 0;
            foreach (var leg in legs)
            {
                if (leg.Waypoints.Count == 0) block = "Invalid path";
                if ((leg.Mount || leg.Fly) && !mounted) block = "Mount locked";
                else if (leg.Fly && !flying) block = "Flight locked";
                foreach (var point in leg.Waypoints)
                {
                    if (point.Y < -5 && !diving) block = "Diving locked";
                    seconds += Vector3.Distance(position, point) / (leg.Fly ? 20 : leg.Mount ? 10 : 6);
                    position = point;
                }
            }
            return seconds;
        }

        var approach = Travel(route.BaseToLocation, ref start);
        var seconds = Travel(route.RouteWaypoints, ref start);
        foreach (var leg in route.RouteWaypoints.Where(w => w.TargetId != 0))
        {
            seconds += 2.5;
            var node = ItemData.IslandNodeInfo.FirstOrDefault(n => n.Nodes.Contains(leg.TargetId));
            if (node == null) continue;
            if (progress < 35 && node.ItemIds.Any(i => i is ItemData.Coal_ID or ItemData.EffervescentWater_ID or ItemData.Glimshroom_ID))
                block = "Mountain Hollow locked";
            if (progress < 42 && node.ItemIds.Any(i => i is ItemData.YellowCopperOre_ID or ItemData.HawksEyeSand_ID))
                block = "Mother Lode locked";
            foreach (var id in node.ItemIds.Where(unlocked))
                drops[id] = drops.GetValueOrDefault(id) + 1;
        }
        return new(name, approach, seconds, drops, block);
    }

    internal static Plan Choose(Dictionary<int, int> targets, Func<int, int> owned, List<Circuit> routes,
        Func<int, string?> reason, string? current, bool atBase)
    {
        List<Material> rows = [];
        Dictionary<int, int> deficits = [];
        foreach (var (id, target) in targets)
        {
            var count = owned(id);
            var sources = routes.Where(r => r.Drops.ContainsKey(id)).ToList();
            var status = reason(id) ?? (sources.Count == 0 ? "Unsupported" :
                sources.Any(r => r.Block == null) ? "Queued" : sources[0].Block!);
            if (status != "Excluded" && count >= target) status = "Met";
            if (status == "Queued") deficits[id] = target - count;
            rows.Add(new(id, count, target, status));
        }

        // Evaluate batches at each exhaustion point. Between these points the
        // ratio of useful units to seconds is monotone. Execute only one lap.
        double best = 0;
        string? next = null;
        foreach (var route in routes.Where(r => r.Block == null && r.Seconds > 0))
        {
            double setup = current == route.Name ? 0 : route.Approach + (atBase ? 0 : 8);
            var useful = route.Drops.Where(d => deficits.ContainsKey(d.Key)).ToArray();
            foreach (var (id, n) in useful)
            {
                int laps = (deficits[id] + n - 1) / n;
                for (int k = Math.Max(1, laps - 1); k <= laps; k++)
                {
                    int units = useful.Sum(d => Math.Min(deficits[d.Key], k * d.Value));
                    double score = units / (setup + k * route.Seconds);
                    if (score <= best) continue;
                    best = score;
                    next = route.Name;
                }
            }
        }
        return new(rows, next, next ?? (rows.Any(r => r.Missing > 0 && r.Status != "Excluded")
            ? "Reachable targets met. Locked or unsupported items remain." : "Material targets met."));
    }

    internal static bool Advanced(Plan previous, Func<int, int> owned) =>
        previous.Rows.Any(r => r.Status == "Queued" && owned(r.Id) > r.Owned);
}
