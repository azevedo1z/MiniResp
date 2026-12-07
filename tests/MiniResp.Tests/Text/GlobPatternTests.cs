using System.Text;
using MiniResp.Text;

namespace MiniResp.Tests.Text;

public sealed class GlobPatternTests
{
    [Theory]
    [InlineData("*", "")]
    [InlineData("*", "anything")]
    [InlineData("h?llo", "hello")]
    [InlineData("h*llo", "hllo")]
    [InlineData("h*llo", "heeeello")]
    [InlineData("h[ae]llo", "hallo")]
    [InlineData("h[^e]llo", "hallo")]
    [InlineData("h[a-b]llo", "hbllo")]
    [InlineData("h[b-a]llo", "hallo")]
    [InlineData("h\\*llo", "h*llo")]
    [InlineData("h[\\]]llo", "h]llo")]
    [InlineData("user:*:name", "user:42:name")]
    [InlineData("*a*b*", "xxaxxbxx")]
    [InlineData("a\\", "a\\")]
    [InlineData("h[ae", "ha")]
    public void Pattern_matches(string pattern, string text)
    {
        Assert.True(GlobPattern.IsMatch(Bytes(pattern), Bytes(text)));
    }

    [Theory]
    [InlineData("h?llo", "hllo")]
    [InlineData("h[ae]llo", "hillo")]
    [InlineData("h[^e]llo", "hello")]
    [InlineData("h\\*llo", "hello")]
    [InlineData("a*b", "acbd")]
    [InlineData("", "a")]
    [InlineData("abc", "ABC")]
    public void Pattern_does_not_match(string pattern, string text)
    {
        Assert.False(GlobPattern.IsMatch(Bytes(pattern), Bytes(text)));
    }

    [Theory]
    [InlineData("DATA*", "databases")]
    [InlineData("[A-Z]b", "xB")]
    public void Pattern_matches_without_case_when_asked(string pattern, string text)
    {
        Assert.True(GlobPattern.IsMatch(Bytes(pattern), Bytes(text), ignoreCase: true));
    }

    private static byte[] Bytes(string text) => Encoding.Latin1.GetBytes(text);
}
