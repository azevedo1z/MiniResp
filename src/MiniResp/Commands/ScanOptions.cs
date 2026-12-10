using System.Buffers.Text;
using System.Text;
using MiniResp.Execution;
using MiniResp.Protocol;
using MiniResp.Text;

namespace MiniResp.Commands;

internal sealed record ScanOptions(int Count, int MatchIndex, int TypeIndex, bool NoValues)
{
    /// <summary>Keys per page when no <c>COUNT</c> is given, as in the reference server; <c>MATCH</c> and <c>TYPE</c> filter the page afterwards.</summary>
    private const int DefaultCount = 10;

    /// <summary>Largest page size kept; <see cref="Storage.Database.Scan"/> reads one entry past the page to know whether more remain.</summary>
    private const int MaxCount = int.MaxValue - 1;

    public static bool TryParseCursor(CommandContext context, int index, out ulong cursor)
    {
        var text = context[index];
        if (Utf8Parser.TryParse(text, out cursor, out var consumed) && consumed == text.Length)
            return true;

        context.Reply.WriteError("ERR invalid cursor"u8);
        return false;
    }

    public static bool TryParse(CommandContext context, int firstOptionIndex, bool allowType, bool allowNoValues, out ScanOptions options)
    {
        options = new ScanOptions(DefaultCount, -1, -1, NoValues: false);
        for (var index = firstOptionIndex; index < context.ArgumentCount; index++)
        {
            var option = context[index];
            var hasValue = index + 1 < context.ArgumentCount;
            if (hasValue && Ascii.EqualsIgnoreCase(option, "COUNT"u8))
            {
                if (!TryParseCount(context, ++index, out var count))
                    return false;

                options = options with { Count = count };
            }
            
            else if (hasValue && Ascii.EqualsIgnoreCase(option, "MATCH"u8))
                options = options with { MatchIndex = ++index };

            else if (allowType && hasValue && Ascii.EqualsIgnoreCase(option, "TYPE"u8))
                options = options with { TypeIndex = ++index };

            else if (allowNoValues && Ascii.EqualsIgnoreCase(option, "NOVALUES"u8))
                options = options with { NoValues = true };

            else
            {
                context.Reply.WriteError(ErrorReplies.Syntax);
                return false;
            }
        }

        return true;
    }

    private static bool TryParseCount(CommandContext context, int index, out int count)
    {
        count = 0;
        if (!CanonicalInteger.TryParse(context[index], out var requested))
        {
            context.Reply.WriteError(ErrorReplies.NotAnInteger);
            return false;
        }

        if (requested < 1)
        {
            context.Reply.WriteError(ErrorReplies.Syntax);
            return false;
        }

        count = (int)Math.Min(requested, MaxCount);
        return true;
    }

    public bool MatchesPattern(CommandContext context, ReadOnlySpan<byte> name) =>
        MatchIndex < 0 || GlobPattern.IsMatch(context[MatchIndex], name);

    public bool MatchesType(CommandContext context, ReadOnlySpan<byte> typeName) =>
        TypeIndex < 0 || Ascii.EqualsIgnoreCase(context[TypeIndex], typeName);
}
