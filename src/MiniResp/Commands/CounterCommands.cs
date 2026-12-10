using MiniResp.Execution;
using MiniResp.Protocol;
using MiniResp.Text;

namespace MiniResp.Commands;

internal static class CounterCommands
{
    public static IEnumerable<CommandDefinition> Definitions =>
    [
        new("incr", 2, static context => Increment(context, 1)),
        new("decr", 2, static context => Increment(context, -1)),
        new("incrby", 3, IncrementBy),
        new("decrby", 3, DecrementBy),
        new("incrbyfloat", 3, IncrementByFloat),
    ];

    private static void IncrementBy(CommandContext context)
    {
        if (CanonicalInteger.TryParse(context[2], out var increment))
            Increment(context, increment);
        else
            context.Reply.WriteError(ErrorReplies.NotAnInteger);
    }

    private static void DecrementBy(CommandContext context)
    {
        if (!CanonicalInteger.TryParse(context[2], out var decrement))
        {
            context.Reply.WriteError(ErrorReplies.NotAnInteger);
            return;
        }

        if (decrement == long.MinValue)
        {
            context.Reply.WriteError("ERR decrement would overflow"u8);
            return;
        }

        Increment(context, -decrement);
    }

    private static void Increment(CommandContext context, long increment)
    {
        if (!StringCommands.TryFindString(context, context[1], out var entry, out var current))
            return;

        long value = 0;
        if (current is not null && !CanonicalInteger.TryParse(current, out value))
        {
            context.Reply.WriteError(ErrorReplies.NotAnInteger);
            return;
        }

        if (!CheckedIncrement.TryAdd(value, increment, out var result))
        {
            context.Reply.WriteError(CheckedIncrement.OverflowError);
            return;
        }

        StringCommands.StoreKeepingExpiry(context, entry, CheckedIncrement.Format(result));
        context.Reply.WriteInteger(result);
    }

    private static void IncrementByFloat(CommandContext context)
    {
        if (!StringCommands.TryFindString(context, context[1], out var entry, out var current))
            return;

        var value = ExtendedValue.Zero;
        if ((current is not null && !LongDouble.TryParse(current, out value)) || !LongDouble.TryParse(context[2], out var increment))
        {
            context.Reply.WriteError("ERR value is not a valid float"u8);
            return;
        }

        var sum = LongDouble.Add(value, increment);
        if (!sum.IsFinite)
        {
            context.Reply.WriteError("ERR increment would produce NaN or Infinity"u8);
            return;
        }

        var text = LongDouble.Format(sum);
        StringCommands.StoreKeepingExpiry(context, entry, text);
        context.Reply.WriteBulkString(text);
    }
}
