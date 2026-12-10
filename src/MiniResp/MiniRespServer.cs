using System.Collections.Concurrent;
using System.IO.Pipelines;
using System.Net;
using MiniResp.Execution;
using MiniResp.Transport;

namespace MiniResp;

/// <summary>
/// A server that speaks the Redis serialization protocol (RESP2) inside the test process.
/// Start one per test; servers in the same process share nothing.
/// </summary>
public sealed partial class MiniRespServer : IAsyncDisposable
{
    private readonly Engine _engine;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly ConcurrentDictionary<Task, byte> _connectionTasks = new();
    private readonly TcpAcceptor _acceptor;
    private readonly StateAccessor _state;
    private readonly Lock _lifetime = new();
    private bool _disposed;

    private MiniRespServer(MiniRespOptions options)
    {
        ArgumentNullException.ThrowIfNull(options.TimeProvider, "options.TimeProvider");
        _engine = new Engine(options);
        _state = new StateAccessor(_engine);
        _acceptor = TcpAcceptor.Start(Serve);
    }

    /// <summary>The loopback address and the port the operating system chose for this server.</summary>
    public IPEndPoint EndPoint => _acceptor.EndPoint;

    /// <summary>
    /// The commands received that MiniResp does not implement, in the order received, with the name as sent;
    /// an unsupported subcommand appears as its container and its name, such as <c>CLIENT LIST</c>.
    /// </summary>
    public IReadOnlyList<string> UnknownCommands => _engine.UnknownCommands;

    /// <summary>
    /// Every command received since the start or the last <see cref="ClearCommandLog"/>, oldest first, when
    /// <see cref="MiniRespOptions.RecordCommands"/> is on; otherwise empty. Returns a snapshot.
    /// </summary>
    public IReadOnlyList<CommandLogEntry> CommandLog => _engine.CommandLog;

    /// <summary>Empties <see cref="CommandLog"/>.</summary>
    public void ClearCommandLog() => _engine.ClearCommandLog();

    /// <summary>Starts a server listening on <c>127.0.0.1</c> on a port chosen by the operating system.</summary>
    public static Task<MiniRespServer> StartAsync(MiniRespOptions? options = null) =>
        Task.FromResult(new MiniRespServer(options ?? new MiniRespOptions()));

    /// <summary>
    /// Opens a connection that lives in memory, with no socket: a duplex stream on which the client writes
    /// requests and reads replies. Disposing the stream closes the connection.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The server was disposed.</exception>
    public Stream ConnectInMemory()
    {
        lock (_lifetime)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var (serverEnd, clientEnd) = InMemoryDuplexStream.CreatePair();
            Serve(serverEnd);

            return clientEnd;
        }
    }

    /// <summary>
    /// Stops listening, closes every connection and waits for them to finish. A connection that failed with an
    /// unexpected exception rethrows it here, so a server fault fails the test instead of passing unnoticed.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        lock (_lifetime)
        {
            if (_disposed)
                return;

            _disposed = true;
        }

        try
        {
            await _shutdown.CancelAsync().ConfigureAwait(false);
            await _acceptor.DisposeAsync().ConfigureAwait(false);
            await Task.WhenAll(_connectionTasks.Keys).ConfigureAwait(false);
        }
        finally
        {
            _shutdown.Dispose();
        }
    }

    private void Serve(IDuplexPipe transport)
    {
        var handler = new ConnectionHandler(_engine, transport);
        var shutdown = _shutdown.Token;
        TrackUntilCompleted(Task.Run(() => handler.RunAsync(shutdown)));
    }

    private void TrackUntilCompleted(Task connection)
    {
        _connectionTasks.TryAdd(connection, 0);

        connection.ContinueWith(
            completed => _connectionTasks.TryRemove(completed, out _),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously | TaskContinuationOptions.OnlyOnRanToCompletion,
            TaskScheduler.Default);
    }
}
