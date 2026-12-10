using System.Buffers;

namespace MiniResp.Protocol;

internal enum ParseStatus
{
    Command,

    Incomplete,

    ProtocolError,
}

internal static class RequestParser
{
    /// <summary>
    /// Longest count, length or inline line accepted before its CRLF. Real ones are a few bytes, so a longer one is
    /// garbage and gets a protocol error instead of being buffered.
    /// </summary>
    internal const int MaxLineLength = 64 * 1024;

    /// <summary>Largest single argument; the reference server's default <c>proto-max-bulk-len</c>.</summary>
    internal const int MaxBulkLength = 512 * 1024 * 1024;

    private const int CrLfLength = 2;

    private const string InvalidMultibulkLength = "invalid multibulk length";
    private const string InvalidBulkLength = "invalid bulk length";

    public static ParseStatus ParseNext(ref ReadOnlySequence<byte> buffer, CommandArguments arguments, out string? error)
    {
        error = null;
        while (!buffer.IsEmpty)
        {
            arguments.Clear();
            var reader = new SequenceReader<byte>(buffer);
            var status = reader.TryPeek(out var first) && first == (byte)'*'
                ? ParseMultibulk(ref reader, arguments, out error)
                : ParseInline(ref reader, arguments, out error);
            if (status != ParseStatus.Command)
                return status;

            buffer = buffer.Slice(reader.Position);
            if (arguments.Count > 0)
                return ParseStatus.Command;
        }

        return ParseStatus.Incomplete;
    }

    private static ParseStatus ParseMultibulk(ref SequenceReader<byte> reader, CommandArguments arguments, out string? error)
    {
        var start = reader;
        var status = ReadMultibulk(ref reader, sink: null, out error);
        if (status == ParseStatus.Command)
        {
            reader = start;
            ReadMultibulk(ref reader, arguments, out _);
        }

        return status;
    }

    private static ParseStatus ReadMultibulk(ref SequenceReader<byte> reader, CommandArguments? sink, out string? error)
    {
        error = null;
        reader.Advance(1);
        if (!TryReadLine(ref reader, out var countLine))
            return IncompleteOrLineTooLong(reader, "too big mbulk count string", out error);

        if (!TryParseInteger(countLine, out var count) || count > int.MaxValue)
        {
            error = InvalidMultibulkLength;
            return ParseStatus.ProtocolError;
        }

        for (var index = 0; index < count; index++)
        {
            if (!reader.TryRead(out var marker))
                return ParseStatus.Incomplete;

            if (marker != (byte)'$')
            {
                error = $"expected '$', got '{(char)marker}'";
                return ParseStatus.ProtocolError;
            }

            if (!TryReadLine(ref reader, out var lengthLine))
                return IncompleteOrLineTooLong(reader, "too big bulk count string", out error);

            if (!TryParseInteger(lengthLine, out var length) || length is < 0 or > MaxBulkLength)
            {
                error = InvalidBulkLength;
                return ParseStatus.ProtocolError;
            }

            if (reader.Remaining < length + CrLfLength)
                return ParseStatus.Incomplete;

            sink?.Add(reader.UnreadSequence.Slice(0, length));
            reader.Advance(length + CrLfLength);
        }

        return ParseStatus.Command;
    }

    private static bool TryReadLine(ref SequenceReader<byte> reader, out ReadOnlySequence<byte> line)
    {
        var lineStart = reader;
        if (reader.TryReadTo(out line, (byte)'\r') && !reader.End)
        {
            reader.Advance(1);
            return true;
        }

        reader = lineStart;
        return false;
    }

    private static ParseStatus IncompleteOrLineTooLong(SequenceReader<byte> reader, string message, out string? error)
    {
        if (reader.Remaining > MaxLineLength)
        {
            error = message;
            return ParseStatus.ProtocolError;
        }

        error = null;
        return ParseStatus.Incomplete;
    }

    private static bool TryParseInteger(in ReadOnlySequence<byte> text, out long value)
    {
        value = 0;
        if (text.Length > CanonicalInteger.MaxLength)
            return false;

        Span<byte> contiguous = stackalloc byte[(int)text.Length];
        text.CopyTo(contiguous);
        return CanonicalInteger.TryParse(contiguous, out value);
    }

    private static ParseStatus ParseInline(ref SequenceReader<byte> reader, CommandArguments arguments, out string? error)
    {
        error = null;
        if (!reader.TryReadTo(out ReadOnlySequence<byte> line, (byte)'\n'))
        {
            return IncompleteOrLineTooLong(reader, "too big inline request", out error);
        }

        if (line.IsSingleSegment)
            return SplitInline(line.FirstSpan, arguments, out error);

        var rented = ArrayPool<byte>.Shared.Rent((int)line.Length);
        try
        {
            line.CopyTo(rented);
            return SplitInline(rented.AsSpan(0, (int)line.Length), arguments, out error);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    private static ParseStatus SplitInline(ReadOnlySpan<byte> line, CommandArguments arguments, out string? error)
    {
        error = null;
        if (InlineSplitter.TrySplit(line, arguments))
            return ParseStatus.Command;

        error = "unbalanced quotes in request";
        return ParseStatus.ProtocolError;
    }
}
