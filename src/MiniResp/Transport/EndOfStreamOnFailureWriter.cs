using System.IO.Pipelines;

namespace MiniResp.Transport;

internal sealed class EndOfStreamOnFailureWriter(PipeWriter inner) : PipeWriter
{
    public override void Advance(int bytes) => inner.Advance(bytes);

    public override Memory<byte> GetMemory(int sizeHint = 0) => inner.GetMemory(sizeHint);

    public override Span<byte> GetSpan(int sizeHint = 0) => inner.GetSpan(sizeHint);

    public override void CancelPendingFlush() => inner.CancelPendingFlush();

    public override ValueTask<FlushResult> FlushAsync(CancellationToken cancellationToken = default) =>
        inner.FlushAsync(cancellationToken);

    public override void Complete(Exception? exception = null) => inner.Complete();

    public override ValueTask CompleteAsync(Exception? exception = null) => inner.CompleteAsync();
}
