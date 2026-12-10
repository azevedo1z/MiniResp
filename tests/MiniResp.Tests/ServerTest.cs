using MiniResp.Testing;

namespace MiniResp.Tests;

public abstract class ServerTest : IAsyncLifetime
{
    protected const string WrongType = "-WRONGTYPE Operation against a key holding the wrong kind of value\r\n";

    private RespConnection? _client;
    private MiniRespServer? _server;

    protected MiniRespServer Server => _server ?? throw new InvalidOperationException("The server starts in InitializeAsync.");

    internal RespConnection Client => _client ?? throw new InvalidOperationException("The client connects in InitializeAsync.");

    protected virtual MiniRespOptions CreateOptions() => new();

    public async ValueTask InitializeAsync()
    {
        _server = await MiniRespServer.StartAsync(CreateOptions());
        _client = await RespConnection.ConnectAsync(_server.EndPoint);
    }

    public async ValueTask DisposeAsync()
    {
        if (_client is not null)
            await _client.DisposeAsync();

        if (_server is not null)
            await _server.DisposeAsync();

        GC.SuppressFinalize(this);
    }

    protected Task<string> SendAsync(string commandLine) => Client.SendAsync(commandLine.Split(' '));

    internal async Task<RespConnection> ConnectAnotherClientAsync() => await RespConnection.ConnectAsync(Server.EndPoint);
}
