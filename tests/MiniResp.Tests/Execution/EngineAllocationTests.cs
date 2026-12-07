using System.Buffers;
using System.Text;
using MiniResp.Execution;
using MiniResp.Protocol;

namespace MiniResp.Tests.Execution;

public sealed class EngineAllocationTests
{
    [Theory]
    [InlineData("PING")]
    [InlineData("GET k")]
    [InlineData("GET missing")]
    [InlineData("TTL k")]
    [InlineData("EXPIRE k 100")]
    public void Command_on_the_hot_path_allocates_nothing(string command)
    {
        var harness = new EngineHarness();
        harness.Execute("SET k value");

        var allocated = harness.MeasureAllocatedBytes(command);

        Assert.Equal(0, allocated);
    }

    private sealed class EngineHarness
    {
        private readonly Engine _engine = new(new MiniRespOptions());
        private readonly ArrayBufferWriter<byte> _output = new(4096);
        private readonly CommandContext _context;

        public EngineHarness() =>
            _context = new CommandContext(_engine, _engine.OpenConnection(), new CommandArguments(), new ReplyWriter(_output));

        public void Execute(string command)
        {
            var request = new ReadOnlySequence<byte>(Encoding.ASCII.GetBytes(command + "\r\n"));
            RequestParser.ParseNext(ref request, _context.Arguments, out _);
            _output.ResetWrittenCount();
            _engine.Execute(_context);
        }

        public long MeasureAllocatedBytes(string command)
        {
            var request = new ReadOnlySequence<byte>(Encoding.ASCII.GetBytes(command + "\r\n"));
            RequestParser.ParseNext(ref request, _context.Arguments, out _);
            for (var warmUp = 0; warmUp < 10; warmUp++)
            {
                _output.ResetWrittenCount();
                _engine.Execute(_context);
            }

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var iteration = 0; iteration < 100; iteration++)
            {
                _output.ResetWrittenCount();
                _engine.Execute(_context);
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }
}
