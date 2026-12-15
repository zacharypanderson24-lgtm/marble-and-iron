using System;
using System.Collections.Generic;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Geography;
using MarbleIron.Sim.Military;

namespace MarbleIron.Sim.Guide
{
    /// <summary>What finishes a tutorial step.</summary>
    public enum TutorialGoal
    {
        /// <summary>Read it and press Next.</summary>
        Next,
        /// <summary>Lay at least one new road tile.</summary>
        Road,
        /// <summary>Zone at least one new tile for houses or apartments.</summary>
        HousingZone,
        /// <summary>At least one new home grows.</summary>
        Home,
        /// <summary>Place a farmhouse.</summary>
        Farmhouse,
        /// <summary>Zone at least one new tile of farmland.</summary>
        Farmland,
        /// <summary>Open the window named by <see cref="TutorialStep.Window"/>.</summary>
        OpenWindow,
        /// <summary>Raise a new formation.</summary>
        RaiseFormation,
        /// <summary>A fighting formation at home has at least <see cref="Tutorial.ReadyMen"/> men.</summary>
        MenReady,
        /// <summary>Send an army out (a new expedition).</summary>
        SendArmy,
        /// <summary>An expedition reaches its target and the battle starts.</summary>
        Arrive,
        /// <summary>The battle is over (Return to the city pressed): the army holds the town or falls back.</summary>
        BattleOver,
        /// <summary>No army is holding a town any more (sent home, or there was nothing to hold).</summary>
        SendHome,
        /// <summary>No army is away on the road or in a battle.</summary>
        ArmyHome,
        /// <summary>Water flows along an aqueduct from a spring house (D50).</summary>
        Aqueduct,
        /// <summary>Homes have water from a fountain (D47, D50).</summary>
        Water,
    }

    /// <summary>One card of the tutorial. Text may name the practice town as {town}, its distance as {km} and its direction as {dir}.</summary>
    public sealed class TutorialStep
    {
        public string Title { get; }
        public string Text { get; }
        public TutorialGoal Goal { get; }
        /// <summary>The dock button the step points at ("Build", "Food", "Army", "Map"), or null.</summary>
        public string Window { get; }
        /// <summary>For a Build step, the group of the Build window that Show me opens ("Roads", "Housing", "Farms &amp; food").</summary>
        public string BuildGroup { get; }

        public TutorialStep(string title, string text, TutorialGoal goal, string window = null, string buildGroup = null)
        {
            Title = title; Text = text; Goal = goal; Window = window; BuildGroup = buildGroup;
        }
    }

    /// <summary>
    /// The first-play tutorial (D46): cards that take a new player from empty land to a small town and through a
    /// raid on a neighbouring one (owner 2026-12-15: "go through setting up a small town through raiding another
    /// small town"). A road, homes, settlers, a farmhouse and fields, the food, then a militia, the map, the march,
    /// the battle and the loot coming home. A step that asks for something in the world finishes by itself when the
    /// world shows it was done, counted from when the step began, so earlier work doesn't count. The raid goes to a
    /// practice town (<see cref="WorldPolitics.PracticeTown"/>) placed close to home and held by a handful of men,
    /// since every real settlement turns out at least 20 defenders, more than a first militia can beat.
    /// Engine-free, so the whole run is tested without Unity; TutorialPanel draws the cards and reports which
    /// window is open.
    /// </summary>
    public sealed class Tutorial
    {
        /// <summary>Militia a formation needs before the march (PROVISIONAL: enough to beat the practice town's watch).</summary>
        public const int ReadyMen = 8;

