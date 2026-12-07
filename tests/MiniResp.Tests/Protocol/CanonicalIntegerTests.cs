using System.Text;
using MiniResp.Protocol;

namespace MiniResp.Tests.Protocol;

public sealed class CanonicalIntegerTests
{
    [Theory]
    [InlineData("0", 0L)]
    [InlineData("7", 7L)]
    [InlineData("-7", -7L)]
    [InlineData("9223372036854775807", long.MaxValue)]
    [InlineData("-9223372036854775808", long.MinValue)]
    public void Canonical_integer_is_parsed(string text, long expected)
    {
        Assert.True(CanonicalInteger.TryParse(Encoding.ASCII.GetBytes(text), out var value));
        Assert.Equal(expected, value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("-")]
    [InlineData("-0")]
    [InlineData("01")]
    [InlineData("+1")]
    [InlineData(" 1")]
    [InlineData("1 ")]
    [InlineData("1.0")]
    [InlineData("9223372036854775808")]
    [InlineData("-9223372036854775809")]
    [InlineData("99999999999999999999")]
    public void Non_canonical_or_overflowing_text_is_rejected(string text)
    {
        Assert.False(CanonicalInteger.TryParse(Encoding.ASCII.GetBytes(text), out _));
    }
}
