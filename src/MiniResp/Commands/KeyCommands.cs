using System.Text;
using MiniResp.Execution;
using MiniResp.Protocol;
using MiniResp.Storage;
using MiniResp.Text;

namespace MiniResp.Commands;

internal static class KeyCommands
{
    public static IEnumerable<CommandDefinition> Definitions =>
    [
        new("del", -2, Delete),

        new("unlink", -2, Delete),
        new("exists", -2, Exists),
        new("type", 2, Type),
        new("rename", 3, Rename),
        new("renamenx", 3, RenameIfMissing),
        new("keys", 2, Keys),
        new("scan", -2, Scan),
        new("randomkey", 1, RandomKey),
        new("dbsize", 1, DatabaseSize),
        new("flushdb", -1, FlushDatabase),
        new("flushall", -1, FlushAll),
    ];

    private static void Delete(CommandContext context)
    {
        var removed = 0;
        for (var index = 1; index < context.ArgumentCount; index++)
            if (context.Database.Remove(context[index]))
                removed++;

        context.Reply.WriteInteger(removed);
    }

    private static void Exists(CommandContext context)
    {
        var found = 0;
        for (var index = 1; index < context.ArgumentCount; index++)
            if (context.Database.FindLive(context[index]) is not null)
                found++;

        context.Reply.WriteInteger(found);
    }

    private static void Type(CommandContext context) =>
        context.Reply.WriteSimpleString(TypeName(context.Database.FindLive(context[1])));

    private static void Rename(CommandContext context)
    {
        if (context.Database.Rename(context[1], context[2]))
            context.Reply.WriteOk();
        else
            context.Reply.WriteError("ERR no such key"u8);
    }

    private static void RenameIfMissing(CommandContext context)
    {
        var database = context.Database;
        if (database.FindLive(context[1]) is null)
        {
            context.Reply.WriteError("ERR no such key"u8);
            return;
        }

        if (database.FindLive(context[2]) is not null)
        {
            context.Reply.WriteInteger(0);
            return;
        }

        database.Rename(context[1], context[2]);
        context.Reply.WriteInteger(1);
    }

    private static void Keys(CommandContext context)
    {
        var pattern = context[1];
        var matches = new List<byte[]>();
        foreach (var (key, _) in context.Database.LiveEntries())
            if (GlobPattern.IsMatch(pattern, key))
                matches.Add(key);

        context.Reply.WriteArrayHeader(matches.Count);
        foreach (var key in matches)
            context.Reply.WriteBulkString(key);
    }

    private static void Scan(CommandContext context)
    {
        if (!ScanOptions.TryParseCursor(context, 1, out var cursor)
            || !ScanOptions.TryParse(context, firstOptionIndex: 2, allowType: true, allowNoValues: false, out var options))
            return;

        var (batch, nextCursor) = cursor > long.MaxValue
            ? ([], 0)
            : context.Database.Scan((long)cursor, options.Count);

        var matches = batch
            .Where(pair => options.MatchesPattern(context, pair.Key) && options.MatchesType(context, TypeName(pair.Value)))
            .ToList();

        context.Reply.WriteArrayHeader(2);
        context.Reply.WriteBulkString(nextCursor);
        context.Reply.WriteArrayHeader(matches.Count);

        foreach (var (key, _) in matches)
            context.Reply.WriteBulkString(key);
    }

    private static void RandomKey(CommandContext context)
    {
        if (context.Database.RandomKey(context.Engine.Random) is { } key)
            context.Reply.WriteBulkString(key);
        else
            context.Reply.WriteNullBulkString();
    }

    private static void DatabaseSize(CommandContext context) => context.Reply.WriteInteger(context.Database.CountLive());

    private static void FlushDatabase(CommandContext context)
    {
        if (TryValidateFlushMode(context))
        {
            context.Database.Clear();
            context.Reply.WriteOk();
        }
    }

    private static void FlushAll(CommandContext context)
    {
        if (!TryValidateFlushMode(context))
            return;

        context.Engine.FlushAll();
        context.Reply.WriteOk();
    }

    private static bool TryValidateFlushMode(CommandContext context)
    {
        var valid = context.ArgumentCount == 1
            || (context.ArgumentCount == 2
                && (Ascii.EqualsIgnoreCase(context[1], "ASYNC"u8) || Ascii.EqualsIgnoreCase(context[1], "SYNC"u8)));
                
        if (!valid)
            context.Reply.WriteError(ErrorReplies.Syntax);

        return valid;
    }

    internal static ReadOnlySpan<byte> TypeName(Entry? entry) => entry?.Value switch
    {
        null => "none"u8,
        byte[] => "string"u8,
        HashValue => "hash"u8,
        _ => throw new InvalidOperationException("A stored value has an unknown type."),
    };
}
