using StackExchange.Redis;

namespace MiniResp.StackExchangeRedis;

/// <summary>Connects StackExchange.Redis to a <see cref="MiniRespServer"/> without a socket.</summary>
public static class MiniRespServerExtensions
{
    /// <summary>
    /// Creates client options whose only endpoint is the server's, reached through a <see cref="MiniRespTunnel"/>.
    /// Pass them to <see cref="ConnectionMultiplexer.ConnectAsync(ConfigurationOptions, TextWriter?)"/>;
    /// other settings can be changed before connecting.
    /// </summary>
    public static ConfigurationOptions CreateInMemoryConfiguration(this MiniRespServer server)
    {
        ArgumentNullException.ThrowIfNull(server);
        var configuration = new ConfigurationOptions { Tunnel = new MiniRespTunnel(server) };
        configuration.EndPoints.Add(server.EndPoint);
        return configuration;
    }
}
