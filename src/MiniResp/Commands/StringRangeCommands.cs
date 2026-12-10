using MiniResp.Execution;
using MiniResp.Protocol;

namespace MiniResp.Commands;

internal static class StringRangeCommands
{
    private static ReadOnlySpan<byte> StringTooLongError => "ERR string exceeds maximum allowed size (proto-max-bulk-len)"u8;

    public static IEnumerable<CommandDefinition> Definitions =>
    [
        new("append", 3, Append),
        new("strlen", 2, Length),
        new("getrange", 4, GetRange),
        new("setrange", 4, SetRange),
    ];

    private static void Append(CommandContext context)
    {
        if (!StringCommands.TryFindString(context, context[1], out var entry, out var current))
            return;

        var suffix = context[2];
        var currentLength = current?.Length ?? 0;
        if (currentLength > RequestParser.MaxBulkLength - suffix.Length)
        {
            context.Reply.WriteError(StringTooLongError);
            return;
        }

        var combined = new byte[currentLength + suffix.Length];
        current?.CopyTo(combined, 0);
        suffix.CopyTo(combined.AsSpan(currentLength));
        StringCommands.StoreKeepingExpiry(context, entry, combined);
        context.Reply.WriteInteger(combined.Length);
    }

    private static void Length(CommandContext context)
    {
        if (StringCommands.TryFindString(context, context[1], out var value))
            context.Reply.WriteInteger(value?.Length ?? 0);
    }

    private static void GetRange(CommandContext context)
    {
        if (!CanonicalInteger.TryParse(context[2], out var start) || !CanonicalInteger.TryParse(context[3], out var end))
        {
            context.Reply.WriteError(ErrorReplies.NotAnInteger);
            return;
        }

        if (!StringCommands.TryFindString(context, context[1], out var value))
            return;

        context.Reply.WriteBulkString(SliceRange(value, start, end));
    }

    private static ReadOnlySpan<byte> SliceRange(byte[]? value, long start, long end)
    {
        var length = value?.Length ?? 0;

        if (start < 0 && end < 0 && start > end)
            return [];

        var first = FromStart(start, length);
        var last = Math.Min(FromStart(end, length), length - 1L);
        return first > last || length == 0 ? [] : value.AsSpan((int)first, (int)(last - first + 1));
    }

    private static long FromStart(long index, int length) => index < 0 ? Math.Max(0, length + index) : index;

    private static void SetRange(CommandContext context)
    {
        if (!CanonicalInteger.TryParse(context[2], out var offset))
        {
            context.Reply.WriteError(ErrorReplies.NotAnInteger);
            return;
        }

        if (offset < 0)
        {
            context.Reply.WriteError("ERR offset is out of range"u8);
            return;
        }

        if (!StringCommands.TryFindString(context, context[1], out var entry, out var current))
            return;

        var patch = context[3];
        if (patch.IsEmpty)
        {
            context.Reply.WriteInteger(current?.Length ?? 0);
            return;
        }

        if (offset > RequestParser.MaxBulkLength - patch.Length)
        {
            context.Reply.WriteError(StringTooLongError);
            return;
        }

        var result = Overwrite(current, offset, patch);
        StringCommands.StoreKeepingExpiry(context, entry, result);
        context.Reply.WriteInteger(result.Length);
    }

    private static byte[] Overwrite(byte[]? current, long offset, ReadOnlySpan<byte> patch)
    {
        var result = new byte[Math.Max(current?.Length ?? 0, offset + patch.Length)];
        current?.CopyTo(result, 0);
        patch.CopyTo(result.AsSpan((int)offset));

        return result;
    }
}
