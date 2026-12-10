using MiniResp.Execution;

namespace MiniResp.Commands;

internal static class TransactionCommands
{
    public static IEnumerable<CommandDefinition> Definitions =>
    [
        new("multi", 1, Multi, CommandFlags.BypassesTransactionQueue),
        new("exec", 1, Exec, CommandFlags.BypassesTransactionQueue | CommandFlags.DiscardsTransactionWhenRejected),
        new("discard", 1, Discard, CommandFlags.BypassesTransactionQueue),
        new("watch", -2, Watch, CommandFlags.BypassesTransactionQueue),
        new("unwatch", 1, Unwatch),
    ];

    private static void Multi(CommandContext context)
    {
        if (context.Connection.InTransaction)
        {
            context.Reply.WriteError("ERR MULTI calls can not be nested"u8);
            return;
        }

        context.Connection.BeginTransaction();
        context.Reply.WriteOk();
    }

    private static void Exec(CommandContext context)
    {
        var connection = context.Connection;
        if (!connection.InTransaction)
        {
            context.Reply.WriteError("ERR EXEC without MULTI"u8);
            return;
        }

        if (connection.TransactionRejected)
        {
            connection.EndTransaction();
            context.Reply.WriteError("EXECABORT Transaction discarded because of previous errors."u8);
            return;
        }

        var changed = HasWatchedKeyChanged(connection);
        var queued = connection.EndTransaction();
        if (changed)
        {
            context.Reply.WriteNullArray();
            return;
        }

        context.Reply.WriteArrayHeader(queued.Count);
        foreach (var arguments in queued)
        {
            context.Arguments.Load(arguments);
            context.Engine.ExecuteQueued(context);
        }
    }

    private static bool HasWatchedKeyChanged(Connection connection)
    {
        foreach (var (database, key) in connection.WatchedKeys)
            database.PurgeIfExpired(key);

        return connection.WatchedKeyChanged;
    }

    private static void Discard(CommandContext context)
    {
        if (!context.Connection.InTransaction)
        {
            context.Reply.WriteError("ERR DISCARD without MULTI"u8);
            return;
        }

        context.Connection.EndTransaction();
        context.Reply.WriteOk();
    }

    private static void Watch(CommandContext context)
    {
        if (context.Connection.InTransaction)
        {
            context.Reply.WriteError("ERR WATCH inside MULTI is not allowed"u8);
            return;
        }

        for (var index = 1; index < context.ArgumentCount; index++)
        {
            context.Database.PurgeIfExpired(context[index]);
            context.Connection.Watch(context.Database, context[index]);
        }

        context.Reply.WriteOk();
    }

    private static void Unwatch(CommandContext context)
    {
        context.Connection.UnwatchAll();
        context.Reply.WriteOk();
    }
}
