using System.Net;
using System.Net.Sockets;

namespace MiniResp.Benchmarks;

/// <summary>
/// The cheapest possible client: prebuilt requests and fixed-length replies, so the benchmarks measure the server
/// and transport, not a client library.
/// </summary>
internal sealed class RawRespClient(Stream stream) : IAsyncDisposable
{
    public static readonly byte[] PingRequest = "*1\r\n$4\r\nPING\r\n"u8.ToArray();
    public static readonly byte[] SetRequest = "*3\r\n$3\r\nSET\r\n$3\r\nkey\r\n$5\r\nvalue\r\n"u8.ToArray();
    public static readonly byte[] GetRequest = "*2\r\n$3\r\nGET\r\n$3\r\nkey\r\n"u8.ToArray();

    public const int PongReplyLength = 7;
    public const int OkReplyLength = 5;
    public const int GetReplyLength = 11;

    private readonly byte[] _reply = new byte[64];

    public static async Task<RawRespClient> ConnectAsync(EndPoint endPoint)
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true, LingerState = new LingerOption(true, 0) };
        await socket.ConnectAsync(endPoint);

        return new RawRespClient(new NetworkStream(socket, ownsSocket: true));
    }

    public async ValueTask RoundTripAsync(byte[] request, int replyLength)
    {
        await stream.WriteAsync(request);
        await stream.FlushAsync();
        await stream.ReadExactlyAsync(_reply.AsMemory(0, replyLength));
    }

    public ValueTask DisposeAsync() => stream.DisposeAsync();
}
