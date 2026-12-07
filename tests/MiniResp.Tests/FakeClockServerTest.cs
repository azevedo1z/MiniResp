using Microsoft.Extensions.Time.Testing;

namespace MiniResp.Tests;

public abstract class FakeClockServerTest : ServerTest
{
    protected const long FakeClockStartUnixMilliseconds = 1_767_225_600_000;

    protected FakeTimeProvider Clock { get; } = new(DateTimeOffset.FromUnixTimeMilliseconds(FakeClockStartUnixMilliseconds));

    protected override MiniRespOptions CreateOptions() => new() { TimeProvider = Clock };
}
