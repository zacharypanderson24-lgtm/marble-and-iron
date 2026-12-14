using MarbleIron.Sim.Tech;

namespace MarbleIron.Sim.Military
{
    /// <summary>Raises a new formation of this kind; it fills with recruits day by day (D33).</summary>
    public sealed class RaiseFormationCommand : ICommand
    {
        public UnitKind Kind { get; }
        public RaiseFormationCommand(UnitKind kind) { Kind = kind; }

        public CommandResult Validate(World world) =>
            world.Army == null ? CommandResult.Reject("No army in this world") : world.Army.CanRaise(Kind);

        public void Apply(World world) => world.Army.Raise(Kind);
    }

    /// <summary>Sends a formation home: its men go back to work. Kit is not returned.</summary>
    public sealed class DisbandFormationCommand : ICommand
    {
        public int FormationId { get; }
        public DisbandFormationCommand(int formationId) { FormationId = formationId; }

        public CommandResult Validate(World world)
        {
            var f = world.Army?.Find(FormationId);
            if (f == null) return CommandResult.Reject("No such formation");
            if (!f.AtHome) return CommandResult.Reject($"{f.Name} is away; disband it when it comes home");
            return CommandResult.Ok;
        }

        public void Apply(World world) => world.Army.Disband(FormationId);
    }

    /// <summary>Orders a siege engine: its materials are taken now and engineers build it over days.</summary>
    public sealed class BuildSiegeEngineCommand : ICommand
    {
        public SiegeEngine Engine { get; }
        public BuildSiegeEngineCommand(SiegeEngine engine) { Engine = engine; }

        public CommandResult Validate(World world) =>
            world.Army == null ? CommandResult.Reject("No army in this world") : world.Army.CanBuild(Engine);

        public void Apply(World world) => world.Army.OrderEngine(Engine);
    }

    /// <summary>Starts researching a technology, paying its gold now (D34).</summary>
    public sealed class StartResearchCommand : ICommand
    {
        public TechId Tech { get; }
        public StartResearchCommand(TechId tech) { Tech = tech; }

        public CommandResult Validate(World world) =>
            world.Research == null ? CommandResult.Reject("No research in this world") : world.Research.CheckStart(Tech);

        public void Apply(World world) => world.Research.Start(Tech);
    }

    /// <summary>Stops the current research. Its gold and progress are lost.</summary>
    public sealed class AbandonResearchCommand : ICommand
    {
        public CommandResult Validate(World world) =>
            world.Research == null || world.Research.Current == TechId.None ? CommandResult.Reject("Nothing is being researched") : CommandResult.Ok;

        public void Apply(World world) => world.Research.Abandon();
    }
}
