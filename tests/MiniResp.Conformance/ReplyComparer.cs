namespace MiniResp.Conformance;

internal static class ReplyComparer
{
    public static bool AreEquivalent(string reference, string actual, ReplyComparison comparison) => comparison switch
    {
        ReplyComparison.Exact => reference == actual,
        ReplyComparison.SameType => reference.Length > 0 && actual.Length > 0 && reference[0] == actual[0],
        ReplyComparison.UnorderedElements => SameMultiset(Elements(reference), Elements(actual)),
        ReplyComparison.UnorderedPairs => SameMultiset(Pairs(reference), Pairs(actual)),
        ReplyComparison.UnorderedScan => SameScan(reference, actual, Elements),
        ReplyComparison.UnorderedPairsScan => SameScan(reference, actual, Pairs),
        _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
    };

    private static bool SameScan(string reference, string actual, Func<string, List<string>?> splitItems)
    {
        var referenceParts = Elements(reference);
        var actualParts = Elements(actual);
        return referenceParts is [var referenceCursor, var referenceItems]
            && actualParts is [var actualCursor, var actualItems]
            && referenceCursor == actualCursor
            && SameMultiset(splitItems(referenceItems), splitItems(actualItems));
    }

    private static bool SameMultiset(IReadOnlyList<string>? left, IReadOnlyList<string>? right) =>
        left is not null && right is not null && left.Order(StringComparer.Ordinal).SequenceEqual(right.Order(StringComparer.Ordinal));

    private static List<string>? Pairs(string reply)
    {
        var elements = Elements(reply);
        return elements?.Chunk(2).Select(pair => string.Concat(pair)).ToList();
    }

    private static List<string>? Elements(string reply)
    {
        if (!reply.StartsWith('*'))
            return null;

        var position = 0;
        var count = ReadHeader(reply, ref position);
        if (count < 0)
            return null;

        var elements = new List<string>();
        for (var index = 0; index < count; index++)
        {
            var start = position;
            SkipValue(reply, ref position);
            elements.Add(reply[start..position]);
        }

        return elements;
    }

    private static void SkipValue(string reply, ref int position)
    {
        var type = reply[position];
        var length = ReadHeader(reply, ref position);
        if (type == '$' && length >= 0)
        {
            position += (int)length + 2;
        }
        else if (type == '*')
        {
            for (var index = 0; index < length; index++)
                SkipValue(reply, ref position);
        }
    }

    private static long ReadHeader(string reply, ref int position)
    {
        var end = reply.IndexOf("\r\n", position, StringComparison.Ordinal);
        var type = reply[position];
        var number = type is '*' or '$' ? long.Parse(reply.AsSpan(position + 1, end - position - 1)) : 0;
        position = end + 2;
        return number;
    }
}
