using ExplorersIcebox.Planner;
using ExplorersIcebox.Util;
using ExplorersIcebox.Config;
using System.Numerics;
using static ExplorersIcebox.Util.ItemData;

var routes = YamlConfig.LoadFromResource<GatherRoutes>("ExplorersIcebox.Routes.CustomRoutes.yaml").Routes;
List<Circuit> Measure(int progress, bool flight) => routes.Select(r =>
    Planning.Measure(r.Key, r.Value, new(-268, 40, 226), true, flight, true, progress, _ => true)).ToList();
var loops = Measure(45, true);

int[] facilities = [Island.PlacedLevel(3, 0, 1), Island.PlacedLevel(5, 0, 0)];
Island.Reconcile(facilities, [2, 2]);
if (!facilities.SequenceEqual([2, 2]) || Island.PlacedLevel(0, 4, 4) != 0 ||
    Island.PlacedLevel(4, 3, 0) != 4 || Island.PlacedLevel(4, 0, 1) != 2)
    throw new Exception("Facility level detection regression");

var unlocks = new Island { Rank = 10, Pasture = 3 };
if (unlocks.Flight || unlocks.PastureTools) throw new Exception("Rank and pasture level alone are insufficient");
unlocks.ReadKeys([0x81, 0x10, 0x04]);
if (!unlocks.Keys.SetEquals([1, 8, 13, 19])) throw new Exception("Zero-based island keys");
unlocks.ReadKeys([0x02, 0x21, 0x08]);
if (!unlocks.Keys.SetEquals([1, 8, 13, 19])) throw new Exception("Row-indexed island keys");
unlocks.ReadKeys([]);
unlocks.PastureCare = true;
unlocks.ZoneFlight = true;
if (!unlocks.Flight || !unlocks.PastureTools || unlocks.CropTools)
    throw new Exception("Flight and handed-in pasture tools");

if (args.Contains("--ci"))
{
    var upstreamPath = Path.Combine(AppContext.BaseDirectory, "upstream-settings.yaml");
    File.WriteAllText(upstreamPath, "modeSelected: 2\nrouteSelected: 7\nminimumItemKeep: 321\nskipSell: true\n");
    var original = YamlConfig.Load<GeneralConfig>(upstreamPath);
    if (original.ModeSelected != 2 || original.routeSelected != 7 || original.MinimumItemKeep != 321
        || !original.SkipSell || original.PlannerMode != 0)
        throw new Exception("Upstream Icebox configuration regression");
    var settings = new GeneralConfig { StockTarget = 10, StockOverrides = new() { [Log_ID] = 2 }, StockExcluded = [Stone_ID] };
    var yaml = Path.Combine(AppContext.BaseDirectory, "ci-settings.yaml");
    YamlConfig.Save(settings, yaml);
    var saved = YamlConfig.Load<GeneralConfig>(yaml);
    if (saved.StockTarget != 10 || saved.StockOverrides[Log_ID] != 2 || !saved.StockExcluded.Contains(Stone_ID))
        throw new Exception("Settings regression");
    var targets = new Dictionary<int, int> { [Clay_ID] = 7, [Log_ID] = 1 };
    var selection = Planning.Choose(targets, _ => 0, loops, _ => null, null, true);
    if (loops.Count != 24 || selection.Route?.StartsWith("7:") != true || Planning.Advanced(selection, _ => 0)
        || Planning.Choose(targets, _ => 10, loops, _ => null, null, true).Route != null
        || Planning.Choose(targets, _ => 0, loops, _ => "Locked", null, true).Route != null)
        throw new Exception("Planner regression");
    Console.WriteLine("Embedded routes, config, overlapping yields, locks and stopping passed.");
    return;
}

