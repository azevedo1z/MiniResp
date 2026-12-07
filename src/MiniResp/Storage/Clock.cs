namespace MiniResp.Storage;

internal sealed class Clock(TimeProvider timeProvider)
{
    public long Now { get; private set; } = timeProvider.GetUtcNow().ToUnixTimeMilliseconds();

    public TimeProvider TimeProvider { get; } = timeProvider;

    public void Refresh() => Now = TimeProvider.GetUtcNow().ToUnixTimeMilliseconds();
}
