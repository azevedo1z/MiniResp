namespace MiniResp.Protocol;

internal static class CanonicalInteger
{
    /// <summary>Length of <c>long.MinValue</c> as text, the longest a <c>long</c> can be.</summary>
    internal const int MaxLength = 20;

    public static bool TryParse(ReadOnlySpan<byte> text, out long value)
    {
        value = 0;
        if (text.IsEmpty || text.Length > MaxLength)
            return false;

        if (text is [(byte)'0'])
            return true;

        var negative = text[0] == (byte)'-';
        var digits = negative ? text[1..] : text;
        if (digits.IsEmpty || digits[0] is < (byte)'1' or > (byte)'9')
            return false;

        long accumulated = 0;
        foreach (var digit in digits)
        {
            if (digit is < (byte)'0' or > (byte)'9')
                return false;

            var next = (accumulated * 10) - (digit - '0');
            if (accumulated < long.MinValue / 10 || next > accumulated)
                return false;

            accumulated = next;
        }

        if (negative)
        {
            value = accumulated;
            return true;
        }

        if (accumulated == long.MinValue)
            return false;

        value = -accumulated;
        return true;
    }
}
