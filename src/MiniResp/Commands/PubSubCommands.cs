using MiniResp.Execution;

namespace MiniResp.Commands;

internal static class PubSubCommands
{
    public static IEnumerable<CommandDefinition> Definitions =>
    [
        new("subscribe", -2, Subscribe, CommandFlags.AllowedWhileSubscribed),
        new("unsubscribe", -1, Unsubscribe, CommandFlags.AllowedWhileSubscribed),
    ];

    private static void Subscribe(CommandContext context)
    {
        for (var index = 1; index < context.ArgumentCount; index++)
        {
            context.Connection.Subscribe(context[index]);
            WriteAcknowledgement(context, "subscribe"u8, context[index]);
        }
    }

    private static void Unsubscribe(CommandContext context)
    {
        if (context.ArgumentCount > 1)
            UnsubscribeListed(context);
        else
            UnsubscribeAll(context);
    }

    private static void UnsubscribeListed(CommandContext context)
    {
        for (var index = 1; index < context.ArgumentCount; index++)
        {
            context.Connection.Unsubscribe(context[index]);
            WriteAcknowledgement(context, "unsubscribe"u8, context[index]);
        }
    }

    private static void UnsubscribeAll(CommandContext context)
    {
        var channels = context.Connection.UnsubscribeAll();
        if (channels.Length == 0)
        {
            context.Reply.WriteArrayHeader(3);
            context.Reply.WriteBulkString("unsubscribe"u8);
            context.Reply.WriteNullBulkString();
            context.Reply.WriteInteger(0);
            return;
        }

        for (var index = 0; index < channels.Length; index++)
        {
            context.Reply.WriteArrayHeader(3);
            context.Reply.WriteBulkString("unsubscribe"u8);
            context.Reply.WriteBulkString(channels[index]);
            context.Reply.WriteInteger(channels.Length - index - 1);
        }
    }

    private static void WriteAcknowledgement(CommandContext context, ReadOnlySpan<byte> kind, ReadOnlySpan<byte> channel)
    {
        context.Reply.WriteArrayHeader(3);
        context.Reply.WriteBulkString(kind);
        context.Reply.WriteBulkString(channel);
        context.Reply.WriteInteger(context.Connection.SubscriptionCount);
    }
}