using var game = new Lumina.GameData(args.FirstOrDefault() ?? @"D:\Games\SquareEnix\FINAL FANTASY XIV - A Realm Reborn\game\sqpack");
var data = new Progression(game.Excel);
var embedded = new GatherRoutes { Routes = routes };
int passed = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine($"PASS {++passed} {name}");
}
Check(loops.Count == 24 && loops.All(c => c.Drops.Count > 0 && c.Block == null && c.Seconds > 0), "24 usable built-in circuits");
var clay = loops.Single(c => c.Name.StartsWith("7:"));
Check(clay.Drops[Clay_ID] == 7 && clay.Drops[Log_ID] == 1, "embedded clay loop includes incidental log");
Check(ItemData.IslandItems.Keys.All(data.Tools.ContainsKey), "gathering tools cover upstream materials");
Check(data.Tools[Clay_ID] == 3 && data.Tools[Resin_ID] == 13 && data.Tools[CrystalFormation_ID] == 18, "game tool to key mapping");
Check(Measure(34, true).Single(c => c.Name.StartsWith("20:")).Block != null &&
      Measure(35, true).Single(c => c.Name.StartsWith("20:")).Block == null &&
      Measure(41, true).Single(c => c.Name.StartsWith("21.")).Block != null, "hollow and mother lode gates");
Check(Measure(45, false).Single(c => c.Name.StartsWith("18:")).Block != null, "flight includes approach legs");
var s = new Island { Mount = true, Rank = 20, Progress = 45, Dive = true, Quests = [4645], Keys = Enumerable.Range(1, 19).ToHashSet() };
var config = new GeneralConfig { StockTarget = 0, StockOverrides = new() { [Clay_ID] = 7, [Log_ID] = 1 }, StockExcluded = [Branch_ID] };
var inv = new Dictionary<int, int>();
int Count(int id) => inv.GetValueOrDefault(id);
Plan Run(bool progression = false, string? current = null) => Planning.Build(data, s, progression, config, embedded, Count, current, current == null);
var plan = Run();
Check(plan.Route == clay.Name && plan.Rows.Single(r => r.Id == Branch_ID).Status == "Excluded", "shared entry point uses stock overrides and exclusions");
Check(!Planning.Advanced(plan, Count), "empty loop stops");
inv[Branch_ID] = 20;
Check(!Planning.Advanced(plan, Count), "irrelevant gains do not count");
inv[Clay_ID] = 7;
inv[Log_ID] = 1;
Check(Planning.Advanced(plan, Count) && Run(false, plan.Route).Route == null, "real inventory satisfies both and stops");
inv.Clear();
s.Keys.Remove(3);
config.StockOverrides.Remove(Log_ID);
Check(Run().Route == null && Run().Rows.Single(r => r.Id == Clay_ID).Status == "Tool locked", "only locked deficits stop");
s.Keys.Add(3);
s.Mount = false;
Check(Run().Route == null, "mount gate");
s.Mount = true;
var opalIsland = new Island { Rank = 9, Progress = 28, Mount = true, Keys = [1, 13] };
var opalConfig = new GeneralConfig { StockTarget = 0, StockOverrides = new() { [WoodOpal_ID] = 8 } };
Plan Opals(bool progress = false) => Planning.Build(data, opalIsland, progress, opalConfig, embedded, Count, null, true);
var opals = Opals();
Check(data.Tools[WoodOpal_ID] == 13 && opals.Rows.Single(r => r.Id == WoodOpal_ID).Status == "Queued"
    && loops.Single(l => l.Name == opals.Route).Drops.ContainsKey(WoodOpal_ID), "first Wood Opal can be gathered without flight with iron hatchet");
Check(Opals(true).Rows.Single(r => r.Id == WoodOpal_ID).Status == "Queued", "progression can gather undiscovered Wood Opal");
opalIsland.Keys.Remove(13);
Check(Opals().Route == null && Opals(true).Rows.Single(r => r.Id == WoodOpal_ID).Status == "Tool locked",
    "Wood Opal still requires the iron hatchet in both modes");
opalIsland.Keys.Add(13);
opalConfig.StockExcluded.Add(WoodOpal_ID);
Check(Opals().Route == null && Opals(true).Rows.Single(r => r.Id == WoodOpal_ID).Status == "Queued",
    "Wood Opal stock exclusion remains independent of progression");
