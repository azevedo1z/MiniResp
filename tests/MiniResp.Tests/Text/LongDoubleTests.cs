using System.Text;
using MiniResp.Text;

namespace MiniResp.Tests.Text;

public sealed class LongDoubleTests
{
    [Theory]
    [InlineData("0", "0.1", "0.1")]
    [InlineData("0.1", "0.2", "0.3")]
    [InlineData("0.3", "1.1", "1.4")]
    [InlineData("1.1", "2.2", "3.3")]
    [InlineData("12345.6789", "0.1", "12345.77889999999999926")]
    [InlineData("10.50", "0", "10.5")]
    [InlineData("10.5", "5.0e3", "5010.5")]
    [InlineData("5013.5", "-10000", "-4986.5")]
    [InlineData("0", "1e20", "100000000000000000000")]
    [InlineData("100000000000000000000", "1.5e28", "15000000100000000000082837504")]
    [InlineData("0", "0.000000000000000001", "0")]
    [InlineData("0", "1e-5", "0.00001")]
    [InlineData("3", "-3", "0")]
    [InlineData("0", "1.23456789012345678901234", "1.23456789012345679")]
    [InlineData("0", "9999999999999999.9", "9999999999999999.900390625")]
    [InlineData("-0.0", "-0.0", "0")]
    [InlineData("-0.0000000000000000001", "0", "0")]
    [InlineData("0", "0.000003814697265625", "0.00000381469726562")]
    [InlineData("0", "0.000011444091796875", "0.00001144409179688")]
    [InlineData("0", "0x1.8p3", "12")]
    [InlineData("12", "1e-4940", "12")]
    [InlineData("12", ".5", "12.5")]
    [InlineData("12.5", "5.", "17.5")]
    [InlineData("17.5", "+1", "18.5")]
    [InlineData("18.5", "1E2", "118.5")]
    [InlineData("1e2", "1", "101")]
    [InlineData("102", "0x10", "118")]
    [InlineData("100", "1.23456789e-10", "100.00000000012345679")]
    [InlineData("1", "-1.1", "-0.1")]
    [InlineData("-0.1", "123456789.123456789", "123456789.02345678900019266")]
    [InlineData("0", "0.000000000000000015", "0.00000000000000002")]
    [InlineData("1", "1e+2", "101")]
    [InlineData("101", "1.e3", "1101")]
    public void Sum_is_rounded_and_printed_like_the_reference_server(string current, string increment, string expected)
    {
        Assert.True(LongDouble.TryParse(Bytes(current), out var left));
        Assert.True(LongDouble.TryParse(Bytes(increment), out var right));

        var sum = LongDouble.Add(left, right);

        Assert.True(sum.IsFinite);
        Assert.Equal(expected, Encoding.ASCII.GetString(LongDouble.Format(sum)));
    }

    [Fact]
    public void Values_beyond_double_range_print_every_integer_digit()
    {
        Assert.True(LongDouble.TryParse("1e400"u8, out var value));

        var text = Encoding.ASCII.GetString(LongDouble.Format(value));

        Assert.Equal(401, text.Length);
        Assert.StartsWith("10000000000000000000281880683947586514586453433629052038625910693539685534008629862", text, StringComparison.Ordinal);
        Assert.EndsWith("4806343732497430221946880", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("nan")]
    [InlineData("-nan")]
    [InlineData("1e5000")]
    [InlineData("1e-5000")]
    [InlineData("1.5.")]
    [InlineData("1e")]
    [InlineData("0x")]
    [InlineData("0xg")]
    [InlineData(" 1")]
    [InlineData("1 ")]
    [InlineData("1\0")]
    public void Text_the_reference_server_rejects_is_not_a_valid_float(string text)
    {
        Assert.False(LongDouble.TryParse(Bytes(text), out _));
    }

    [Theory]
    [InlineData("inf")]
    [InlineData("-inf")]
    [InlineData("INFINITY")]
    public void Infinity_parses_but_is_not_finite(string text)
    {
        Assert.True(LongDouble.TryParse(Bytes(text), out var value));
        Assert.False(value.IsFinite);
    }

    [Fact]
    public void Sum_beyond_the_largest_finite_value_is_not_finite()
    {
        Assert.True(LongDouble.TryParse("1e4932"u8, out var large));

        Assert.False(LongDouble.Add(large, large).IsFinite);
    }

    [Fact]
    public void Infinities_of_opposite_sign_do_not_add_to_a_finite_value()
    {
        Assert.True(LongDouble.TryParse("inf"u8, out var positive));
        Assert.True(LongDouble.TryParse("-inf"u8, out var negative));

        Assert.False(LongDouble.Add(positive, negative).IsFinite);
    }

    private static byte[] Bytes(string text) => Encoding.Latin1.GetBytes(text);
}
