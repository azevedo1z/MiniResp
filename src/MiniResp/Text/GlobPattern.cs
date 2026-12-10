namespace MiniResp.Text;

internal static class GlobPattern
{
    public static bool IsMatch(ReadOnlySpan<byte> pattern, ReadOnlySpan<byte> text, bool ignoreCase = false)
    {
        var patternIndex = 0;
        var textIndex = 0;
        var starIndex = -1;
        var textIndexAtStar = 0;

        while (textIndex < text.Length)
        {
            if (patternIndex < pattern.Length && pattern[patternIndex] == (byte)'*')
            {
                starIndex = patternIndex++;
                textIndexAtStar = textIndex;
            }
            else if (patternIndex < pattern.Length && MatchesOne(pattern, patternIndex, text[textIndex], ignoreCase, out var next))
            {
                patternIndex = next;
                textIndex++;
            }
            else if (starIndex >= 0)
            {
                patternIndex = starIndex + 1;
                textIndex = ++textIndexAtStar;
            }
            else
            {
                return false;
            }
        }

        while (patternIndex < pattern.Length && pattern[patternIndex] == (byte)'*')
            patternIndex++;

        return patternIndex == pattern.Length;
    }

    private static bool MatchesOne(ReadOnlySpan<byte> pattern, int index, byte value, bool ignoreCase, out int next)
    {
        switch (pattern[index])
        {
            case (byte)'?':
                next = index + 1;
                return true;
            case (byte)'[':
                return MatchesSet(pattern, index + 1, value, ignoreCase, out next);
            case (byte)'\\' when index + 1 < pattern.Length:
                next = index + 2;
                return SameByte(pattern[index + 1], value, ignoreCase);
            default:
                next = index + 1;
                return SameByte(pattern[index], value, ignoreCase);
        }
    }

    private static bool MatchesSet(ReadOnlySpan<byte> pattern, int index, byte value, bool ignoreCase, out int next)
    {
        var negated = index < pattern.Length && pattern[index] == (byte)'^';
        if (negated)
            index++;

        var matched = false;
        while (index < pattern.Length && pattern[index] != (byte)']')
        {
            if (pattern[index] == (byte)'\\' && index + 1 < pattern.Length)
            {
                matched |= SameByte(pattern[index + 1], value, ignoreCase);
                index += 2;
            }
            else if (index + 2 < pattern.Length && pattern[index + 1] == (byte)'-')
            {
                matched |= InRange(pattern[index], pattern[index + 2], value, ignoreCase);
                index += 3;
            }
            else
            {
                matched |= SameByte(pattern[index], value, ignoreCase);
                index++;
            }
        }

        next = Math.Min(index + 1, pattern.Length);
        return matched != negated;
    }

    private static bool InRange(byte start, byte end, byte value, bool ignoreCase)
    {
        if (start > end)
            (start, end) = (end, start);

        if (ignoreCase)
            (start, end, value) = (ToLower(start), ToLower(end), ToLower(value));

        return value >= start && value <= end;
    }

    private static bool SameByte(byte left, byte right, bool ignoreCase) =>
        left == right || (ignoreCase && ToLower(left) == ToLower(right));

    private static byte ToLower(byte value) => value is >= (byte)'A' and <= (byte)'Z' ? (byte)(value | 0x20) : value;
}