config.StockTarget = 200;
Check(Run().Rows.Single(r => r.Id == Log_ID).Target == 200, "global stock");
Circuit a = new("A", 5, 10, new() { [1] = 1, [2] = 1 }, null);
Circuit b = new("B", 40, 4, new() { [1] = 20 }, null);
Plan Pick(int deficit, string? current = null) => Planning.Choose(new() { [1] = deficit, [2] = 1 }, Count, [a, b], _ => null, current, false);
Check(Pick(1).Route == "A", "cap surplus, value overlap");
Check(Pick(20).Route == "B" && Pick(3, "A").Route == "A", "amortize travel, avoid unnecessary switches");
var steps = data.Steps(new(), []);
var pair = new Island { Granaries = [1, 1] };
data.ReadModels(pair, [29936, 29871, 29936, 0, 0, 0]);
Check(pair.Granaries.SequenceEqual([2, 2]) && pair.Workshops.SequenceEqual([2, 0, 0, 0]),
    "two Granary II models correct stale level I readings independently of Workshop II");
var granarySteps = data.Steps(pair, []).Where(m => m.Name.StartsWith("Granary")).ToList();
Check(granarySteps.Count(m => m.Paid) == 4 && granarySteps.First(m => !m.Paid).Name == "Granary 1 - level 3",
    "both granaries paid through II and next upgrade is III");
var tierThree = Planning.Requirements(granarySteps, Scope.Next, data.Recipes, _ => 0);
Check(tierThree.Count == 5 && tierThree.GetValueOrDefault(37580) == 3 && tierThree[IronOre_ID] == 15,
    "next granary materials use the level III recipe");
var mixed = new Island { Granaries = [1, 4] };
data.ReadModels(mixed, [32569, 29949]);
Check(mixed.Granaries.SequenceEqual([4, 1]), "different plot order cannot duplicate a higher granary");
var pending = new Island { Granaries = [1, 0] };
data.ReadModels(pending, [29937, 0, 999999]);
Check(pending.Granaries.SequenceEqual([2, 0]), "paid construction counted once, unknown models ignored");
var older = new Island { Granaries = [3, 5] };
data.ReadModels(older, [29936, 29949]);
Check(older.Granaries.SequenceEqual([5, 3]), "lower appearances never downgrade completed facilities");
var worker = data.Steps(unlocks, []);
Check(worker.Single(m => m.Name.Contains("Pastureworker")).Paid &&
    !worker.Single(m => m.Name.Contains("Cropworker")).Paid, "pasture hand-in independent of crop tools");
unlocks.PastureCare = false;
unlocks.FarmCare = true;
worker = data.Steps(unlocks, []);
Check(!worker.Single(m => m.Name.Contains("Pastureworker")).Paid &&
    worker.Single(m => m.Name.Contains("Cropworker")).Paid, "farm hand-in independent of pasture tools");
