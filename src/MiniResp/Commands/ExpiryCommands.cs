using System.Text;
using MiniResp.Execution;
using MiniResp.Storage;

namespace MiniResp.Commands;

internal static class ExpiryCommands
{
    private const long MissingKeyReply = -2;

    private const long NoExpiryReply = -1;

    public static IEnumerable<CommandDefinition> Definitions =>
    [
        new("expire", -3, Expire),
        new("pexpire", -3, ExpireInMilliseconds),
        new("expireat", -3, ExpireAt),
        new("pexpireat", -3, ExpireAtUnixMilliseconds),
        new("ttl", 2, Ttl),
        new("pttl", 2, TtlInMilliseconds),
        new("expiretime", 2, ExpireTime),
        new("pexpiretime", 2, ExpireTimeInMilliseconds),
        new("persist", 2, Persist),
    ];

    private static void Expire(CommandContext context) => SetExpiry(context, TimeUnit.Seconds, isAbsolute: false);

    private static void ExpireInMilliseconds(CommandContext context) => SetExpiry(context, TimeUnit.Milliseconds, isAbsolute: false);

    private static void ExpireAt(CommandContext context) => SetExpiry(context, TimeUnit.Seconds, isAbsolute: true);

    private static void ExpireAtUnixMilliseconds(CommandContext context) => SetExpiry(context, TimeUnit.Milliseconds, isAbsolute: true);

    private static void Ttl(CommandContext context) =>
        WriteExpiry(context, static (entry, now) => RoundToSeconds(entry.ExpiresAt - now));

    private static void TtlInMilliseconds(CommandContext context) => WriteExpiry(context, static (entry, now) => entry.ExpiresAt - now);

    private static void ExpireTime(CommandContext context) => WriteExpiry(context, static (entry, _) => RoundToSeconds(entry.ExpiresAt));

    private static void ExpireTimeInMilliseconds(CommandContext context) => WriteExpiry(context, static (entry, _) => entry.ExpiresAt);

    private static void Persist(CommandContext context)
    {
        var key = context[1];
        var persisted = context.Database.FindLive(key) is { } entry && context.Database.Persist(key, entry);
        context.Reply.WriteInteger(persisted ? 1 : 0);
    }

    private static long RoundToSeconds(long milliseconds)
        => (milliseconds + (TimeSpan.MillisecondsPerSecond / 2)) / TimeSpan.MillisecondsPerSecond;

    private static void SetExpiry(CommandContext context, TimeUnit unit, bool isAbsolute)
    {
        if (!ExpiryCondition.TryParse(context, firstOptionIndex: 3, out var condition))
            return;

        if (!ExpiryTime.TryResolve(context, new ExpiryOption(unit, isAbsolute, ArgumentIndex: 2), out var expiresAt))
            return;

        var key = context[1];
        var entry = context.Database.FindLive(key);
        if (entry is null || !condition.Allows(entry, expiresAt))
        {
            context.Reply.WriteInteger(0);
            return;
        }

        context.Database.SetExpiry(key, entry, expiresAt);
        context.Reply.WriteInteger(1);
    }

    private static void WriteExpiry(CommandContext context, Func<Entry, long, long> read)
    {
        context.Reply.WriteInteger(context.Database.FindLive(context[1]) switch
        {
            null => MissingKeyReply,
            { HasExpiry: false } => NoExpiryReply,
            var entry => read(entry, context.Now),
        });
    }

    private readonly record struct ExpiryCondition(bool IfNoExpiry, bool IfHasExpiry, bool IfGreater, bool IfLess)
    {
        public static bool TryParse(CommandContext context, int firstOptionIndex, out ExpiryCondition condition)
        {
            condition = default;
            for (var index = firstOptionIndex; index < context.ArgumentCount; index++)
            {
                var option = context[index];
                ExpiryCondition? updated = option switch
                {
                    _ when Ascii.EqualsIgnoreCase(option, "NX"u8) => condition with { IfNoExpiry = true },
                    _ when Ascii.EqualsIgnoreCase(option, "XX"u8) => condition with { IfHasExpiry = true },
                    _ when Ascii.EqualsIgnoreCase(option, "GT"u8) => condition with { IfGreater = true },
                    _ when Ascii.EqualsIgnoreCase(option, "LT"u8) => condition with { IfLess = true },
                    _ => null,
                };
                if (updated is not { } accepted)
                {
                    context.Reply.WriteError("ERR Unsupported option "u8, option, ReadOnlySpan<byte>.Empty);
                    return false;
                }

                condition = accepted;
            }

            return condition.IsCompatible(context);
        }

        private bool IsCompatible(CommandContext context)
        {
            if (IfNoExpiry && (IfHasExpiry || IfGreater || IfLess))
            {
                context.Reply.WriteError("ERR NX and XX, GT or LT options at the same time are not compatible"u8);
                return false;
            }

            if (IfGreater && IfLess)
            {
                context.Reply.WriteError("ERR GT and LT options at the same time are not compatible"u8);
                return false;
            }

            return true;
        }

        public bool Allows(Entry entry, long newExpiresAt) =>
            !(IfNoExpiry && entry.HasExpiry)
            && !(IfHasExpiry && !entry.HasExpiry)
            && !(IfGreater && (!entry.HasExpiry || newExpiresAt <= entry.ExpiresAt))
            && !(IfLess && entry.HasExpiry && newExpiresAt >= entry.ExpiresAt);
    }
}