        public static readonly IReadOnlyList<TutorialStep> Steps = new[]
        {
            new TutorialStep("Welcome to Marble & Iron",
                "You lead a young settlement on the Mediterranean. This guide takes you from empty land to a small town, then to your first raid on a neighbour. You can skip it at any time and replay it from Menu.\n\n" +
                "Move the view by dragging (right-drag with a mouse, two fingers on a touch screen). Zoom with the mouse wheel or a pinch. Q and E turn the view.",
                TutorialGoal.Next),
            new TutorialStep("Lay a road",
                "Everything in a town needs a road. Press Build, then Roads, and drag across open ground to draw one. Press Done when it is finished.",
                TutorialGoal.Road, "Build", "Roads"),
            new TutorialStep("Zone homes",
                "You don't place houses one by one: you mark land for homes and people build there. Press Build, then Housing, choose Houses level 1, and drag along both sides of your road.",
                TutorialGoal.HousingZone, "Build", "Housing"),
            new TutorialStep("Wait for settlers",
                "Homes grow on zoned land next to a road while people want to move in. Speed up time with the 3× or 10× button at the top left (keys 1 to 4; Space pauses) and watch for the first house.",
                TutorialGoal.Home),
            new TutorialStep("Bring water by aqueduct",
                "Homes hold only half their people without water. Romans brought it from springs. Press Build, then Town services: place a Spring house beside the river or at the foot of the mountains, with a road to it, then press Aqueduct and drag from the spring house towards your homes.",
                TutorialGoal.Aqueduct, "Build", "Town services"),
            new TutorialStep("Build a fountain",
                "Water reaches homes from public fountains. In Town services, place a Fountain touching both the aqueduct and a road among the houses. Every building needs a road beside it. Tap a home any time to see what it still wants.",
                TutorialGoal.Water, "Build", "Town services"),
            new TutorialStep("Build a farmhouse",
                "People must eat. Press Build, then Farms & food, pick the Farmhouse and place it beside your road.",
                TutorialGoal.Farmhouse, "Build", "Farms & food"),
            new TutorialStep("Sow fields",
                "In Farms & food, choose Farmland and drag over open ground round the farmhouse. Fields grow within 8 tiles of a farmhouse that has a road. Farms give jobs and food, and both bring more people.",
                TutorialGoal.Farmland, "Build", "Farms & food"),
            new TutorialStep("Check your food",
                "Food at the top of the screen shows your stores and how many months they last. Open the Food window to see your crops and herds.",
                TutorialGoal.OpenWindow, "Food"),
            new TutorialStep("Raise a militia",
                "Your neighbours have stores worth taking. Open Army and press Raise next to Militia: a citizen levy that needs no barracks.",
                TutorialGoal.RaiseFormation, "Army"),
            new TutorialStep("Gather your men",
                "Recruits join two a day, and at most one person in five can serve, so a bigger town gives a bigger army. Let time run until your militia has 8 men. If it stops short, zone more homes and fields.",
                TutorialGoal.MenReady),
            new TutorialStep("Send your army",
                "{town}, a small town, lies {km} km to the {dir}. Open the Map, tap {town}, press Send an army, choose your militia and press March.",
                TutorialGoal.SendArmy, "Map"),
            new TutorialStep("On the march",
                "Your men are on the road to {town}. Speed up time; the battle starts when they arrive.",
                TutorialGoal.Arrive),
            new TutorialStep("Take the town",
                "Select your militia on the left, press Advance and tap the town's forum: take it and the town is yours. When the battle is over, press Return to the city.",
                TutorialGoal.BattleOver),
            new TutorialStep("Bring the loot home",
                "{town} pays you tribute now, and your men have loaded what they can carry. Open Army and press Bring them home.",
                TutorialGoal.SendHome, "Army"),
            new TutorialStep("Homecoming",
                "Your army is on its way home. Speed up time until it arrives; the loot goes into your stores.",
                TutorialGoal.ArmyHome),
            new TutorialStep("You're ready",
                "That is the basics: a town that feeds itself and an army that can take what it needs. Resources shows your stores, and Court and Trade wait in the dock. Pack donkeys (in Army) carry more loot on the next raid. If a raid fails, grow, raise more men and try again.",
                TutorialGoal.Next),
        };

        /// <summary>True from <see cref="Start"/> until the last step is done or the player skips.</summary>
        public bool Active { get; private set; }
        /// <summary>True once the player has reached the end (not when they skipped).</summary>
        public bool Completed { get; private set; }
        public int Index { get; private set; }
        public TutorialStep Current => Active ? Steps[Index] : null;
        public int Count => Steps.Count;

        private int _baseline;

