using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Buildings
{
    /// <summary>Places a building with its lowest-x, lowest-y tile at <see cref="Origin"/>. Construction time and cost arrive later in 1.4.</summary>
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
            return world.Buildings.CanPlace(type, Origin.X, Origin.Y);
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
                ? CommandResult.Ok : CommandResult.Reject("Nothing to demolish here");

        public void Apply(World world)
        {
            var b = world.Buildings.At(Tile.X, Tile.Y);
            if (b != null) { world.Buildings.Remove(b); return; }
            if (world.Walls != null && world.Walls.Has(Tile.X, Tile.Y)) { world.Walls.Set(Tile.X, Tile.Y, WallKind.None); world.Walls.Bump(); return; }   // D36: a gate goes before its road
            if (world.Roads.Set(Tile.X, Tile.Y, false)) world.Roads.Bump();
        }

        public override string ToString() => $"Demolish at {Tile}";
    }
}
