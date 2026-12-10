using System.Globalization;
using System.Net;
using System.Net.Sockets;
using BenchmarkDotNet.Attributes;
using Garnet;

namespace MiniResp.Benchmarks;

[MemoryDiagnoser]
public class StartupBenchmarks
{
    [Benchmark(Baseline = true, Description = "MiniResp, TCP")]
    public async Task MiniRespOverTcp()
    {
        await using var server = await MiniRespServer.StartAsync();
        await using var client = await RawRespClient.ConnectAsync(server.EndPoint);
        await client.RoundTripAsync(RawRespClient.PingRequest, RawRespClient.PongReplyLength);
    }

    [Benchmark(Description = "MiniResp, in-memory stream")]
    public async Task MiniRespInMemory()
    {
        await using var server = await MiniRespServer.StartAsync();
        await using var client = new RawRespClient(server.ConnectInMemory());
        await client.RoundTripAsync(RawRespClient.PingRequest, RawRespClient.PongReplyLength);
    }

    [Benchmark(Description = "Garnet in-process, TCP")]
    public async Task GarnetOverTcp()
    {
        var port = FreeLoopbackPort();
        using var server = new GarnetServer(["--bind", "127.0.0.1", "--port", port.ToString(CultureInfo.InvariantCulture)]);
        server.Start();
        await using var client = await RawRespClient.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port));
        await client.RoundTripAsync(RawRespClient.PingRequest, RawRespClient.PongReplyLength);
    }

    private static int FreeLoopbackPort()
    {
        using var probe = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        probe.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return probe.LocalEndPoint is IPEndPoint endPoint
            ? endPoint.Port
            : throw new InvalidOperationException("The probe socket has no local endpoint after binding.");
    }
}