        /// <summary>Starts (or restarts) at the first step in <paramref name="world"/>.</summary>
        public void Start(World world)
        {
            Active = true;
            Completed = false;
            Index = 0;
            Rebase(world);
        }

        /// <summary>Jumps to a step (tests; later, resuming a saved tutorial).</summary>
        internal void JumpTo(int index, World world)
        {
            Active = true;
            Index = Math.Max(0, Math.Min(Steps.Count - 1, index));
            Rebase(world);
        }

        /// <summary>Stops without finishing (Skip).</summary>
        public void Stop() => Active = false;

        /// <summary>Measures the current step afresh, as when a new world replaces the old one.</summary>
        public void Rebase(World world) => _baseline = Active && world != null ? Measure(Steps[Index].Goal, world) : 0;

        /// <summary>Next on a read-only step. Ignored on steps the world finishes, so a stray press can't skip them.</summary>
        public void Next(World world)
        {
            if (Active && Steps[Index].Goal == TutorialGoal.Next) Advance(world);
        }

        /// <summary>True when the current step wants the practice town on the map and it isn't there yet (submit <see cref="PlacePracticeTownCommand"/>).</summary>
        public bool NeedsPracticeTown(World world) =>
            Active && Steps[Index].Goal == TutorialGoal.SendArmy && world?.Politics != null && world.Politics.PracticeTown == null;

        /// <summary>
        /// Checks the current step against the world and the open window (its dock label, or null), and moves on
        /// if it is done. Returns true when it moved. Call it once a frame.
        /// </summary>
        public bool Update(World world, string openWindow)
        {
            if (!Active || world == null) return false;
            var step = Steps[Index];
            bool done;
            switch (step.Goal)
            {
                case TutorialGoal.Next: done = false; break;
                case TutorialGoal.OpenWindow: done = openWindow != null && string.Equals(openWindow, step.Window, StringComparison.Ordinal); break;
                case TutorialGoal.MenReady: done = Measure(step.Goal, world) >= ReadyMen; break;
                // A short march can arrive on the day it sets out, before this step began: a battle under way counts.
                case TutorialGoal.Arrive: done = world.Battle?.Expedition != null || Measure(step.Goal, world) > _baseline; break;
                // Over once the player has left the result screen (Return to the city), not when the last man falls.
                case TutorialGoal.BattleOver: done = world.Battle == null && Measure(step.Goal, world) > _baseline; break;
                case TutorialGoal.SendHome:
                case TutorialGoal.ArmyHome: done = Measure(step.Goal, world) == 0; break;
                default: done = Measure(step.Goal, world) > _baseline; break;
            }
            if (done) Advance(world);
            return done;
        }

        private void Advance(World world)
        {
            if (Index + 1 >= Steps.Count) { Active = false; Completed = true; return; }
            Index++;
            _baseline = Measure(Steps[Index].Goal, world);
        }

        /// <summary>The number a step watches: road tiles, zoned tiles, homes, formations, men, expeditions by stage.</summary>
        public static int Measure(TutorialGoal goal, World world)
        {
            switch (goal)
            {
                case TutorialGoal.Road: return world.Roads.Count;
                case TutorialGoal.HousingZone: return Zoned(world, ZoneKind.LowDensityHousing) + Zoned(world, ZoneKind.DenseHousing);
                case TutorialGoal.Farmland: return Zoned(world, ZoneKind.Farmland);
                case TutorialGoal.Home: return CountBuildings(world, t => t.IsHousing);
                case TutorialGoal.Farmhouse: return CountBuildings(world, Farmland.IsFarmhouse);
                case TutorialGoal.Aqueduct: return FlowingTiles(world);
                case TutorialGoal.Water: return HomesWith(world, Need.Water);
                case TutorialGoal.RaiseFormation: return world.Army?.Formations.Count ?? 0;
                case TutorialGoal.MenReady:
                {
                    int best = 0;
                    if (world.Army != null)
                        foreach (var f in world.Army.Formations)
                            if (f.AtHome && !f.Type.IsBaggage) best = Math.Max(best, f.Strength);
                    return best;
                }
                case TutorialGoal.SendArmy: return Expeditions(world, e => true);
                case TutorialGoal.Arrive: return Expeditions(world, e => e.Stage != ExpeditionStage.Marching);
                case TutorialGoal.BattleOver: return Expeditions(world, e => e.Stage >= ExpeditionStage.Holding);
                case TutorialGoal.SendHome: return Expeditions(world, e => e.Stage == ExpeditionStage.Holding && !IsGarrison(world, e));
                case TutorialGoal.ArmyHome: return Expeditions(world, e => e.Stage == ExpeditionStage.Marching || e.Stage == ExpeditionStage.Fighting || e.Stage == ExpeditionStage.Returning);
                default: return 0;
            }
        }

