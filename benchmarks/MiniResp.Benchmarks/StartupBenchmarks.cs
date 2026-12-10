using System.Globalization;
using System.Net;
using System.Net.Sockets;
using BenchmarkDotNet.Attributes;
using Garnet;

namespace MiniResp.Benchmarks;

/// <summary>
/// Starts a server, connects, sends PING and disposes. The counts are fixed because a default run leaves thousands of
/// loopback sockets in TIME_WAIT and exhausts the ephemeral ports.
/// </summary>
[MemoryDiagnoser]
[InvocationCount(64, unrollFactor: 1)]
[WarmupCount(3)]
[IterationCount(20)]
public class StartupBenchmarks
{
    private int _garnetPort;

    [GlobalSetup(Target = nameof(GarnetOverTcp))]
    public void ChooseGarnetPort() => _garnetPort = FreeLoopbackPort();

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
        using var server = new GarnetServer(["--bind", "127.0.0.1", "--port", _garnetPort.ToString(CultureInfo.InvariantCulture)]);
        server.Start();
        await using var client = await RawRespClient.ConnectAsync(new IPEndPoint(IPAddress.Loopback, _garnetPort));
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
