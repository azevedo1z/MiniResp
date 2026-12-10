using System.Text;
using MiniResp.Execution;
using MiniResp.Protocol;
using MiniResp.Storage;

namespace MiniResp.Commands;

internal static class StringCommands
{
    public static IEnumerable<CommandDefinition> Definitions =>
    [
        new("get", 2, Get),
        new("set", -3, Set),
        new("setex", 4, SetWithSeconds),
        new("psetex", 4, SetWithMilliseconds),
        new("setnx", 3, SetIfMissing),
        new("getset", 3, GetAndSet),
        new("getdel", 2, GetAndDelete),
        new("getex", -2, GetAndExpire),
        new("mget", -2, MultipleGet),
        new("mset", -3, MultipleSet),
        new("msetnx", -3, MultipleSetIfNoneExist),
    ];

    private static void Get(CommandContext context)
    {
        if (TryFindString(context, context[1], out var value))
            context.Reply.WriteNullableBulkString(value);
    }

    private static void Set(CommandContext context)
    {
        if (!SetOptions.TryParse(context, out var options) || !TryResolveExpiry(context, options, out var expiresAt))
            return;

        var key = context[1];
        var entry = context.Database.FindLive(key);
        if (options.ReturnPrevious && entry is not null && entry.Value is not byte[])
        {
            context.Reply.WriteError(ErrorReplies.WrongType);
            return;
        }

        var previous = entry?.Value as byte[];
        var conditionMet = IsConditionMet(options.Condition, entry);
        if (conditionMet)
            Store(context, entry, options, expiresAt);

        if (options.ReturnPrevious)
            context.Reply.WriteNullableBulkString(previous);

        else if (conditionMet)
            context.Reply.WriteOk();

        else
            context.Reply.WriteNullBulkString();
    }

    private static bool IsConditionMet(SetCondition condition, Entry? entry) => condition switch
    {
        SetCondition.IfMissing => entry is null,
        SetCondition.IfExists => entry is not null,
        _ => true,
    };

    private static void Store(CommandContext context, Entry? entry, SetOptions options, long expiresAt)
    {
        var key = context[1];
        var value = context.Arguments.ToArray(2);

        if (options.KeepTtl && entry is not null)
            context.Database.ReplaceValue(key, entry, value);
        else
            context.Database.Set(key, value, options.Expiry is null ? Entry.NoExpiry : expiresAt);
    }

    private static void SetIfMissing(CommandContext context)
    {
        if (context.Database.FindLive(context[1]) is not null)
        {
            context.Reply.WriteInteger(0);
            return;
        }

        context.Database.Set(context[1], context.Arguments.ToArray(2), Entry.NoExpiry);
        context.Reply.WriteInteger(1);
    }

    private static void GetAndSet(CommandContext context)
    {
        if (TryFindString(context, context[1], out var previous))
        {
            context.Database.Set(context[1], context.Arguments.ToArray(2), Entry.NoExpiry);
            context.Reply.WriteNullableBulkString(previous);
        }
    }

    private static void GetAndDelete(CommandContext context)
    {
        if (TryFindString(context, context[1], out var value))
        {
            context.Database.Remove(context[1]);
            context.Reply.WriteNullableBulkString(value);
        }
    }

    private static void GetAndExpire(CommandContext context)
    {
        if (!GetExOptions.TryParse(context, out var options))
            return;

        var key = context[1];
        var entry = context.Database.FindLive(key);

        if (entry is null)
        {
            context.Reply.WriteNullBulkString();
            return;
        }

        if (entry.Value is not byte[] value)
        {
            context.Reply.WriteError(ErrorReplies.WrongType);
            return;
        }

        if (!TryUpdateExpiry(context, entry, options))
            return;

        context.Reply.WriteBulkString(value);
    }

    private static bool TryUpdateExpiry(CommandContext context, Entry entry, GetExOptions options)
    {
        if (options.Expiry is { } expiry)
        {
            if (!TryParsePositiveExpiry(context, expiry, "getex"u8, out var expiresAt))
                return false;

            context.Database.SetExpiry(context[1], entry, expiresAt);
        }
        else if (options.Persist)
            context.Database.Persist(context[1], entry);

        return true;
    }

