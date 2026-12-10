using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using MiniResp.Storage;

namespace MiniResp.Execution;

internal sealed class Engine
{
    public const int DatabaseCount = 16;

    private readonly Lock _lock = new();
    private readonly List<string> _unknownCommands = [];
    private readonly Database[] _databases = new Database[DatabaseCount];
    private readonly List<CommandLogEntry>? _commandLog;
    private long _lastConnectionId;

    public Engine(MiniRespOptions options)
    {
        Clock = new Clock(options.TimeProvider);
        StartedAt = options.TimeProvider.GetUtcNow();

        _commandLog = options.RecordCommands
            ? []
            : null;

        Random = options.RandomSeed is { } seed
            ? new Random(seed)
            : Random.Shared;

        for (var index = 0; index < DatabaseCount; index++)
            _databases[index] = new Database(Clock);
    }

    public Clock Clock { get; }

    public TimeProvider TimeProvider => Clock.TimeProvider;

    public DateTimeOffset StartedAt { get; }

    public Random Random { get; }

    public IReadOnlyList<string> UnknownCommands
    {
        get
        {
            using (_lock.EnterScope())
                return [.. _unknownCommands];
        }
    }

    public IReadOnlyList<CommandLogEntry> CommandLog
    {
        get
        {
            using (_lock.EnterScope())
                return _commandLog?.ToArray() ?? [];
        }
    }

    public void ClearCommandLog()
    {
        using (_lock.EnterScope())
            _commandLog?.Clear();
    }

    public Connection OpenConnection() => new(Interlocked.Increment(ref _lastConnectionId));

    public void FlushAll()
    {
        Debug.Assert(_lock.IsHeldByCurrentThread);
        foreach (var database in _databases)
            database.Clear();
    }

    public Database GetDatabase(int index)
    {
        Debug.Assert(_lock.IsHeldByCurrentThread);
        return _databases[index];
    }

    public void CloseConnection(Connection connection)
    {
        using (_lock.EnterScope())
            connection.UnwatchAll();
    }

    public void ExecuteQueued(CommandContext context) => Dispatch(context, fromTransaction: true);

    public void Execute(CommandContext context)
    {
        using (_lock.EnterScope())
        {
            Clock.Refresh();
            _commandLog?.Add(CreateLogEntry(context));
            Dispatch(context, fromTransaction: false);
        }
    }

    public Lock.Scope EnterAccessorScope()
    {
        var scope = _lock.EnterScope();
        try
        {
            Clock.Refresh();
            return scope;
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }

    private void Dispatch(CommandContext context, bool fromTransaction)
    {
        var connection = context.Connection;
        if (!CommandTable.TryFind(context[0], out CommandDefinition? command) && !TryFindGroupSubcommand(context, out command))
            return;

        if (!command.AcceptsArgumentCount(context.ArgumentCount))
        {
            RejectForArity(context, command);
            return;
        }

        if (!fromTransaction && connection.IsSubscribed && !command.Flags.HasFlag(CommandFlags.AllowedWhileSubscribed))
        {
            context.Reply.WriteError(command.SubscribedContextError);
            return;
        }

        // & instead of HasFlag: debug mode code boxes the enum, and this check runs on every command.
        if ((command.Flags & CommandFlags.BypassesTransactionQueue) == 0 && connection.TryQueue(context.Arguments))
        {
            context.Reply.WriteSimpleString("QUEUED"u8);
            return;
        }

        context.Command = command;
        command.Handler(context);
    }

    private bool TryFindGroupSubcommand(CommandContext context, [NotNullWhen(true)] out CommandDefinition? subcommand)
    {
        subcommand = null;
        if (!CommandTable.TryFindGroup(context[0], out var group))
        {
            RecordUnknownCommand(context[0]);
            context.Connection.MarkTransactionRejected();
            UnknownCommandReply.WriteUnknownCommand(context);
            return false;
        }

        if (!CommandGroup.AcceptsArgumentCount(context.ArgumentCount))
        {
            context.Connection.MarkTransactionRejected();
            context.Reply.WriteError(group.ArityError);
            return false;
        }

        if (!group.TryFindSubcommand(context[1], out subcommand))
        {
            RecordUnknownCommand(context[0], context[1]);
            context.Connection.MarkTransactionRejected();
            UnknownCommandReply.WriteUnknownSubcommand(context, group);
            return false;
        }

        return true;
    }

    private static void RejectForArity(CommandContext context, CommandDefinition command)
    {
        if (command.Flags.HasFlag(CommandFlags.DiscardsTransactionWhenRejected))
            context.Connection.EndTransaction();
        else
            context.Connection.MarkTransactionRejected();

        context.Reply.WriteError(command.ArityError);
    }

    private CommandLogEntry CreateLogEntry(CommandContext context)
    {
        var arguments = new byte[context.ArgumentCount - 1][];
        
        for (var index = 1; index < context.ArgumentCount; index++)
            arguments[index - 1] = context.Arguments.ToArray(index);

        return new CommandLogEntry(
            context.Connection.Id,
            context.Connection.DatabaseIndex,
            Encoding.UTF8.GetString(context[0]).ToUpperInvariant(),
            arguments,
            TimeProvider.GetUtcNow());
    }

    private void RecordUnknownCommand(ReadOnlySpan<byte> name) => _unknownCommands.Add(Encoding.UTF8.GetString(name));

    private void RecordUnknownCommand(ReadOnlySpan<byte> container, ReadOnlySpan<byte> subcommand) =>
        _unknownCommands.Add($"{Encoding.UTF8.GetString(container)} {Encoding.UTF8.GetString(subcommand)}");
}
