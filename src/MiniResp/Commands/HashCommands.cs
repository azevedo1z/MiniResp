using MiniResp.Execution;
using MiniResp.Protocol;
using MiniResp.Storage;
using MiniResp.Text;

namespace MiniResp.Commands;

internal static class HashCommands
{
    public static IEnumerable<CommandDefinition> Definitions =>
    [
        new("hset", -4, Set),
        new("hmset", -4, MultipleSet),
        new("hsetnx", 4, SetIfMissing),
        new("hget", 3, Get),
        new("hmget", -3, MultipleGet),
        new("hgetall", 2, GetAll),
        new("hkeys", 2, Keys),
        new("hvals", 2, Values),
        new("hlen", 2, Length),
        new("hexists", 3, Exists),
        new("hstrlen", 3, ValueLength),
        new("hdel", -3, Delete),
        new("hincrby", 4, IncrementBy),
        new("hincrbyfloat", 4, IncrementByFloat),
        new("hscan", -3, Scan),
    ];

    private static void Set(CommandContext context)
    {
        if (TryValidateFieldValuePairs(context) && TryFindHash(context, out var hash))
            context.Reply.WriteInteger(SetPairs(context, hash));
    }

    private static void MultipleSet(CommandContext context)
    {
        if (TryValidateFieldValuePairs(context) && TryFindHash(context, out var hash))
        {
            SetPairs(context, hash);
            context.Reply.WriteOk();
        }
    }

    private static void SetIfMissing(CommandContext context)
    {
        if (!TryFindHash(context, out var hash))
            return;

        if (hash?.Get(context[2]) is not null)
        {
            context.Reply.WriteInteger(0);
            return;
        }

        SetField(context, hash, context[2], context.Arguments.ToArray(3));
        context.Reply.WriteInteger(1);
    }

    private static void Get(CommandContext context)
    {
        if (TryFindHash(context, out var hash))
            context.Reply.WriteNullableBulkString(hash?.Get(context[2]));
    }

    private static void MultipleGet(CommandContext context)
    {
        if (!TryFindHash(context, out var hash))
            return;

        context.Reply.WriteArrayHeader(context.ArgumentCount - 2);
        for (var index = 2; index < context.ArgumentCount; index++)
            context.Reply.WriteNullableBulkString(hash?.Get(context[index]));
    }

    private static void GetAll(CommandContext context) => WriteFields(context, includeFields: true, includeValues: true);

    private static void Keys(CommandContext context) => WriteFields(context, includeFields: true, includeValues: false);

    private static void Values(CommandContext context) => WriteFields(context, includeFields: false, includeValues: true);

    private static void Length(CommandContext context)
    {
        if (TryFindHash(context, out var hash))
            context.Reply.WriteInteger(hash?.Count ?? 0);
    }

    private static void Exists(CommandContext context)
    {
        if (TryFindHash(context, out var hash))
            context.Reply.WriteInteger(hash?.Get(context[2]) is null ? 0 : 1);
    }

    private static void ValueLength(CommandContext context)
    {
        if (TryFindHash(context, out var hash))
            context.Reply.WriteInteger(hash?.Get(context[2])?.Length ?? 0);
    }

    private static void Delete(CommandContext context)
    {
        if (!TryFindHash(context, out var hash))
            return;

        var removed = 0;
        for (var index = 2; hash is not null && index < context.ArgumentCount; index++)
            removed += hash.Remove(context[index]) ? 1 : 0;

        if (hash is { Count: 0 })
            context.Database.Remove(context[1]);
            
        else if (removed > 0)
            context.Database.NotifyWatchers(context[1]);

        context.Reply.WriteInteger(removed);
    }

    private static void IncrementBy(CommandContext context)
    {
        if (!CanonicalInteger.TryParse(context[3], out var increment))
        {
            context.Reply.WriteError(ErrorReplies.NotAnInteger);
            return;
        }

        if (!TryFindHash(context, out var hash))
            return;

        long value = 0;
        if (hash?.Get(context[2]) is { } current && !CanonicalInteger.TryParse(current, out value))
        {
            context.Reply.WriteError("ERR hash value is not an integer"u8);
            return;
        }

        if (!CheckedIncrement.TryAdd(value, increment, out var result))
        {
            context.Reply.WriteError(CheckedIncrement.OverflowError);
            return;
        }

        SetField(context, hash, context[2], CheckedIncrement.Format(result));
        context.Reply.WriteInteger(result);
    }

