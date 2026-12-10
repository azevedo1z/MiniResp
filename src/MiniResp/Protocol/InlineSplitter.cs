using MiniResp.Text;

namespace MiniResp.Protocol;

internal static class InlineSplitter
{
    public static bool TrySplit(ReadOnlySpan<byte> line, CommandArguments arguments)
    {
        var terminator = line.IndexOf((byte)0);
        if (terminator >= 0)
            line = line[..terminator];

        var position = 0;
        while (true)
        {
            while (position < line.Length && AsciiBytes.IsSpace(line[position]))
                position++;

            if (position == line.Length)
                return true;

            arguments.BeginArgument();
            if (!TryReadWord(line, ref position, arguments))
                return false;

            arguments.EndArgument();
        }
    }

    private static bool TryReadWord(ReadOnlySpan<byte> line, ref int position, CommandArguments arguments)
    {
        while (position < line.Length && !EndsUnquotedWord(line[position]))
        {
            var current = line[position++];
            var closed = current switch
            {
                (byte)'"' => TryReadDoubleQuoted(line, ref position, arguments),
                (byte)'\'' => TryReadSingleQuoted(line, ref position, arguments),
                _ => AppendPlain(current, arguments),
            };
            if (!closed)
                return false;
        }

        return true;
    }

    private static bool AppendPlain(byte value, CommandArguments arguments)
    {
        arguments.Append(value);
        return true;
    }

    private static bool TryReadDoubleQuoted(ReadOnlySpan<byte> line, ref int position, CommandArguments arguments)
    {
        while (position < line.Length)
        {
            var current = line[position];
            if (current == (byte)'\\' && position + 3 < line.Length && line[position + 1] == (byte)'x'
                && AsciiBytes.TryParseHexDigit(line[position + 2], out var high) && AsciiBytes.TryParseHexDigit(line[position + 3], out var low))
            {
                arguments.Append((byte)((high << 4) | low));
                position += 4;
            }

            else if (current == (byte)'\\' && position + 1 < line.Length)
            {
                arguments.Append(Unescape(line[position + 1]));
                position += 2;
            }

            else if (current == (byte)'"')
            {
                position++;
                return IsWordEndAfterQuote(line, position);
            }
            
            else
            {
                arguments.Append(current);
                position++;
            }
        }

        return false;
    }

    private static bool TryReadSingleQuoted(ReadOnlySpan<byte> line, ref int position, CommandArguments arguments)
    {
        while (position < line.Length)
        {
            var current = line[position];
            if (current == (byte)'\\' && position + 1 < line.Length && line[position + 1] == (byte)'\'')
            {
                arguments.Append((byte)'\'');
                position += 2;
            }
            else if (current == (byte)'\'')
            {
                position++;
                return IsWordEndAfterQuote(line, position);
            }
            else
            {
                arguments.Append(current);
                position++;
            }
        }

        return false;
    }

    private static bool IsWordEndAfterQuote(ReadOnlySpan<byte> line, int position) =>
        position == line.Length || AsciiBytes.IsSpace(line[position]);

    private static byte Unescape(byte escaped) => escaped switch
    {
        (byte)'n' => (byte)'\n',
        (byte)'r' => (byte)'\r',
        (byte)'t' => (byte)'\t',
        (byte)'b' => (byte)'\b',
        (byte)'a' => (byte)'\a',
        _ => escaped,
    };

    private static bool EndsUnquotedWord(byte value) =>
        value is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r';
}
