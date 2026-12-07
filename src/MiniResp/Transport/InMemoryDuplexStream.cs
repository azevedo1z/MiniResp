using System.IO.Pipelines;

namespace MiniResp.Transport;

internal sealed class InMemoryDuplexStream : Stream
{
    private readonly Stream _fromServer;
    private readonly Stream _toServer;

    private InMemoryDuplexStream(PipeReader fromServer, PipeWriter toServer)
    {
        _fromServer = fromServer.AsStream();
        _toServer = toServer.AsStream();
    }

    public override bool CanRead => true;

    public override bool CanWrite => true;

    public override bool CanSeek => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public static (IDuplexPipe ServerEnd, Stream ClientEnd) CreatePair()
    {
        var toServer = new Pipe(new PipeOptions(useSynchronizationContext: false));
        var toClient = new Pipe(new PipeOptions(useSynchronizationContext: false));
        
        return (new ServerEnd(toServer.Reader, new EndOfStreamOnFailureWriter(toClient.Writer)), new InMemoryDuplexStream(toClient.Reader, toServer.Writer));
    }

    public override int Read(byte[] buffer, int offset, int count) => _fromServer.Read(buffer, offset, count);

    public override int Read(Span<byte> buffer) => _fromServer.Read(buffer);

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        _fromServer.ReadAsync(buffer, offset, count, cancellationToken);

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        _fromServer.ReadAsync(buffer, cancellationToken);

    public override void Write(byte[] buffer, int offset, int count) => _toServer.Write(buffer, offset, count);

    public override void Write(ReadOnlySpan<byte> buffer) => _toServer.Write(buffer);

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        _toServer.WriteAsync(buffer, offset, count, cancellationToken);

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
        _toServer.WriteAsync(buffer, cancellationToken);

    public override void Flush() => _toServer.Flush();

    public override Task FlushAsync(CancellationToken cancellationToken) => _toServer.FlushAsync(cancellationToken);

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override async ValueTask DisposeAsync()
    {
        await _toServer.DisposeAsync().ConfigureAwait(false);
        await _fromServer.DisposeAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toServer.Dispose();
            _fromServer.Dispose();
        }

        base.Dispose(disposing);
    }

    private sealed record ServerEnd(PipeReader Input, PipeWriter Output) : IDuplexPipe;
}
