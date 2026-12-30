using System;
using System.Collections.Generic;
using System.Linq;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace ExplorersIcebox.Planner;

internal sealed class Island
{
    internal int Rank, Progress, Village, Cabin, Farm, Pasture;
    internal bool Mount, Dive, ZoneFlight, FarmCare, PastureCare;
    internal HashSet<int> Keys = [], Quests = [], Locked = [];
    internal int[] Workshops = new int[4], Granaries = new int[2], Landmarks = new int[5];
    internal string FacilityDetails = "";

    internal static int PlacedLevel(int place, int level, int appearance)
    {
        if (place == 0) return 0;
        // An older appearance must never lower the actual level. Ignore sentinel bytes.
        int actual = level is >= 0 and < 5 ? level + 1 : 0;
        int visible = appearance is >= 0 and < 5 ? appearance + 1 : 0;
        return Math.Max(actual, visible);
    }

    internal static void Reconcile(int[] levels, IEnumerable<int> models)
    {
        // Native facility indices and visual plot indices are unrelated. Compare
        // both inventories highest-first, so one building cannot fill two slots.
        Array.Sort(levels, (a, b) => b.CompareTo(a));
        int i = 0;
        foreach (int level in models.OrderByDescending(n => n).Take(levels.Length))
        {
            levels[i] = Math.Max(levels[i], level);
            i++;
        }
    }
    internal bool Flight => ZoneFlight || (Rank >= 10 && Quests.Contains(4645));
    internal bool CropTools => FarmCare || Keys.Contains(7);
    internal bool PastureTools => PastureCare || Keys.Contains(8);

    internal void ReadKeys(ReadOnlySpan<byte> flags)
    {
        // IslandState documents bit zero as the stone hatchet. The client
        // helper instead indexes by row ID. The hatchet is permanent and
        // precedes every other craft, so bit zero distinguishes the layouts.
        Keys.Clear();
        if (flags.IsEmpty) return;
        int first = (flags[0] & 1) != 0 ? 0 : 1;
        for (int key = 1; key <= 19; key++)
        {
            int bit = key - 1 + first;
            if (bit / 8 < flags.Length && (flags[bit / 8] & (1 << (bit % 8))) != 0)
                Keys.Add(key);
        }
    }
}

// Map v1, Island Sanctuary ranks 1-20. See PLANNER.md for sources and assumptions.
// All quantities come from sheets. IDs in Costs are Item IDs, never pouch indices.
internal sealed class Progression
{
    internal readonly Dictionary<int, Recipe> Recipes = [];
    internal readonly Dictionary<int, string> Names = [], Landmarks = [], Visions = [], Quests = [];
    private readonly Dictionary<int, string> visionTitles = [];
    internal readonly Dictionary<int, int> Tools = [];
    private readonly Dictionary<(int Type, int Level), Dictionary<int, int>> buildings = [];
    private readonly Dictionary<uint, (int Type, int Level)> facilityModels = [];
    private readonly Dictionary<int, Dictionary<int, int>> landmarks = [];
    private readonly Dictionary<int, int> keys = [];
    private readonly Dictionary<int, int> expansions = [];
    private readonly Dictionary<(int Place, int Level), int> fees = [];
    private static readonly int[] LandmarkRanks = [4, 5, 7, 9, 15];
    internal static readonly int[] Defaults = [1, 2, 3, 1, 2];

    public Progression(ExcelModule excel)
    {
        foreach (var r in excel.GetSheet<MJIProgress>())
        {
            visionTitles[(int)r.RowId] = r.Vision.ToString();
            Visions[(int)r.RowId] = $"{r.Vision}  {r.Objective}".Trim();
        }
        foreach (var id in new[] { 4643, 4644, 4645, 4729, 4763, 4793, 4794 })
            Quests[id] = excel.GetSheet<Quest>().GetRow((uint)(65536 + id)).Name.ToString();
        foreach (var r in excel.GetSheet<MJIGatheringItem>())
            if (r.Item.RowId != 0)
                Tools[(int)r.Item.RowId] = excel.GetSheet<MJIGatheringTool>().GetRow(r.Unknown0).Unknown0;
        foreach (var r in excel.GetSheet<MJIVillageDevelopment>())
            if (r.Unknown6 != 0) expansions[r.Unknown6] = (int)r.RowId;
        foreach (var r in excel.GetSheet<MJIFarmPastureRank>())
            for (int i = 1; i <= 3; i++) fees[((int)r.RowId, i)] = (int)r.RankData[i].Unknown1;

        Dictionary<int, int> Cost(IEnumerable<RowRef<MJIItemPouch>> materials, IEnumerable<byte> amounts)
        {
            var cost = new Dictionary<int, int>();
            foreach (var (pouch, n) in materials.Zip(amounts))
            {
                if (n == 0) continue; // Pouch 0 is a real item (palm leaf).
                var item = pouch.Value.Item;
                int id = (int)item.RowId;
                if (id == 0) throw new InvalidOperationException("Unknown island ingredient");
                Names[id] = item.Value.Name.ToString();
                cost[id] = cost.GetValueOrDefault(id) + n;
            }
            return cost;
        }
        foreach (var r in excel.GetSheet<MJIRecipe>())
        {
            if (r.KeyItem.RowId == 0) continue; // repeatable feed and capture items
            var output = r.KeyItem.Value.Item;
            int id = (int)output.RowId;
            keys[(int)r.KeyItem.RowId] = id;
            Names[id] = output.Value.Name.ToString();
            Recipes.Add(id, new(r.Yield, Cost(r.Material.Select(m => m.Value.ItemPouch), r.Amount)));
        }
        foreach (var group in excel.GetSubrowSheet<MJIBuilding>())
            foreach (var row in group)
            {
                buildings[((int)row.RowId, row.SubrowId + 1)] = Cost(row.Material, row.Amount);
                if (row.RowId is not (1 or 2)) continue;
                // Includes construction models. Their materials have already been paid.
                foreach (var model in row.Sgb)
                    if (model.RowId != 0)
                        facilityModels[model.RowId] = ((int)row.RowId, row.SubrowId + 1);
            }
        foreach (var row in excel.GetSheet<MJILandmark>().Where(r => r.RowId != 0))
        {
            Landmarks[(int)row.RowId] = row.Name.Value.Text.ToString();
            landmarks[(int)row.RowId] = Cost(row.Material, row.Amount);
        }
        if (keys.Count != 19 || buildings.Count != 15 || expansions.Count != 5)
            throw new InvalidOperationException("Unrecognized island progression data. Review mapping v1.");
    }

