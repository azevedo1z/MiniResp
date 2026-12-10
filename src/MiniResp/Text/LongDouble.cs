using System.Globalization;
using System.Numerics;
using System.Text;

namespace MiniResp.Text;

/// <summary>
/// An x87 80-bit <c>long double</c>: the value is (-1)^<see cref="IsNegative"/> * <see cref="Mantissa"/> * 2^<see cref="Exponent"/>,
/// or an infinity with that sign.
/// </summary>
internal readonly record struct ExtendedValue(bool IsNegative, ulong Mantissa, int Exponent, bool IsInfinity)
{
    public static ExtendedValue Zero => default;

    public static ExtendedValue SignedZero(bool isNegative) => new(isNegative, 0, 0, IsInfinity: false);

    public static ExtendedValue Infinity(bool isNegative) => new(isNegative, 0, 0, IsInfinity: true);

    public bool IsFinite => !IsInfinity;
}

/// <summary>
/// The arithmetic behind <c>INCRBYFLOAT</c> and <c>HINCRBYFLOAT</c>. The reference server computes them in C <c>long double</c>,
/// which on x86-64 is the x87 80-bit format, so this emulates it exactly with <see cref="BigInteger"/>: parsing as
/// <c>strtold</c>, round-half-even addition and <c>%.17Lf</c> printing. Replies then match byte for byte, including
/// the format's noise digits (12345.6789 + 0.1 = 12345.77889999999999926).
/// </summary>
internal static class LongDouble
{
    /// <summary>Significand width of the x87 extended format, stored here as an integer.</summary>
    private const int MantissaBits = 64;

    /// <summary>Exponent of the smallest normal x87 value, for a significand read as a binary fraction 1.xxx.</summary>
    private const int X87MinNormalExponent = -16382;

    /// <summary>Exponent of the largest finite x87 value, for a significand read as a binary fraction 1.xxx.</summary>
    private const int X87MaxExponent = 16383;

    /// <summary>Smallest exponent for the integer <see cref="ExtendedValue.Mantissa"/>; below the normal range values become subnormal.</summary>
    private const int MinExponent = X87MinNormalExponent - (MantissaBits - 1);

    /// <summary>Largest exponent for the integer <see cref="ExtendedValue.Mantissa"/>; beyond it a value is infinite.</summary>
    private const int MaxExponent = X87MaxExponent - (MantissaBits - 1);

    /// <summary>Text of this length or longer is not a valid float, as in the reference server (probed: 5119 bytes parse, 5120 do not).</summary>
    private const int MaxTextLength = 5 * 1024;

    /// <summary>
    /// Bounds on a decimal's magnitude (its exponent plus its digit count) outside which it cannot land in the x87 range
    /// (about 1.19e4932 down to 3.6e-4951); such text is rejected before computing a power of ten that large.
    /// </summary>
    private const int MaxDecimalMagnitude = 4934;

    /// <inheritdoc cref="MaxDecimalMagnitude"/>
    private const int MinDecimalMagnitude = -4952;

    /// <summary>Fraction digits the reference server prints (<c>%.17Lf</c>) before trailing zeros are trimmed.</summary>
    private const int PrintedFractionDigits = 17;

    /// <summary>Cap on an exponent while its digits are read, so a long exponent cannot overflow; anything this large is out of range anyway.</summary>
    private const long ExponentSaturation = 1_000_000;

    /// <summary>The bit that tells ASCII upper and lower case letters apart; OR-ing it in lowercases a letter.</summary>
    private const int AsciiLowercaseBit = 0x20;

    private const int BitsPerHexDigit = 4;

    private static readonly BigInteger FractionScale = BigInteger.Pow(10, PrintedFractionDigits);
    private static readonly BigInteger SmallestNormalMantissa = BigInteger.One << (MantissaBits - 1);
    private static readonly BigInteger MantissaLimit = BigInteger.One << MantissaBits;

    public static bool TryParse(ReadOnlySpan<byte> text, out ExtendedValue value)
    {
        value = default;
        if (text.IsEmpty || text.Length >= MaxTextLength || AsciiBytes.IsSpace(text[0]))
            return false;

        var negative = text[0] == (byte)'-';
        var unsigned = text[0] is (byte)'-' or (byte)'+' ? text[1..] : text;
        if (Ascii.EqualsIgnoreCase(unsigned, "inf"u8) || Ascii.EqualsIgnoreCase(unsigned, "infinity"u8))
        {
            value = ExtendedValue.Infinity(negative);
            return true;
        }

        return unsigned.Length > 2 && unsigned[0] == (byte)'0' && (unsigned[1] | AsciiLowercaseBit) == (byte)'x'
            ? TryParseHexadecimal(unsigned[2..], negative, out value)
            : TryParseDecimal(unsigned, negative, out value);
    }

