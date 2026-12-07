using System.Buffers;
using System.Text;
using MiniResp.Protocol;

namespace MiniResp.Tests.Protocol;

public sealed class ReplyWriterTests
{
    [Fact]
    public void Simple_string_is_written_with_plus_prefix()
    {
        Assert.Equal("+PONG\r\n", WrittenText(writer => writer.WriteSimpleString("PONG"u8)));
    }

    [Fact]
    public void Ok_is_the_simple_string_ok()
    {
        Assert.Equal("+OK\r\n", WrittenText(writer => writer.WriteOk()));
    }

    [Fact]
    public void Error_is_written_with_minus_prefix()
    {
        Assert.Equal("-ERR syntax error\r\n", WrittenText(writer => writer.WriteError("ERR syntax error"u8)));
    }

    [Theory]
    [InlineData(0L, ":0\r\n")]
    [InlineData(-1L, ":-1\r\n")]
    [InlineData(long.MaxValue, ":9223372036854775807\r\n")]
    [InlineData(long.MinValue, ":-9223372036854775808\r\n")]
    public void Integer_is_written_in_decimal(long value, string expected)
    {
        Assert.Equal(expected, WrittenText(writer => writer.WriteInteger(value)));
    }

    [Fact]
    public void Bulk_string_carries_its_length_and_raw_bytes()
    {
        byte[] value = [0, 13, 10, 255];

        var written = WrittenBytes(writer => writer.WriteBulkString(value));

        Assert.Equal([.. "$4\r\n"u8, 0, 13, 10, 255, .. "\r\n"u8], written);
    }

    [Fact]
    public void Empty_bulk_string_is_not_null()
    {
        Assert.Equal("$0\r\n\r\n", WrittenText(writer => writer.WriteBulkString([])));
    }

    [Fact]
    public void Null_bulk_string_has_length_minus_one()
    {
        Assert.Equal("$-1\r\n", WrittenText(writer => writer.WriteNullBulkString()));
    }

    [Fact]
    public void Array_header_is_followed_by_its_elements()
    {
        var written = WrittenText(writer =>
        {
            writer.WriteArrayHeader(2);
            writer.WriteBulkString("a"u8);
            writer.WriteInteger(1);
        });

        Assert.Equal("*2\r\n$1\r\na\r\n:1\r\n", written);
    }

    [Fact]
    public void Null_array_has_length_minus_one()
    {
        Assert.Equal("*-1\r\n", WrittenText(writer => writer.WriteNullArray()));
    }

    [Fact]
    public void Large_bulk_string_is_written_completely()
    {
        var value = new byte[300_000];
        new Random(7).NextBytes(value);

        var headerLength = "$300000\r\n".Length;

        var written = WrittenBytes(writer => writer.WriteBulkString(value));

        Assert.Equal(value, written.AsSpan(headerLength, value.Length).ToArray());
        Assert.Equal(headerLength + value.Length + "\r\n".Length, written.Length);
    }

    private static string WrittenText(Action<ReplyWriter> write) => Encoding.Latin1.GetString(WrittenBytes(write));

    private static byte[] WrittenBytes(Action<ReplyWriter> write)
    {
        var output = new ArrayBufferWriter<byte>();
        write(new ReplyWriter(output));
        return output.WrittenSpan.ToArray();
    }
}
