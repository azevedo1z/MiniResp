namespace MiniResp.Text;

internal static class AsciiBytes
{
    /// <summary>The bytes C's <c>isspace</c> accepts: space, tab, newline, vertical tab, form feed and carriage return.</summary>
    public static bool IsSpace(byte value) =>
        value is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\v' or (byte)'\f' or (byte)'\r';

    public static bool TryParseHexDigit(byte digit, out int value)
    {
        value = digit switch
        {
            >= (byte)'0' and <= (byte)'9' => digit - '0',
            >= (byte)'a' and <= (byte)'f' => digit - 'a' + 10,
            >= (byte)'A' and <= (byte)'F' => digit - 'A' + 10,
            _ => -1,
        };
        return value >= 0;
    }
}
