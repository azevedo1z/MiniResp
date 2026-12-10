using System.Net;
using System.Net.Sockets;
using StackExchange.Redis;
using StackExchange.Redis.Configuration;

namespace MiniResp.StackExchangeRedis;

/// <summary>
/// A StackExchange.Redis tunnel that connects every endpoint to a <see cref="MiniRespServer"/> through an
/// in-memory stream, so no socket is created.
/// </summary>
public sealed class MiniRespTunnel(MiniRespServer server) : Tunnel
{
    private readonly MiniRespServer _server = server ?? throw new ArgumentNullException(nameof(server));

    /// <summary>Returns <c>null</c>: the connection needs no socket.</summary>
    public override ValueTask<EndPoint?> GetSocketConnectEndpointAsync(EndPoint endpoint, CancellationToken cancellationToken) =>
        new((EndPoint?)null);

    /// <summary>Returns a new in-memory connection to the server.</summary>
    public override ValueTask<Stream?> BeforeAuthenticateAsync(
        EndPoint endpoint,
        ConnectionType connectionType,
        Socket? socket,
        CancellationToken cancellationToken) =>
        new(_server.ConnectInMemory());
}
