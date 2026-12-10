using System.Buffers;
using System.Diagnostics;
using System.IO.Pipelines;
using System.Text;
using MiniResp.Protocol;

namespace MiniResp.Execution;

internal sealed class ConnectionHandler(Engine engine, IDuplexPipe transport)
{
    /// <summary>
    /// Most unparsed bytes a connection may hold while a request is incomplete; past it the connection closes, like the
    /// reference server's default <c>client-query-buffer-limit</c>.
    /// </summary>
    internal const long MaxQueryBufferLength = 1024L * 1024 * 1024;

    private static ReadOnlySpan<byte> ProtocolErrorPrefix => "ERR Protocol error: "u8;

    private readonly IDuplexPipe _transport = transport;
    private readonly Engine _engine = engine;
    private readonly CommandContext _context = new(engine, engine.OpenConnection(), new CommandArguments(), new ReplyWriter(transport.Output));

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var input = _transport.Input;
        var output = _transport.Output;
        Exception? failure = null;
        try
        {
            while (true)
            {
                var read = await input.ReadAsync(cancellationToken).ConfigureAwait(false);
                var buffer = read.Buffer;
                var close = ExecuteCompleteRequests(ref buffer);
                input.AdvanceTo(buffer.Start, buffer.End);

                var flush = await output.FlushAsync(cancellationToken).ConfigureAwait(false);
                if (close || read.IsCompleted || flush.IsCompleted)
                    return;
            }
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            failure = exception;
        }
        catch (IOException exception)
        {
            failure = exception;
        }
        catch (Exception exception)
        {
            failure = exception;
            throw;
        }
        finally
        {
            _engine.CloseConnection(_context.Connection);

            await output.CompleteAsync(failure).ConfigureAwait(false);
            await input.CompleteAsync(failure).ConfigureAwait(false);
        }
    }

    private bool ExecuteCompleteRequests(ref ReadOnlySequence<byte> buffer)
    {
        while (true)
        {
            var status = RequestParser.ParseNext(ref buffer, _context.Arguments, out var error);
            switch (status)
            {
                case ParseStatus.Command:
                    _engine.Execute(_context);
                    if (_context.Connection.CloseRequested)
                        return true;
                    break;
                case ParseStatus.ProtocolError:
                    var message = error ?? throw new UnreachableException("A protocol error always carries a message.");
                    _context.Reply.WriteError(ProtocolErrorPrefix, Encoding.Latin1.GetBytes(message), ReadOnlySpan<byte>.Empty);
                    return true;
                case ParseStatus.Incomplete:
                    return buffer.Length > MaxQueryBufferLength;
                default:
                    throw new UnreachableException($"Unhandled parse status {status}.");
            }
        }
    }
}
