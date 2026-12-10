using System.Text;

namespace MiniResp.Execution;

internal delegate void CommandHandler(CommandContext context);

[Flags]
internal enum CommandFlags
{
    None = 0,

    AllowedWhileSubscribed = 1,

    BypassesTransactionQueue = 2,

    DiscardsTransactionWhenRejected = 4,
}

internal sealed class CommandDefinition
{
    private readonly byte[] _arityError;
    private readonly byte[] _subscribedContextError;

    public CommandDefinition(string name, int arity, CommandHandler handler, CommandFlags flags = CommandFlags.None)
    {
        Name = name;
        Token = Encoding.ASCII.GetBytes(name[(name.IndexOf('|', StringComparison.Ordinal) + 1)..]);
        Arity = arity;
        Handler = handler;
        Flags = flags;

        var arityMessage = $"wrong number of arguments for '{name}' command";
        _arityError = Encoding.ASCII.GetBytes(flags.HasFlag(CommandFlags.DiscardsTransactionWhenRejected)
            ? $"EXECABORT Transaction discarded because of: {arityMessage}"
            : $"ERR {arityMessage}");
            
        _subscribedContextError = Encoding.ASCII.GetBytes(
            $"ERR Can't execute '{name}': only (P|S)SUBSCRIBE / (P|S)UNSUBSCRIBE / PING / QUIT / RESET are allowed in this context");
    }

    public string Name { get; }

    public byte[] Token { get; }

    public int Arity { get; }

    public CommandHandler Handler { get; }

    public CommandFlags Flags { get; }

    public ReadOnlySpan<byte> ArityError => _arityError;

    public ReadOnlySpan<byte> SubscribedContextError => _subscribedContextError;

    public bool AcceptsArgumentCount(int count) => Arity >= 0 ? count == Arity : count >= -Arity;
}
