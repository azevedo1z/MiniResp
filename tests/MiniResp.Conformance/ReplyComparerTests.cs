namespace MiniResp.Conformance;

public sealed class ReplyComparerTests
{
    [Theory]
    [InlineData("*2\r\n$1\r\na\r\n$1\r\nb\r\n", "*2\r\n$1\r\nb\r\n$1\r\na\r\n", ReplyComparison.UnorderedElements, true)]
    [InlineData("*2\r\n$1\r\na\r\n$1\r\nb\r\n", "*2\r\n$1\r\na\r\n$1\r\nc\r\n", ReplyComparison.UnorderedElements, false)]
    [InlineData("*2\r\n$1\r\na\r\n$1\r\na\r\n", "*1\r\n$1\r\na\r\n", ReplyComparison.UnorderedElements, false)]
    [InlineData("*0\r\n", "*-1\r\n", ReplyComparison.UnorderedElements, false)]
    [InlineData("*-1\r\n", "*0\r\n", ReplyComparison.UnorderedPairs, false)]
    [InlineData("*-1\r\n", "*-1\r\n", ReplyComparison.Exact, true)]
    [InlineData("*4\r\n$1\r\na\r\n$1\r\n1\r\n$1\r\nb\r\n$1\r\n2\r\n", "*4\r\n$1\r\nb\r\n$1\r\n2\r\n$1\r\na\r\n$1\r\n1\r\n", ReplyComparison.UnorderedPairs, true)]
    [InlineData("*4\r\n$1\r\na\r\n$1\r\n1\r\n$1\r\nb\r\n$1\r\n2\r\n", "*4\r\n$1\r\na\r\n$1\r\n2\r\n$1\r\nb\r\n$1\r\n1\r\n", ReplyComparison.UnorderedPairs, false)]
    [InlineData("*2\r\n$1\r\n0\r\n*2\r\n$1\r\na\r\n$1\r\nb\r\n", "*2\r\n$1\r\n0\r\n*2\r\n$1\r\nb\r\n$1\r\na\r\n", ReplyComparison.UnorderedScan, true)]
    [InlineData("*2\r\n$1\r\n0\r\n*0\r\n", "*2\r\n$1\r\n5\r\n*0\r\n", ReplyComparison.UnorderedScan, false)]
    [InlineData(":1\r\n", ":2\r\n", ReplyComparison.SameType, true)]
    [InlineData(":1\r\n", "$1\r\n1\r\n", ReplyComparison.SameType, false)]
    [InlineData("+OK\r\n", "+OK\r\n", ReplyComparison.UnorderedElements, false)]
    public void Replies_are_equivalent_only_under_the_requested_comparison(string reference, string actual, ReplyComparison comparison, bool expected)
    {
        Assert.Equal(expected, ReplyComparer.AreEquivalent(reference, actual, comparison));
    }
}