    public static ExtendedValue Add(ExtendedValue left, ExtendedValue right)
    {
        if (left.IsInfinity || right.IsInfinity)
            return ExtendedValue.Infinity(left.IsInfinity ? left.IsNegative : right.IsNegative);

        var exponent = Math.Min(left.Exponent, right.Exponent);
        var sum = SignedMantissa(left) << (left.Exponent - exponent);
        sum += SignedMantissa(right) << (right.Exponent - exponent);
        var negative = sum.Sign < 0 || (sum.IsZero && left.IsNegative && right.IsNegative);
        var magnitude = BigInteger.Abs(sum);

        var (numerator, denominator) = ScaleByPowerOfTwo(magnitude, BigInteger.One, exponent);
        return Round(numerator, denominator, negative);
    }

    public static byte[] Format(ExtendedValue value)
    {
        var (numerator, denominator) = ScaleByPowerOfTwo(new BigInteger(value.Mantissa) * FractionScale, BigInteger.One, value.Exponent);

        var digits = DivideRoundingHalfToEven(numerator, denominator).ToString(CultureInfo.InvariantCulture)
            .PadLeft(PrintedFractionDigits + 1, '0');

        var integerPart = digits[..^PrintedFractionDigits];
        var fraction = digits[^PrintedFractionDigits..].TrimEnd('0');
        var text = fraction.Length == 0 ? integerPart : $"{integerPart}.{fraction}";
        var isZero = integerPart == "0" && fraction.Length == 0;

        return Encoding.ASCII.GetBytes(value.IsNegative && !isZero ? $"-{text}" : text);
    }

    private static bool TryParseDecimal(ReadOnlySpan<byte> text, bool negative, out ExtendedValue value)
    {
        value = default;
        var position = 0;
        var significand = BigInteger.Zero;
        var digitCount = 0;
        var fractionDigits = 0;
        var seenPoint = false;

        for (; position < text.Length; position++)
        {
            var current = text[position];
            if (current == (byte)'.' && !seenPoint)
                seenPoint = true;

            else if (char.IsAsciiDigit((char)current))
            {
                significand = (significand * 10) + (current - '0');
                digitCount++;
                fractionDigits += seenPoint ? 1 : 0;
            }

            else
                break;
        }

        if (digitCount == 0)
            return false;

        var exponent = ReadOptionalExponent(text, ref position, (byte)'e');
        if (position != text.Length)
            return false;

        var scale = exponent - fractionDigits;
        if (significand.IsZero)
        {
            value = ExtendedValue.SignedZero(negative);
            return true;
        }

        var magnitude = scale + (long)significand.ToString(CultureInfo.InvariantCulture).Length;
        if (magnitude is > MaxDecimalMagnitude or < MinDecimalMagnitude)
            return false;

        var (numerator, denominator) = ScaleByPowerOfTen(significand, scale);
        value = Round(numerator, denominator, negative);

        return IsInRange(value);
    }

    private static bool TryParseHexadecimal(ReadOnlySpan<byte> text, bool negative, out ExtendedValue value)
    {
        value = default;
        var position = 0;
        var significand = BigInteger.Zero;
        var digitCount = 0;
        long binaryScale = 0;
        var seenPoint = false;
        for (; position < text.Length; position++)
        {
            var current = text[position];
            if (current == (byte)'.' && !seenPoint)
            {
                seenPoint = true;
            }
            else if (AsciiBytes.TryParseHexDigit(current, out var digit))
            {
                significand = (significand << BitsPerHexDigit) + digit;
                digitCount++;
                binaryScale -= seenPoint ? BitsPerHexDigit : 0;
            }
            else
                break;
        }

        if (digitCount == 0)
            return false;

        var exponent = ReadOptionalExponent(text, ref position, (byte)'p');
        if (position != text.Length)
            return false;

        binaryScale += exponent;
        if (significand.IsZero)
        {
            value = ExtendedValue.SignedZero(negative);
            return true;
        }

        var magnitude = binaryScale + (long)significand.GetBitLength();
        if (magnitude > MaxExponent + MantissaBits || magnitude < MinExponent - 1)
            return false;

        var (numerator, denominator) = ScaleByPowerOfTwo(significand, BigInteger.One, binaryScale);
        value = Round(numerator, denominator, negative);
        return IsInRange(value);
    }