    private static void MultipleGet(CommandContext context)
    {
        context.Reply.WriteArrayHeader(context.ArgumentCount - 1);
        for (var index = 1; index < context.ArgumentCount; index++)
            context.Reply.WriteNullableBulkString(context.Database.FindLive(context[index])?.Value as byte[]);
    }

    private static void MultipleSet(CommandContext context)
    {
        if (TryValidateKeyValuePairs(context))
        {
            SetPairs(context);
            context.Reply.WriteOk();
        }
    }

    private static void MultipleSetIfNoneExist(CommandContext context)
    {
        if (!TryValidateKeyValuePairs(context))
            return;

        for (var index = 1; index < context.ArgumentCount; index += 2)
        {
            if (context.Database.FindLive(context[index]) is not null)
            {
                context.Reply.WriteInteger(0);
                return;
            }
        }

        SetPairs(context);
        context.Reply.WriteInteger(1);
    }

    private static bool TryValidateKeyValuePairs(CommandContext context)
    {
        var paired = context.ArgumentCount % 2 == 1;
        if (!paired)
            context.Reply.WriteError(context.Command.ArityError);

        return paired;
    }

    private static void SetPairs(CommandContext context)
    {
        for (var index = 1; index < context.ArgumentCount; index += 2)
        {
            context.Database.Set(context[index], context.Arguments.ToArray(index + 1), Entry.NoExpiry);
        }
    }

    private static bool TryResolveExpiry(CommandContext context, SetOptions options, out long expiresAt)
    {
        expiresAt = Entry.NoExpiry;
        return options.Expiry is not { } expiry
            || TryParsePositiveExpiry(context, expiry, "set"u8, out expiresAt);
    }

    private static void SetWithSeconds(CommandContext context) => SetWithTimeToLive(context, TimeUnit.Seconds, "setex"u8);

    private static void SetWithMilliseconds(CommandContext context) => SetWithTimeToLive(context, TimeUnit.Milliseconds, "psetex"u8);

    private static void SetWithTimeToLive(CommandContext context, TimeUnit unit, ReadOnlySpan<byte> commandName)
    {
        if (TryParsePositiveExpiry(context, new ExpiryOption(unit, IsAbsolute: false, ArgumentIndex: 2), commandName, out var expiresAt))
        {
            context.Database.Set(context[1], context.Arguments.ToArray(3), expiresAt);
            context.Reply.WriteOk();
        }
    }

    private static bool TryParsePositiveExpiry(CommandContext context, ExpiryOption expiry, ReadOnlySpan<byte> commandName, out long expiresAt)
    {
        expiresAt = Entry.NoExpiry;
        if (!CanonicalInteger.TryParse(context[expiry.ArgumentIndex], out var amount))
        {
            context.Reply.WriteError(ErrorReplies.NotAnInteger);
            return false;
        }

        var valid = amount > 0 && (expiry.IsAbsolute
            ? ExpiryTime.TryFromAbsolute(amount, expiry.Unit, out expiresAt)
            : ExpiryTime.TryFromRelative(amount, expiry.Unit, context.Now, out expiresAt));
            
        if (!valid)
            ErrorReplies.WriteInvalidExpireTime(context, commandName);

        return valid;
    }

    internal static void StoreKeepingExpiry(CommandContext context, byte[] value)
    {
        if (context.Database.FindLive(context[1]) is { } entry)
            context.Database.ReplaceValue(context[1], entry, value);
        else
            context.Database.Set(context[1], value, Entry.NoExpiry);
    }

    internal static bool TryFindString(CommandContext context, ReadOnlySpan<byte> key, out byte[]? value)
    {
        var entry = context.Database.FindLive(key);
        value = entry?.Value as byte[];
        if (entry is not null && value is null)
        {
            context.Reply.WriteError(ErrorReplies.WrongType);
            return false;
        }

        return true;
    }

    private struct GetExOptions
    {
        public ExpiryOption? Expiry { get; private set; }

        public bool Persist { get; private set; }