unlocks.Mount = true;
var flightTarget = new GeneralConfig { StockTarget = 0, StockOverrides = new() { [MulticoloredIsleblooms_ID] = 1 } };
Plan FlightPlan() => Planning.Build(data, unlocks, false, flightTarget, embedded, _ => 0, null, true);
Check(FlightPlan().Route != null && !unlocks.Quests.Contains(4645), "live flight opens flying routes without a quest flag");
unlocks.ZoneFlight = false;
Check(FlightPlan().Route == null, "locked flight still blocks flying routes");
unlocks.Quests.Add(4645);
Check(FlightPlan().Route != null, "quest and rank fallback");
unlocks.Rank = 9;
Check(FlightPlan().Route == null, "quest alone cannot unlock flight");
var first = Planning.Requirements(steps, Scope.Next, data.Recipes, _ => 0);
Check(first.Count == 3 && first[Branch_ID] == 2 && first[Stone_ID] == 2 && first[PalmLeaf_ID] == 3, "initial hatchet from recipe material and pouch zero");
var cabin = Planning.Requirements(data.Steps(new() { Progress = 5 }, []), Scope.Next, data.Recipes, _ => 0);
Check(cabin[PalmLeaf_ID] == 10 && cabin[PalmLog_ID] == 10 && !cabin.ContainsKey(Branch_ID), "completed vision advances to cabin");
var full = Planning.Requirements(steps, Scope.Full, data.Recipes, _ => 0);
Check(data.Recipes.Count == 19 && !full.ContainsKey(Apple_ID) && full[CrystalFormation_ID] == 105, "one-time crafts and all facility tiers, no repeatable feed");
Check(steps.Count(m => m.Name.StartsWith("Workshop")) == 20 && steps.Count(m => m.Name.StartsWith("Granary")) == 10, "all slots and tiers");
Check(data.Steps(new() { Village = 6, Progress = 42 }, []).Count(m => m.Paid && m.Cost.Count != 0) >= 9, "consumed expansion and spelunking tools");
Check(!Planning.Requirements(data.Steps(new() { Landmarks = [1, 2, 3, 1, 2] }, []), Scope.Full, data.Recipes, _ => 0).ContainsKey(Clam_ID), "paid landmarks deducted");
var crafts = new Dictionary<int, Recipe> { [100] = new(1, new() { [101] = 2, [102] = 1 }), [101] = new(1, new() { [102] = 2 }), [102] = new(3, new() { [103] = 7 }) };
var need = Planning.Requirements([new(1, "A", new() { [100] = 1, [102] = 1 }, false)], Scope.Full, crafts, id => id == 102 ? 3 : 0);
Check(need.Count == 1 && need[103] == 7, "shared intermediate stock and batch rounding once");
config.ProgressScope = (int)Scope.Full;
Check(Run(true).Rows.Any(r => r.Status.Contains("unsupported")), "granary drops remain visible");
s.Cabin = 5; s.Village = 6; s.Workshops = [5, 5, 5, 5]; s.Granaries = [5, 5]; s.Landmarks = [1, 2, 3, 4, 6];
Check(Run(true).Route == null && Run(true).Rows.Count == 0, "fully paid island has no material work");
s = new() { Mount = true, Rank = 1, Progress = 3 };
config.ProgressScope = (int)Scope.Next;
Check(Run(true).Rows.Count == 3 && Run(true).Route != null, "next milestone through production planner");
config.ProgressScope = (int)Scope.Obtainable;
Check(Run(true).Rows.Any(r => r.Status == "Tool locked") && Run(true).Route != null, "obtainable subset keeps locked debt");

string path = Path.Combine(AppContext.BaseDirectory, "planner-roundtrip.yaml");
config.LandmarkChoices[4] = 8;
YamlConfig.Save(config, path);
config = YamlConfig.Load<GeneralConfig>(path);
Check(config.StockTarget == 200 && config.StockOverrides[Clay_ID] == 7 && config.StockExcluded.Contains(Branch_ID)
    && config.LandmarkChoices[4] == 8 && config.ProgressScope == 1, "YAML round trip");
Check(loops.SelectMany(l => l.Drops.Keys).Distinct().Count() == IslandItems.Count, "full stockpile coverage");
s = new Island { Mount = true, Dive = true, Rank = 20, Progress = 45, Quests = [4645], Keys = Enumerable.Range(1, 19).ToHashSet() };
config = new GeneralConfig { ProgressScope = 2 };
foreach (bool progress in new[] { false, true })
{
    inv.Clear();
    string? previous = null;
    for (int lap = 0; ; lap++)
    {
        if (lap > 2000) throw new Exception("Planner did not converge");
        var next = Run(progress, previous);
        if (next.Route == null)
        {
            Check(lap > 0 && next.Rows.All(r => r.Missing == 0 || (progress && r.Status.Contains("unsupported"))),
                $"{(progress ? "Progression" : "Stockpile")} stopped after {lap} simulated laps");
            break;
        }
        var loop = loops.Single(l => l.Name == next.Route);
        foreach (var (id, count) in loop.Drops) inv[id] = Math.Min(999, Count(id) + count);
        if (!Planning.Advanced(next, Count)) throw new Exception("Unproductive choice");
        previous = loop.Name;
    }
}
Console.WriteLine($"{passed} checks passed");
