namespace MiniResp.Conformance.Cases;

internal static class CaseBuilder
{
    public static ConformanceCase Case(string name, params object[] steps) =>
        new(name, [.. steps.Select(step => step as ConformanceStep ?? ConformanceStep.Parse((string)step))]);

    public static ConformanceStep UnorderedElements(string text) => ConformanceStep.Parse(text, ReplyComparison.UnorderedElements);

    public static ConformanceStep UnorderedPairs(string text) => ConformanceStep.Parse(text, ReplyComparison.UnorderedPairs);

    public static ConformanceStep UnorderedScan(string text) => ConformanceStep.Parse(text, ReplyComparison.UnorderedScan);

    public static ConformanceStep UnorderedPairsScan(string text) => ConformanceStep.Parse(text, ReplyComparison.UnorderedPairsScan);

    public static ConformanceStep SameType(string text, string reason) =>
        ConformanceStep.Parse(text, ReplyComparison.SameType, reason);

    public static ConformanceStep OnOtherConnection(string text) => ConformanceStep.Parse(text) with { OnOtherConnection = true };

    public static ConformanceStep Replies(int count, string text) => ConformanceStep.Parse(text, replyCount: count);
}