    private static void IncrementByFloat(CommandContext context)
    {
        if (!LongDouble.TryParse(context[3], out var increment))
        {
            context.Reply.WriteError("ERR value is not a valid float"u8);
            return;
        }

        if (!increment.IsFinite)
        {
            context.Reply.WriteError("ERR value is NaN or Infinity"u8);
            return;
        }

        if (!TryFindHash(context, out var hash))
            return;

        var value = ExtendedValue.Zero;
        if (hash?.Get(context[2]) is { } current && !LongDouble.TryParse(current, out value))
        {
            context.Reply.WriteError("ERR hash value is not a float"u8);
            return;
        }

        var sum = LongDouble.Add(value, increment);
        if (!sum.IsFinite)
        {
            context.Reply.WriteError("ERR increment would produce NaN or Infinity"u8);
            return;
        }

        var text = LongDouble.Format(sum);
        SetField(context, hash, context[2], text);
        context.Reply.WriteBulkString(text);
    }

    private static void Scan(CommandContext context)
    {
        if (!ScanOptions.TryParseCursor(context, 2, out _) || !TryFindHash(context, out var hash))
            return;

        if (hash is null)
        {
            WriteEmptyScan(context);
            return;
        }

        if (!ScanOptions.TryParse(context, firstOptionIndex: 3, allowType: false, allowNoValues: true, out var options))
            return;

        var matches = hash.Fields.Where(pair => options.MatchesPattern(context, pair.Key)).ToList();
        context.Reply.WriteArrayHeader(2);
        context.Reply.WriteBulkString(0);
        context.Reply.WriteArrayHeader(options.NoValues ? matches.Count : matches.Count * 2);
        foreach (var (field, value) in matches)
        {
            context.Reply.WriteBulkString(field);
            if (!options.NoValues)
                context.Reply.WriteBulkString(value);
        }
    }

    private static void WriteEmptyScan(CommandContext context)
    {
        context.Reply.WriteArrayHeader(2);
        context.Reply.WriteBulkString(0);
        context.Reply.WriteArrayHeader(0);
    }

    private static void WriteFields(CommandContext context, bool includeFields, bool includeValues)
    {
        if (!TryFindHash(context, out var hash))
            return;

        var perField = (includeFields ? 1 : 0) + (includeValues ? 1 : 0);
        context.Reply.WriteArrayHeader((hash?.Count ?? 0) * perField);
        foreach (var (field, value) in hash?.Fields ?? [])
        {
            if (includeFields)
                context.Reply.WriteBulkString(field);

            if (includeValues)
                context.Reply.WriteBulkString(value);
        }
    }

    private static bool TryFindHash(CommandContext context, out HashValue? hash)
    {
        var entry = context.Database.FindLive(context[1]);
        hash = entry?.Value as HashValue;
        if (entry is not null && hash is null)
        {
            context.Reply.WriteError(ErrorReplies.WrongType);
            return false;
        }

        return true;
    }

    private static bool TryValidateFieldValuePairs(CommandContext context)
    {
        var paired = context.ArgumentCount % 2 == 0;
        if (!paired)
            context.Reply.WriteError(context.Command.ArityError);

        return paired;
    }

    private static int SetPairs(CommandContext context, HashValue? hash)
    {
        var added = 0;
        for (var index = 2; index < context.ArgumentCount; index += 2)
        {
            hash = SetField(context, hash, context[index], context.Arguments.ToArray(index + 1), out var isNew);
            added += isNew ? 1 : 0;
        }

        return added;
    }

    private static void SetField(CommandContext context, HashValue? hash, ReadOnlySpan<byte> field, byte[] value) =>
        SetField(context, hash, field, value, out _);

    private static HashValue SetField(CommandContext context, HashValue? hash, ReadOnlySpan<byte> field, byte[] value, out bool isNew)
    {
        isNew = context.Database.SetHashField(context[1], ref hash, field, value);
        return hash;
    }
}
