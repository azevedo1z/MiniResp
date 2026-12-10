using System.Buffers;
using System.Text;

namespace MiniResp.Tests.Protocol;

internal static class SequenceBuilder
{
    public static ReadOnlySequence<byte> FromText(string text) => new(Encoding.Latin1.GetBytes(text));

    public static ReadOnlySequence<byte> FromSegments(params byte[][] segments)
    {
        if (segments.Length == 0)
            return ReadOnlySequence<byte>.Empty;

        var first = new Segment(segments[0], 0);
        var last = first;
        foreach (var bytes in segments.Skip(1))
            last = last.Append(bytes);

        return new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length);
    }

    public static ReadOnlySequence<byte> Chunked(byte[] payload, int segmentSize) =>
        FromSegments([.. payload.Chunk(segmentSize)]);

    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public Segment(ReadOnlyMemory<byte> memory, long runningIndex)
        {
            Memory = memory;
            RunningIndex = runningIndex;
        }

        public Segment Append(ReadOnlyMemory<byte> memory)
        {
            var next = new Segment(memory, RunningIndex + Memory.Length);
            Next = next;
            return next;
        }
    }
}
