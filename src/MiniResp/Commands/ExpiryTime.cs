namespace MiniResp.Commands;

internal enum TimeUnit
{
    Seconds,
    Milliseconds,
}

internal static class ExpiryTime
{
    public static bool TryFromRelative(long amount, TimeUnit unit, long now, out long expiresAt)
    {
        expiresAt = 0;
        return TryToMilliseconds(amount, unit, out var milliseconds) && TryAdd(milliseconds, now, out expiresAt);
    }

    public static bool TryFromAbsolute(long amount, TimeUnit unit, out long expiresAt) =>
        TryToMilliseconds(amount, unit, out expiresAt);

    private static bool TryToMilliseconds(long amount, TimeUnit unit, out long milliseconds)
    {
        milliseconds = amount;
        if (unit == TimeUnit.Milliseconds)
            return true;

        if (amount is > long.MaxValue / TimeSpan.MillisecondsPerSecond or < long.MinValue / TimeSpan.MillisecondsPerSecond)
            return false;

        milliseconds = amount * TimeSpan.MillisecondsPerSecond;
        return true;
    }

    private static bool TryAdd(long milliseconds, long now, out long sum)
    {
        sum = unchecked(milliseconds + now);
        return milliseconds <= 0 || sum >= now;
    }
}
