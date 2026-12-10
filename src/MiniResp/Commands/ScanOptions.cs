using System.Buffers.Text;
using System.Text;
using MiniResp.Execution;
using MiniResp.Protocol;
using MiniResp.Text;

namespace MiniResp.Commands;

internal readonly record struct ScanOptions(int Count, int MatchIndex, int TypeIndex, bool NoValues)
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
        options = new ScanOptions(DefaultCount, MatchIndex: -1, TypeIndex: -1, NoValues: false);
        for (var index = firstOptionIndex; index < context.ArgumentCount; index++)
        {
            var option = context[index];
            var hasValue = index + 1 < context.ArgumentCount;
            var rejection = ErrorReplies.Syntax;
            ScanOptions? updated = option switch
            {
                _ when hasValue && Ascii.EqualsIgnoreCase(option, "COUNT"u8) => options.WithCount(context[++index], ref rejection),
                _ when hasValue && Ascii.EqualsIgnoreCase(option, "MATCH"u8) => options with { MatchIndex = ++index },
                _ when allowType && hasValue && Ascii.EqualsIgnoreCase(option, "TYPE"u8) => options with { TypeIndex = ++index },
                _ when allowNoValues && Ascii.EqualsIgnoreCase(option, "NOVALUES"u8) => options with { NoValues = true },
                _ => null,
            };
            if (updated is not { } accepted)
            {
                context.Reply.WriteError(rejection);
                return false;
            }

            options = accepted;
        }

        return true;
    }

    private ScanOptions? WithCount(ReadOnlySpan<byte> text, ref ReadOnlySpan<byte> rejection)
    {
        if (!CanonicalInteger.TryParse(text, out var requested))
        {
            rejection = ErrorReplies.NotAnInteger;
            return null;
        }

        return requested < 1 ? null : this with { Count = (int)Math.Min(requested, MaxCount) };
    }

    public bool MatchesPattern(CommandContext context, ReadOnlySpan<byte> name) =>
        MatchIndex < 0 || GlobPattern.IsMatch(context[MatchIndex], name);

    public bool MatchesType(CommandContext context, ReadOnlySpan<byte> typeName) =>
        TypeIndex < 0 || Ascii.EqualsIgnoreCase(context[TypeIndex], typeName);
}
