using System.Text;
using MiniResp.Execution;
using MiniResp.Protocol;
using MiniResp.Storage;

namespace MiniResp.Commands;

internal enum TimeUnit
{
    Seconds,
    Milliseconds,
}

/// <summary>
/// An expiry whose amount is the argument at <see cref="ArgumentIndex"/>, in <see cref="Unit"/>, either from now or as a
/// Unix time when <see cref="IsAbsolute"/>.
/// </summary>
internal readonly record struct ExpiryOption(TimeUnit Unit, bool IsAbsolute, int ArgumentIndex)
{
    /// <summary>
    /// Reads an <c>EX</c>, <c>PX</c>, <c>EXAT</c> or <c>PXAT</c> option at <paramref name="index"/> and, when it has an
    /// amount after it, moves <paramref name="index"/> to that amount.
    /// </summary>
    public static bool TryRead(CommandContext context, ref int index, out ExpiryOption expiry)
    {
        expiry = default;
        var option = context[index];
        (TimeUnit Unit, bool IsAbsolute)? kind = option switch
        {
            _ when Ascii.EqualsIgnoreCase(option, "EX"u8) => (TimeUnit.Seconds, IsAbsolute: false),
            _ when Ascii.EqualsIgnoreCase(option, "PX"u8) => (TimeUnit.Milliseconds, IsAbsolute: false),
            _ when Ascii.EqualsIgnoreCase(option, "EXAT"u8) => (TimeUnit.Seconds, IsAbsolute: true),
            _ when Ascii.EqualsIgnoreCase(option, "PXAT"u8) => (TimeUnit.Milliseconds, IsAbsolute: true),
            _ => null,
        };

        if (kind is not { } found || index + 1 >= context.ArgumentCount)
            return false;

        expiry = new ExpiryOption(found.Unit, found.IsAbsolute, ++index);
        return true;
    }

    public bool IsSameKind(ExpiryOption other) => Unit == other.Unit && IsAbsolute == other.IsAbsolute;
}

internal static class ExpiryTime
{
    /// <summary>
    /// Converts the amount of <paramref name="expiry"/> to a Unix time in milliseconds, writing the error reply when the
    /// amount is not an integer or the time overflows.
    /// </summary>
    public static bool TryResolve(CommandContext context, ExpiryOption expiry, out long expiresAt) =>
        TryResolve(context, expiry, long.MinValue, out expiresAt);

    /// <summary>Like <see cref="TryResolve(CommandContext, ExpiryOption, out long)"/>, but also rejects an amount below one.</summary>
    public static bool TryResolvePositive(CommandContext context, ExpiryOption expiry, out long expiresAt) =>
        TryResolve(context, expiry, 1, out expiresAt);

    private static bool TryResolve(CommandContext context, ExpiryOption expiry, long minimumAmount, out long expiresAt)
    {
        expiresAt = Entry.NoExpiry;
        if (!CanonicalInteger.TryParse(context[expiry.ArgumentIndex], out var amount))
        {
            context.Reply.WriteError(ErrorReplies.NotAnInteger);
            return false;
        }

        var valid = amount >= minimumAmount && (expiry.IsAbsolute
            ? TryFromAbsolute(amount, expiry.Unit, out expiresAt)
            : TryFromRelative(amount, expiry.Unit, context.Now, out expiresAt));

        if (!valid)
            ErrorReplies.WriteInvalidExpireTime(context);

        return valid;
    }

    private static bool TryFromRelative(long amount, TimeUnit unit, long now, out long expiresAt)
    {
        expiresAt = 0;
        return TryToMilliseconds(amount, unit, out var milliseconds) && TryAdd(milliseconds, now, out expiresAt);
    }

    private static bool TryFromAbsolute(long amount, TimeUnit unit, out long expiresAt) =>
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
