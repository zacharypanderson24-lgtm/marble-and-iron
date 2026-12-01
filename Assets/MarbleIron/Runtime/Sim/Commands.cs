namespace MarbleIron.Sim
{
    /// <summary>
    /// A player action (place a building, paint a zone, appoint someone...). The simulation validates it
    /// when it is submitted, so the UI can answer at once, and validates it again when it is applied at
    /// the next tick boundary, because the world may have changed in between. Commands are the only way
    /// presentation and UI change simulation state, which keeps play testable and replayable.
    /// </summary>
    public interface ICommand
    {
        /// <summary>Checks the command against the current state. Must not change anything.</summary>
        CommandResult Validate(World world);

        /// <summary>Applies the command. Only called right after <see cref="Validate"/> accepted it.</summary>
        void Apply(World world);
    }

    public readonly struct CommandResult
    {
        public readonly bool Accepted;
        /// <summary>Why the command was rejected, in words a player can read. Null when accepted.</summary>
        public readonly string Reason;

        private CommandResult(bool accepted, string reason) { Accepted = accepted; Reason = reason; }

        public static CommandResult Ok => new CommandResult(true, null);
        public static CommandResult Reject(string reason) => new CommandResult(false, reason ?? "Not allowed");

        public override string ToString() => Accepted ? "accepted" : "rejected: " + Reason;
    }

    /// <summary>What happened to a submitted command. Kept in order for replays and debugging.</summary>
    public sealed class CommandRecord
    {
        public ICommand Command { get; }
        /// <summary>The day whose tick boundary resolved the command.</summary>
        public int Day { get; }
        public CommandResult Result { get; }

        public CommandRecord(ICommand command, int day, CommandResult result)
        {
            Command = command; Day = day; Result = result;
        }
    }
}
