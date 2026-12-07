namespace MiniResp.Tests.Commands;

public sealed class TimeCommandTests : FakeClockServerTest
{
    [Fact]
    public async Task Time_reads_seconds_and_microseconds_from_the_server_clock()
    {
        Assert.Equal("*2\r\n$10\r\n1767225600\r\n$1\r\n0\r\n", await SendAsync("TIME"));

        Clock.Advance(TimeSpan.FromMicroseconds(1_500_250));

        Assert.Equal("*2\r\n$10\r\n1767225601\r\n$6\r\n500250\r\n", await SendAsync("TIME"));
    }

    [Fact]
    public async Task Time_takes_no_arguments()
    {
        Assert.Equal("-ERR wrong number of arguments for 'time' command\r\n", await SendAsync("TIME x"));
    }
}