    private static bool IsInRange(ExtendedValue value) => value.IsFinite && value.Mantissa != 0;

    /// <summary>
    /// Reads the exponent that follows <paramref name="marker"/>, or returns zero when there is none; a marker with no
    /// digits is left unread, so the caller sees it as trailing text.
    /// </summary>
    private static long ReadOptionalExponent(ReadOnlySpan<byte> text, ref int position, byte marker)
    {
        if (position == text.Length || (text[position] | AsciiLowercaseBit) != marker)
            return 0;

        var start = position + 1;
        var negative = start < text.Length && text[start] == (byte)'-';

        if (start < text.Length && text[start] is (byte)'-' or (byte)'+')
            start++;

        long exponent = 0;
        var end = start;
        while (end < text.Length && char.IsAsciiDigit((char)text[end]))
        {
            exponent = Math.Min((exponent * 10) + (text[end] - '0'), ExponentSaturation);
            end++;
        }

        if (end == start)
            return 0;

        position = end;

        return negative ? -exponent : exponent;
    }

    private static ExtendedValue Round(BigInteger numerator, BigInteger denominator, bool negative)
    {
        if (numerator.IsZero)
            return ExtendedValue.SignedZero(negative);

        var exponent = (int)(numerator.GetBitLength() - denominator.GetBitLength()) - MantissaBits;
        while (true)
        {
            var quotient = ScaledQuotient(numerator, denominator, exponent);
            if (quotient >= MantissaLimit)
                exponent++;
            else if (quotient < SmallestNormalMantissa)
                exponent--;
            else
                break;
        }

        exponent = Math.Max(exponent, MinExponent);
        var (scaledNumerator, scaledDenominator) = ScaleByPowerOfTwo(numerator, denominator, -exponent);
        var mantissa = DivideRoundingHalfToEven(scaledNumerator, scaledDenominator);
        if (mantissa == MantissaLimit)
        {
            mantissa = SmallestNormalMantissa;
            exponent++;
        }

        return exponent > MaxExponent
            ? ExtendedValue.Infinity(negative)
            : new ExtendedValue(negative, (ulong)mantissa, exponent, IsInfinity: false);
    }

    /// <summary>The integer part of (<paramref name="numerator"/> / <paramref name="denominator"/>) / 2^<paramref name="exponent"/>.</summary>
    private static BigInteger ScaledQuotient(BigInteger numerator, BigInteger denominator, int exponent)
    {
        var (scaledNumerator, scaledDenominator) = ScaleByPowerOfTwo(numerator, denominator, -exponent);
        return scaledNumerator / scaledDenominator;
    }

    /// <summary>
    /// The fraction <paramref name="numerator"/> / <paramref name="denominator"/> times 2^<paramref name="exponent"/>, with the
    /// power on whichever side keeps both parts integers.
    /// </summary>
    private static (BigInteger Numerator, BigInteger Denominator) ScaleByPowerOfTwo(BigInteger numerator, BigInteger denominator, long exponent) =>
        exponent >= 0
            ? (numerator << (int)exponent, denominator)
            : (numerator, denominator << (int)-exponent);

    /// <summary><paramref name="value"/> times 10^<paramref name="exponent"/> as a fraction, with the power on whichever side keeps both parts integers.</summary>
    private static (BigInteger Numerator, BigInteger Denominator) ScaleByPowerOfTen(BigInteger value, long exponent) =>
        exponent >= 0
            ? (value * BigInteger.Pow(10, (int)exponent), BigInteger.One)
            : (value, BigInteger.Pow(10, (int)-exponent));

    private static BigInteger DivideRoundingHalfToEven(BigInteger numerator, BigInteger denominator)
    {
        var quotient = BigInteger.DivRem(numerator, denominator, out var remainder);
        return quotient + RoundingCarry(remainder, denominator, quotient);
    }

    private static int RoundingCarry(BigInteger remainder, BigInteger denominator, BigInteger quotient)
    {
        var comparison = (remainder << 1).CompareTo(denominator);
        return comparison > 0 || (comparison == 0 && !quotient.IsEven) ? 1 : 0;
    }

    private static BigInteger SignedMantissa(ExtendedValue value) =>
        value.IsNegative ? -new BigInteger(value.Mantissa) : new BigInteger(value.Mantissa);
}
