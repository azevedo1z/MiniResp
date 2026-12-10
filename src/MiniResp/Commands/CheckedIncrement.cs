using System.Globalization;

namespace MiniResp.Commands;

internal static class CheckedIncrement
{
    public static ReadOnlySpan<byte> OverflowError => "ERR increment or decrement would overflow"u8;

    public static bool TryAdd(long value, long increment, out long result)
    {
        result = value + increment;
        return !((increment < 0 && value < 0 && increment < long.MinValue - value)
            || (increment > 0 && value > 0 && increment > long.MaxValue - value));
    }

    public static byte[] Format(long value)
    {
        Span<byte> digits = stackalloc byte[20];
        value.TryFormat(digits, out var length, format: default, CultureInfo.InvariantCulture);
        
        return digits[..length].ToArray();
    }
}