    internal void ReadModels(Island s, IEnumerable<uint> models)
    {
        var plots = models.Select(id => facilityModels.GetValueOrDefault(id)).ToArray();
        Island.Reconcile(s.Workshops, plots.Where(p => p.Type == 1).Select(p => p.Level));
        Island.Reconcile(s.Granaries, plots.Where(p => p.Type == 2).Select(p => p.Level));
    }

    internal List<Milestone> Steps(Island s, Dictionary<int, int> choices)
    {
        List<Milestone> steps = [];
        void Tool(int rank, int key, bool used = false)
        {
            int id = keys[key];
            bool expanded = expansions.TryGetValue(key, out var level) && s.Village >= level;
            steps.Add(new(rank, Names[id], new() { [id] = 1 }, used || expanded || s.Keys.Contains(key)));
        }
        void Building(int rank, int type, int level, int index = 0)
        {
            var (name, paid) = type switch
            {
                0 => ("Cozy Cabin", s.Cabin),
                1 => ($"Workshop {index + 1}", s.Workshops[index]),
                _ => ($"Granary {index + 1}", s.Granaries[index])
            };
            steps.Add(new(rank, $"{name} - level {level}", buildings[(type, level)], paid >= level));
        }
        void Landmark(int i)
        {
            var choice = choices.GetValueOrDefault(i, Defaults[i]);
            steps.Add(new(LandmarkRanks[i], $"Plot {i + 1} - {Landmarks[choice]}", landmarks[choice], s.Landmarks[i] != 0));
        }
        void Fields(int rank, int level)
        {
            steps.Add(new(rank, $"Cropland {level} ({fees[(0, level)]} cowries)", [], s.Farm >= level));
            steps.Add(new(rank, $"Pasture {level} ({fees[(1, level)]} cowries)", [], s.Pasture >= level));
        }
        void Quest(int rank, int id) => steps.Add(new(rank, Quests[id] + " (manual quest)", [], s.Quests.Contains(id)));
        void Vision(int rank, int finalRow) =>
            steps.Add(new(rank, visionTitles[finalRow] + " (vision)", [], s.Progress > finalRow));
        void Expand(int rank, int key, int cowries)
        {
            Tool(rank, key);
            int stage = expansions[key];
            steps.Add(new(rank, $"Pathfinder {stage} ({cowries} cowries)", [], s.Village >= stage));
        }
        void Upgrade(int rank, int type, int level, int slots)
        {
            for (int i = 0; i < slots; i++) Building(rank, type, level, i);
        }

        Quest(1, 4643); Quest(1, 4644);
        Tool(1, 1, s.Progress >= 5); Building(1, 0, 1); Vision(1, 6);
        Fields(2, 1); Vision(2, 12); Vision(2, 19);
        steps.Add(new(3, "Pathfinder I (tutorial)", [], s.Progress >= 22 || s.Village >= 1));
        Tool(3, 2, s.Progress >= 24); Upgrade(3, 1, 1, 2); Vision(3, 25);
        Building(4, 0, 2); Fields(4, 2); Expand(4, 9, 500); Landmark(0);
        Tool(5, 3); Expand(5, 10, 1000); Building(5, 1, 1, 2); Building(5, 2, 1); Landmark(1);
        Tool(6, 4); Upgrade(6, 1, 2, 3); Building(6, 2, 2);
        Tool(7, 5); Building(7, 0, 3); Fields(7, 3);
        Tool(7, 7, s.CropTools); Tool(7, 8, s.PastureTools);
        Expand(7, 11, 1500); Building(7, 2, 1, 1); Building(7, 2, 2, 1); Landmark(2);
        Tool(8, 6); Upgrade(8, 1, 3, 3); Upgrade(8, 2, 3, 2);
        Expand(9, 12, 3000); Landmark(3); Vision(9, 27); Quest(9, 4645); Tool(9, 13);
        Vision(12, 29); Quest(12, 4729); Tool(12, 15, s.Progress >= 35); Vision(12, 34);
        Tool(13, 14); Building(13, 0, 4); Upgrade(13, 2, 4, 2);
        Upgrade(14, 1, 4, 3);
        Expand(15, 16, 3000);
        for (int i = 1; i <= 4; i++) Building(15, 1, i, 3);
        Landmark(4); Vision(15, 36); Quest(15, 4763); Tool(15, 19, s.Progress >= 42); Vision(15, 41);
        Tool(17, 17); Tool(17, 18); Building(17, 0, 5);
        Upgrade(18, 2, 5, 2); Upgrade(19, 1, 5, 4);
        Vision(19, 43); Quest(19, 4793); Quest(19, 4794);
        steps.Add(new(20, "Reach rank 20 (XP)", [], s.Rank >= 20));
        return steps;
    }
}
