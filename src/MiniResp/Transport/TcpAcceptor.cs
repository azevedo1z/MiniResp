using System.IO.Pipelines;
using System.Net;
using System.Net.Sockets;

namespace MiniResp.Transport;

internal sealed class TcpAcceptor : IAsyncDisposable
{
    private readonly Socket _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _acceptLoop;

    private TcpAcceptor(Socket listener, IPEndPoint endPoint, Action<IDuplexPipe> onConnection)
    {
        _listener = listener;
        EndPoint = endPoint;
        _acceptLoop = AcceptLoopAsync(onConnection);
    }

    public IPEndPoint EndPoint { get; }

    public static TcpAcceptor Start(Action<IDuplexPipe> onConnection)
    {
        var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            listener.Listen();

            var endPoint = listener.LocalEndPoint as IPEndPoint
                ?? throw new InvalidOperationException("The listener has no local endpoint after binding.");

            return new TcpAcceptor(listener, endPoint, onConnection);
        }
        catch
        {
            listener.Dispose();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _stop.CancelAsync().ConfigureAwait(false);
            _listener.Dispose();

            await _acceptLoop.ConfigureAwait(false);
        }
        finally
        {
            _stop.Dispose();
        }
    }

    private async Task AcceptLoopAsync(Action<IDuplexPipe> onConnection)
    {
        while (true)
        {
            Socket socket;
            try
            {
                socket = await _listener.AcceptAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is OperationCanceledException
                                                or ObjectDisposedException
                                                or SocketException
                                                && _stop.IsCancellationRequested)
            {
                return;
            }
            catch (SocketException exception) when (exception.SocketErrorCode is SocketError.ConnectionReset
                                                    or SocketError.ConnectionAborted)
            {
                continue;
            }

            if (TryOpenStream(socket) is { } stream)
                onConnection(new StreamPipe(PipeReader.Create(stream), PipeWriter.Create(stream)));
        }
    }

    private static NetworkStream? TryOpenStream(Socket socket)
    {
        try
        {
            socket.NoDelay = true;
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch (Exception exception) when (exception is SocketException or IOException)
        {
            socket.Dispose();
            return null;
        }
    }

    private sealed record StreamPipe(PipeReader Input, PipeWriter Output) : IDuplexPipe;
}
