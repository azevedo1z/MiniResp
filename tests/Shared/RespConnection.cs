using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MiniResp.Testing;

internal sealed class RespConnection(Stream stream) : IAsyncDisposable
{
    private readonly Stream _stream = stream;
    private readonly byte[] _buffer = new byte[64 * 1024];
    private readonly MemoryStream _currentReply = new();
    private int _bufferStart;
    private int _bufferEnd;

    public static async Task<RespConnection> ConnectAsync(EndPoint endPoint)
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        await socket.ConnectAsync(endPoint);
        return new RespConnection(new NetworkStream(socket, ownsSocket: true));
    }

    public async Task<string> SendAsync(params string[] arguments)
    {
        await WriteAsync(EncodeCommand([.. arguments.Select(Encoding.Latin1.GetBytes)]));
        return await ReadReplyAsync();
    }

    public async Task<string> SendAsync(params byte[][] arguments)
    {
        await WriteAsync(EncodeCommand(arguments));
        return await ReadReplyAsync();
    }

    public async Task WriteAsync(byte[] bytes)
    {
        await _stream.WriteAsync(bytes);
        await _stream.FlushAsync();
    }

    public Task WriteAsync(string text) => WriteAsync(Encoding.Latin1.GetBytes(text));

    public async Task<string> ReadReplyAsync()
    {
        _currentReply.SetLength(0);
        await ReadValueAsync();
        return Encoding.Latin1.GetString(_currentReply.GetBuffer(), 0, (int)_currentReply.Length);
    }

    public async Task<bool> IsClosedByServerAsync()
    {
        if (_bufferStart < _bufferEnd)
            return false;

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        return await FillAsync(timeout.Token) == 0;
    }

    public ValueTask DisposeAsync() => _stream.DisposeAsync();

    public static byte[] EncodeCommand(IReadOnlyList<byte[]> arguments)
    {
        var output = new MemoryStream();
        output.Write(Encoding.ASCII.GetBytes($"*{arguments.Count}\r\n"));
        foreach (var argument in arguments)
        {
            output.Write(Encoding.ASCII.GetBytes($"${argument.Length}\r\n"));
            output.Write(argument);
            output.Write("\r\n"u8);
        }

        return output.ToArray();
    }

    private async Task ReadValueAsync()
    {
        var line = await ReadLineAsync();
        switch (line[0])
        {
            case '$' when long.Parse(line.AsSpan(1)) is var length and >= 0:
                await ReadExactAsync(length + 2);
                break;
            case '*':
                var count = long.Parse(line.AsSpan(1));
                for (var index = 0; index < count; index++)
                    await ReadValueAsync();

                break;
        }
    }

    private async Task<string> ReadLineAsync()
    {
        var line = new StringBuilder();
        while (true)
        {
            var value = await ReadByteAsync();
            line.Append((char)value);
            if (value == '\n' && line.Length >= 2 && line[^2] == '\r')
                return line.ToString(0, line.Length - 2);
        }
    }

    private async Task ReadExactAsync(long count)
    {
        for (long read = 0; read < count; read++)
            await ReadByteAsync();
    }

    private async ValueTask<byte> ReadByteAsync()
    {
        if (_bufferStart == _bufferEnd)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            if (await FillAsync(timeout.Token) == 0)
            {
                throw new EndOfStreamException("The server closed the connection before the reply was complete.");
            }
        }

        var value = _buffer[_bufferStart++];
        _currentReply.WriteByte(value);
        return value;
    }

    private async Task<int> FillAsync(CancellationToken cancellationToken)
    {
        _bufferStart = 0;
        _bufferEnd = await _stream.ReadAsync(_buffer, cancellationToken);
        return _bufferEnd;
    }
}
