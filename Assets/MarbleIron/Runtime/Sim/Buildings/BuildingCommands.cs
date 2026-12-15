using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Buildings
{
    /// <summary>
    /// Places a building with its lowest-x, lowest-y tile at <see cref="Origin"/>. Construction time and cost
    /// arrive later in 1.4. Every placed building needs a road touching its footprint, on a side or a corner
    /// (D48); a road ordered in the same pause counts, since roads are laid before the buildings ordered after them.
    /// </summary>
    public sealed class PlaceBuildingCommand : ICommand
    {
        public string TypeId { get; }
        public TileCoord Origin { get; }
        public int Rotation { get; }

        public PlaceBuildingCommand(string typeId, TileCoord origin, int rotation = 0)
        {
            TypeId = typeId; Origin = origin; Rotation = rotation;
        }

        public CommandResult Validate(World world)
        {
            if (world.Buildings == null) return CommandResult.Reject("This world has no map");
            if (!world.BuildingTypes.TryGet(TypeId, out var type)) return CommandResult.Reject("Unknown building: " + TypeId);
            return Check(world, type, Origin.X, Origin.Y);
        }

        /// <summary>The reason a road is missing, for the placement preview and the building panel (D48).</summary>
        public const string NoRoad = "Needs a road beside it: draw a road that touches the building first";

        /// <summary>Whether the player can put <paramref name="type"/> here: the ground rules (D22), water for waterworks (D50) and a road beside it (D48).</summary>
        public static CommandResult Check(World world, BuildingType type, int x, int y)
        {
            var r = world.Buildings.CanPlace(type, x, y);
            if (!r.Accepted) return r;
            if (world.Water != null && WaterSupply.IsWaterworks(type))
            {
                var water = WaterSupply.Blocker(world, type, x, y);   // D50: by a source, or on an aqueduct
                if (water != null) return CommandResult.Reject(water);
            }
            return RoadBeside(world, x, y, type.Footprint) ? CommandResult.Ok : CommandResult.Reject(NoRoad);
        }

        /// <summary>A road, laid or ordered, touches the footprint on a side or a corner.</summary>
        public static bool RoadBeside(World world, int x, int y, int f)
        {
            if (world.Roads == null) return true;
            if (world.Roads.TouchesFootprint(x, y, f)) return true;
            if (world.PlannedRoads.Count == 0) return false;
            for (int ty = y - 1; ty <= y + f; ty++)
                for (int tx = x - 1; tx <= x + f; tx++)
                    if (world.PlannedRoads.Contains(((long)ty << 32) | (uint)tx)) return true;
            return false;
        }

        public void Apply(World world)
        {
            world.BuildingTypes.TryGet(TypeId, out var type);
            world.Buildings.Add(type, Origin.X, Origin.Y, Rotation);
        }

        public override string ToString() => $"Place {TypeId} at {Origin}";
    }

    /// <summary>Removes whatever building covers <see cref="Tile"/>, or else the road on it.</summary>
    public sealed class DemolishCommand : ICommand
    {
        public TileCoord Tile { get; }

        public DemolishCommand(TileCoord tile) { Tile = tile; }

        public CommandResult Validate(World world) =>
            world.Control != null && world.Control.EnemyHeld(Tile.X, Tile.Y) ? CommandResult.Reject(ControlMap.HeldReason)
            : world.Buildings?.At(Tile.X, Tile.Y) != null || (world.Roads != null && world.Roads.Has(Tile.X, Tile.Y))
            || (world.Walls != null && world.Walls.Has(Tile.X, Tile.Y))
            || (world.Aqueducts != null && world.Aqueducts.Has(Tile.X, Tile.Y))
                ? CommandResult.Ok : CommandResult.Reject("Nothing to demolish here");

        public void Apply(World world)
        {
            var b = world.Buildings.At(Tile.X, Tile.Y);
            if (b != null) { world.Buildings.Remove(b); return; }
            if (world.Walls != null && world.Walls.Has(Tile.X, Tile.Y)) { world.Walls.Set(Tile.X, Tile.Y, WallKind.None); world.Walls.Bump(); return; }   // D36: a gate goes before its road
            if (world.Aqueducts != null && world.Aqueducts.Set(Tile.X, Tile.Y, false)) { world.Aqueducts.Bump(); return; }   // D50: the arches before the road under them
            if (world.Roads.Set(Tile.X, Tile.Y, false)) world.Roads.Bump();
        }

        public override string ToString() => $"Demolish at {Tile}";
    }
}
