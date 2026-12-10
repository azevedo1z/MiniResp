using System.Buffers;
using System.Globalization;

namespace MiniResp.Protocol;

internal sealed class ReplyWriter(IBufferWriter<byte> output)
{
    /// <summary>
    /// Longest number line: the prefix, <c>long.MinValue</c> as text (20 bytes) and CRLF. Asking the output for this much
    /// lets a number be formatted straight into it.
    /// </summary>
    private const int MaxNumberLineLength = 23;

    private const int PrefixLength = 1;

    private const int CrLfLength = 2;

    public void WriteOk() => output.Write("+OK\r\n"u8);

    public void WriteSimpleString(ReadOnlySpan<byte> value) => WriteLine((byte)'+', value);

    public void WriteError(ReadOnlySpan<byte> message)
    {
        if (message.IndexOfAny((byte)'\r', (byte)'\n') < 0)
        {
            WriteLine((byte)'-', message);
            return;
        }

        var lineLength = PrefixLength + message.Length + CrLfLength;
        var span = output.GetSpan(lineLength);
        span[0] = (byte)'-';
        message.CopyTo(span[PrefixLength..]);

        var text = span.Slice(PrefixLength, message.Length);
        text.Replace((byte)'\r', (byte)' ');
        text.Replace((byte)'\n', (byte)' ');

        "\r\n"u8.CopyTo(span[(PrefixLength + message.Length)..]);
        output.Advance(lineLength);
    }

    public void WriteError(ReadOnlySpan<byte> prefix, ReadOnlySpan<byte> echoed, ReadOnlySpan<byte> suffix)
    {
        var length = prefix.Length + echoed.Length + suffix.Length;
        var rented = ArrayPool<byte>.Shared.Rent(length);

        prefix.CopyTo(rented);
        echoed.CopyTo(rented.AsSpan(prefix.Length));
        suffix.CopyTo(rented.AsSpan(prefix.Length + echoed.Length));

        WriteError(rented.AsSpan(0, length));
        ArrayPool<byte>.Shared.Return(rented);
    }

    public void WriteInteger(long value) => WriteNumberLine((byte)':', value);

    public void WriteBulkString(ReadOnlySpan<byte> value)
    {
        WriteNumberLine((byte)'$', value.Length);
        output.Write(value);
        output.Write("\r\n"u8);
    }

    public void WriteBulkString(long value)
    {
        Span<byte> digits = stackalloc byte[CanonicalInteger.MaxLength];
        value.TryFormat(digits, out var length, format: default, CultureInfo.InvariantCulture);
        WriteBulkString(digits[..length]);
    }

    public void WriteNullBulkString() => output.Write("$-1\r\n"u8);

    public void WriteNullableBulkString(byte[]? value)
    {
        if (value is null)
            WriteNullBulkString();
        else
            WriteBulkString(value);
    }

    public void WriteArrayHeader(int count) => WriteNumberLine((byte)'*', count);

    public void WriteNullArray() => output.Write("*-1\r\n"u8);

    public void WriteRaw(ReadOnlySpan<byte> bytes) => output.Write(bytes);

    private void WriteLine(byte prefix, ReadOnlySpan<byte> value)
    {
        var span = output.GetSpan(1);
        span[0] = prefix;

        output.Advance(1);
        output.Write(value);
        output.Write("\r\n"u8);
    }

    private void WriteNumberLine(byte prefix, long value)
    {
        var span = output.GetSpan(MaxNumberLineLength);
        span[0] = prefix;
        value.TryFormat(span[PrefixLength..], out var digitCount, format: default, CultureInfo.InvariantCulture);

        "\r\n"u8.CopyTo(span[(PrefixLength + digitCount)..]);
        output.Advance(PrefixLength + digitCount + CrLfLength);
    }
}