        public static bool TryParse(CommandContext context, out GetExOptions options)
        {
            options = new GetExOptions();
            for (var index = 2; index < context.ArgumentCount; index++)
            {
                var option = context[index];
                var hasArgument = index + 1 < context.ArgumentCount;
                var accepted = option switch
                {
                    _ when Ascii.EqualsIgnoreCase(option, "EX"u8) => hasArgument && options.TrySetExpiry(new(TimeUnit.Seconds, IsAbsolute: false, ++index)),
                    _ when Ascii.EqualsIgnoreCase(option, "PX"u8) => hasArgument && options.TrySetExpiry(new(TimeUnit.Milliseconds, IsAbsolute: false, ++index)),
                    _ when Ascii.EqualsIgnoreCase(option, "EXAT"u8) => hasArgument && options.TrySetExpiry(new(TimeUnit.Seconds, IsAbsolute: true, ++index)),
                    _ when Ascii.EqualsIgnoreCase(option, "PXAT"u8) => hasArgument && options.TrySetExpiry(new(TimeUnit.Milliseconds, IsAbsolute: true, ++index)),
                    _ when Ascii.EqualsIgnoreCase(option, "PERSIST"u8) => options.TrySetPersist(),
                    _ => false,
                };
                if (!accepted)
                {
                    context.Reply.WriteError(ErrorReplies.Syntax);
                    return false;
                }
            }

            return true;
        }

        private bool TrySetExpiry(ExpiryOption expiry)
        {
            if (Persist || (Expiry is { } current && !current.IsSameKind(expiry)))
                return false;

            Expiry = expiry;
            return true;
        }

        private bool TrySetPersist()
        {
            if (Expiry is not null)
                return false;

            Persist = true;
            return true;
        }
    }

    private enum SetCondition
    {
        Always,
        IfMissing,
        IfExists,
    }

    private readonly record struct ExpiryOption(TimeUnit Unit, bool IsAbsolute, int ArgumentIndex)
    {
        public bool IsSameKind(ExpiryOption other) => Unit == other.Unit && IsAbsolute == other.IsAbsolute;
    }

    private struct SetOptions
    {
        public SetCondition Condition { get; private set; }

        public bool ReturnPrevious { get; private set; }

        public bool KeepTtl { get; private set; }

        public ExpiryOption? Expiry { get; private set; }

        public static bool TryParse(CommandContext context, out SetOptions options)
        {
            options = new SetOptions();
            for (var index = 3; index < context.ArgumentCount; index++)
            {
                var option = context[index];
                var hasArgument = index + 1 < context.ArgumentCount;
                var accepted = option switch
                {
                    _ when Ascii.EqualsIgnoreCase(option, "NX"u8) => options.TrySetCondition(SetCondition.IfMissing),
                    _ when Ascii.EqualsIgnoreCase(option, "XX"u8) => options.TrySetCondition(SetCondition.IfExists),
                    _ when Ascii.EqualsIgnoreCase(option, "GET"u8) => options.SetReturnPrevious(),
                    _ when Ascii.EqualsIgnoreCase(option, "KEEPTTL"u8) => options.TrySetKeepTtl(),
                    _ when Ascii.EqualsIgnoreCase(option, "EX"u8) => hasArgument && options.TrySetExpiry(new(TimeUnit.Seconds, false, ++index)),
                    _ when Ascii.EqualsIgnoreCase(option, "PX"u8) => hasArgument && options.TrySetExpiry(new(TimeUnit.Milliseconds, false, ++index)),
                    _ when Ascii.EqualsIgnoreCase(option, "EXAT"u8) => hasArgument && options.TrySetExpiry(new(TimeUnit.Seconds, true, ++index)),
                    _ when Ascii.EqualsIgnoreCase(option, "PXAT"u8) => hasArgument && options.TrySetExpiry(new(TimeUnit.Milliseconds, true, ++index)),
                    _ => false,
                };
                if (!accepted)
                {
                    context.Reply.WriteError(ErrorReplies.Syntax);
                    return false;
                }
            }

            return true;
        }

        private bool TrySetCondition(SetCondition condition)
        {
            if (Condition != SetCondition.Always && Condition != condition)
                return false;

            Condition = condition;
            return true;
        }

        private bool SetReturnPrevious()
        {
            ReturnPrevious = true;
            return true;
        }

        private bool TrySetKeepTtl()
        {
            KeepTtl = true;
            return Expiry is null;
        }

        private bool TrySetExpiry(ExpiryOption expiry)
        {
            if (KeepTtl || (Expiry is { } current && !current.IsSameKind(expiry)))
                return false;

            Expiry = expiry;
            return true;
        }
    }
}
