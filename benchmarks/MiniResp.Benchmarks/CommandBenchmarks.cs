using BenchmarkDotNet.Attributes;

namespace MiniResp.Benchmarks;

[MemoryDiagnoser]
public class CommandBenchmarks
{
    private MiniRespServer? _server;
    private RawRespClient? _client;

    private MiniRespServer Server => _server ?? throw new InvalidOperationException("GlobalSetup starts the server.");

    private RawRespClient Client => _client ?? throw new InvalidOperationException("GlobalSetup connects the client.");

    [Params("TCP", "in-memory stream")]
    public string Transport { get; set; } = "TCP";

    [GlobalSetup]
    public async Task StartAsync()
    {
        _server = await MiniRespServer.StartAsync();
        _client = Transport == "TCP"
            ? await RawRespClient.ConnectAsync(_server.EndPoint)
            : new RawRespClient(_server.ConnectInMemory());
    }

    [GlobalCleanup]
    public async Task StopAsync()
    {
        await Client.DisposeAsync();
        await Server.DisposeAsync();
    }

    [Benchmark(Description = "SET then GET")]
    public async Task SetThenGet()
    {
        await Client.RoundTripAsync(RawRespClient.SetRequest, RawRespClient.OkReplyLength);
        await Client.RoundTripAsync(RawRespClient.GetRequest, RawRespClient.GetReplyLength);
    }
}