        private static int FlowingTiles(World world)
        {
            if (world.Aqueducts == null || world.Aqueducts.Count == 0) return 0;
            int n = 0;
            var map = world.Terrain;
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                    if (world.Aqueducts.Has(x, y) && world.Water.Flowing(x, y)) n++;
            return n;
        }

        private static int HomesWith(World world, Need need)
        {
            if (world.Services == null) return 0;
            int n = 0;
            foreach (var b in world.Buildings.All)
                if (b.Type.IsHousing && (world.Services.Met(b) & Services.Bit(need)) != 0) n++;
            return n;
        }

        /// <summary>The card's text with the practice town's name, distance and direction filled in.</summary>
        public static string TextFor(TutorialStep step, World world)
        {
            string text = step.Text;
            if (text.IndexOf('{') < 0) return text;
            var politics = world?.Politics;
            var town = politics?.PracticeTown;
            if (town == null) return text.Replace("{town}", "A neighbouring town").Replace("{km}", "a few dozen").Replace("{dir}", "nearby");
            var home = politics.PlayerHome.Cell;
            int dx = town.Cell.X - home.X, dy = town.Cell.Y - home.Y;
            int km = (int)Math.Round(Math.Sqrt(dx * dx + dy * dy) * WorldMap.CellKm);
            return text.Replace("{town}", town.Name).Replace("{km}", km.ToString()).Replace("{dir}", Direction(dx, dy));
        }

        /// <summary>A compass direction for a map offset (map rows run north to south).</summary>
        public static string Direction(int dx, int dy)
        {
            if (dx == 0 && dy == 0) return "here";
            double angle = Math.Atan2(-dy, dx) * 180.0 / Math.PI;   // 0 = east, counting towards north (−y)
            int sector = ((int)Math.Round(angle / 45.0) % 8 + 8) % 8;
            return new[] { "east", "north-east", "north", "north-west", "west", "south-west", "south", "south-east" }[sector];
        }

        // A formation left behind with "Home, leave ..." holds the town on purpose: it isn't an army still to send home.
        private static bool IsGarrison(World world, Expedition e)
        {
            foreach (var other in world.Expeditions.All)
                if (other != e && other.TargetId == e.TargetId && other.Won && other.Stage >= ExpeditionStage.Returning) return true;
            return false;
        }

        private static int Expeditions(World world, Func<Expedition, bool> match)
        {
            if (world.Expeditions == null) return 0;
            int n = 0;
            foreach (var e in world.Expeditions.All) if (match(e)) n++;
            return n;
        }

        private static int Zoned(World world, ZoneKind kind)
        {
            int n = 0, cxs = world.Terrain.ChunksX, cys = world.Terrain.ChunksY;
            for (int cy = 0; cy < cys; cy++)
                for (int cx = 0; cx < cxs; cx++)
                    n += world.Zones.CountInChunk(kind, cx, cy);
            return n;
        }

        private static int CountBuildings(World world, Func<BuildingType, bool> match)
        {
            int n = 0;
            foreach (var b in world.Buildings.All) if (match(b.Type)) n++;
            return n;
        }
    }

    /// <summary>Puts the tutorial's practice town on the world map (D46), if it isn't there yet.</summary>
    public sealed class PlacePracticeTownCommand : ICommand
    {
        public CommandResult Validate(World world) =>
            world.Politics == null ? CommandResult.Reject("No world map") : CommandResult.Ok;

        public void Apply(World world) => world.Politics.AddPracticeTown(world);

        public override string ToString() => "Place the tutorial's practice town";
    }
}
