using MarbleIron.Sim.Military;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Combat
{
    public enum Side : byte { Attackers = 0, Defenders = 1 }

    /// <summary>
    /// What a group is told to do (D37). Hold: stay, shoot what comes in range, fight what comes adjacent.
    /// Advance: go to the target, fighting on the way; a ram goes for the gate on its route, ladders and towers
    /// go over the wall on it. Bombard: an engine shoots at the target tile from range. Retreat: leave the field.
    /// Defend: guard the target tile, going out to meet enemies who come within a few tiles, then back.
    /// </summary>
    public enum OrderKind : byte { Hold = 0, Advance = 1, Bombard = 2, Retreat = 3, Defend = 4 }

    /// <summary>
    /// One formation on the battlefield (brief §32, SIEGE.md: formations, not soldiers): one tile, a strength,
    /// morale, experience, at most one siege engine, and the order it is following.
    /// </summary>
    public sealed class BattleGroup
    {
        public int Id { get; }
        public Side Side { get; }
        public string Name { get; }
        public UnitKind Kind { get; }
        public UnitType Type => UnitTypes.Get(Kind);
        /// <summary>The army formation it came from (0 for raiders, garrisons and armed citizens).</summary>
        public int FormationId { get; }
        public bool HasEngine { get; }
        public SiegeEngine Engine { get; }

        public int Strength { get; internal set; }
        public int StartStrength { get; }
        public int Morale { get; internal set; }
        public int StartMorale { get; }
        public int Experience { get; }
        public TileCoord Tile { get; internal set; }
        public OrderKind Order { get; internal set; }
        public TileCoord Target { get; internal set; }
        /// <summary>Broke and running: it no longer fights.</summary>
        public bool Routed { get; internal set; }
        /// <summary>Dead to the last man, or (attackers) fled off the field.</summary>
        public bool Gone { get; internal set; }
        /// <summary>Steps spent going up a wall by ladder or tower, toward <see cref="ClimbTile"/>.</summary>
        public int Climb { get; internal set; }
        public TileCoord ClimbTile { get; internal set; }
        /// <summary>What it did on the last step, for the view.</summary>
        public bool Fought { get; internal set; }
        public bool Shot { get; internal set; }
        public TileCoord ShotAt { get; internal set; }
        public bool Bashing { get; internal set; }
        public int Kills { get; internal set; }
        /// <summary>Where an AI defender stands guard.</summary>
        internal TileCoord Post;
        internal int MovePoints, Carry, Incoming, QuietSteps, PrevTile = -1, Reload;
        internal bool Moved;

        internal BattleGroup(int id, Side side, string name, UnitKind kind, int strength, int morale, int experience,
            int formationId, bool hasEngine, SiegeEngine engine, TileCoord tile)
        {
            Id = id; Side = side; Name = name; Kind = kind; Strength = StartStrength = strength;
            Morale = StartMorale = morale; Experience = experience; FormationId = formationId;
            HasEngine = hasEngine; Engine = engine; Tile = tile; Target = tile; Order = OrderKind.Hold;
        }

        /// <summary>Still in the fight: alive, on the field and not running.</summary>
        public bool Active => !Gone && !Routed;

        public override string ToString() => $"{Name} ({Strength}) at {Tile}";
    }

    /// <summary>A group to put on the field when a battle is set up.</summary>
    public readonly struct GroupSpec
    {
        public readonly string Name;
        public readonly UnitKind Kind;
        public readonly int Strength, Morale, Experience, FormationId;
        public readonly bool HasEngine;
        public readonly SiegeEngine Engine;

        public GroupSpec(string name, UnitKind kind, int strength, int morale, int experience, int formationId = 0, SiegeEngine? engine = null)
        {
            Name = name; Kind = kind; Strength = strength; Morale = morale; Experience = experience; FormationId = formationId;
            HasEngine = engine.HasValue; Engine = engine ?? SiegeEngine.Ladders;
        }
    }
}
