using MiniResp.Protocol;
using MiniResp.Storage;

namespace MiniResp.Execution;

internal sealed class CommandContext(Engine engine, Connection connection, CommandArguments arguments, ReplyWriter reply)
{
    public Engine Engine { get; } = engine;

    public Connection Connection { get; } = connection;

    public CommandArguments Arguments { get; } = arguments;

    public ReplyWriter Reply { get; } = reply;

    public int ArgumentCount => Arguments.Count;

    private CommandDefinition? _command;

    /// <summary>The command being run; the engine sets it before calling the handler.</summary>
    public CommandDefinition Command
    {
        get => _command ?? throw new InvalidOperationException("No command is running on this context.");
        set => _command = value;
    }

    public Database Database => Engine.GetDatabase(Connection.DatabaseIndex);

    public long Now => Engine.Clock.Now;

    public ReadOnlySpan<byte> this[int index] => Arguments[index];
}
