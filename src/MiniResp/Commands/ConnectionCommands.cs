using System.Text;
using MiniResp.Execution;
using MiniResp.Protocol;

namespace MiniResp.Commands;

internal static class ConnectionCommands
{
    private const long SupportedProtocol = 2;

    private const long OldestProtocol = 2;

    private const long NewestProtocol = 3;

    private const int HelloFieldCount = 7;

    private static ReadOnlySpan<byte> UnsupportedProtocolError => "NOPROTO unsupported protocol version"u8;

    private static ReadOnlySpan<byte> DefaultUser => "default"u8;

    public static IEnumerable<CommandDefinition> Definitions =>
    [
        new("ping", -1, Ping, CommandFlags.AllowedWhileSubscribed),
        new("echo", 2, Echo),
        new("select", 2, Select),
        new("quit", -1, Quit, CommandFlags.AllowedWhileSubscribed | CommandFlags.BypassesTransactionQueue),
        new("hello", -1, Hello),
    ];

    public static IEnumerable<CommandGroup> Groups =>
    [
        new(
            "client",
            new("client|id", 2, ClientId),
            new("client|getname", 2, ClientGetName),
            new("client|setname", 3, ClientSetName),
            new("client|setinfo", 4, ClientSetInfo)),
    ];

    private static void Ping(CommandContext context)
    {
        if (context.ArgumentCount > 2)
        {
            context.Reply.WriteError(context.Command.ArityError);
            return;
        }

        if (context.Connection.IsSubscribed)
        {
            var message = context.ArgumentCount == 2 ? context[1] : ReadOnlySpan<byte>.Empty;
            context.Reply.WriteArrayHeader(2);
            context.Reply.WriteBulkString("pong"u8);
            context.Reply.WriteBulkString(message);
            return;
        }

        if (context.ArgumentCount == 2)
        {
            context.Reply.WriteBulkString(context[1]);
            return;
        }

        context.Reply.WriteSimpleString("PONG"u8);
    }

    private static void Echo(CommandContext context) => context.Reply.WriteBulkString(context[1]);

    private static void Select(CommandContext context)
    {
        if (!CanonicalInteger.TryParse(context[1], out var index))
        {
            context.Reply.WriteError(ErrorReplies.NotAnInteger);
            return;
        }

        if (index is < 0 or >= Engine.DatabaseCount)
        {
            context.Reply.WriteError(ErrorReplies.DatabaseIndexOutOfRange);
            return;
        }

        context.Connection.DatabaseIndex = (int)index;
        context.Reply.WriteOk();
    }

    private static void Quit(CommandContext context)
    {
        context.Connection.RequestClose();
        context.Reply.WriteOk();
    }

    private static void Hello(CommandContext context)
    {
        if (!TryParseProtocol(context, out var protocol))
            return;

        if (!TryParseHelloOptions(context, out var userIndex, out var nameIndex))
            return;

        if (userIndex >= 0 && !context[userIndex].SequenceEqual(DefaultUser))
        {
            context.Reply.WriteError("WRONGPASS invalid username-password pair or user is disabled."u8);
            return;
        }

        if (protocol != SupportedProtocol)
        {
            context.Reply.WriteError(UnsupportedProtocolError);
            return;
        }

        if (nameIndex >= 0 && !TrySetName(context, context[nameIndex]))
            return;

        WriteHelloReply(context);
    }

    private static bool TryParseProtocol(CommandContext context, out long protocol)
    {
        protocol = SupportedProtocol;
        if (context.ArgumentCount >= 2 && !CanonicalInteger.TryParse(context[1], out protocol))
        {
            context.Reply.WriteError("ERR Protocol version is not an integer or out of range"u8);
            return false;
        }

        if (protocol is < OldestProtocol or > NewestProtocol)
        {
            context.Reply.WriteError(UnsupportedProtocolError);
            return false;
        }

        return true;
    }

    private static bool TryParseHelloOptions(CommandContext context, out int userIndex, out int nameIndex)
    {
        userIndex = -1;
        nameIndex = -1;
        for (var index = 2; index < context.ArgumentCount; index++)
        {
            var option = context[index];
            var remaining = context.ArgumentCount - index - 1;
            var accepted = option switch
            {
                _ when remaining >= 2 && Ascii.EqualsIgnoreCase(option, "AUTH"u8) => SkipValues(ref index, 2, out userIndex),
                _ when remaining >= 1 && Ascii.EqualsIgnoreCase(option, "SETNAME"u8) => SkipValues(ref index, 1, out nameIndex),
                _ => false,
            };
            if (!accepted)
            {
                context.Reply.WriteError("ERR Syntax error in HELLO option '"u8, option, "'"u8);
                return false;
            }
        }

        return true;
    }

    /// <summary>Moves <paramref name="index"/> past an option's values, gives the index of the first one and accepts the option.</summary>
    private static bool SkipValues(ref int index, int valueCount, out int firstValueIndex)
    {
        firstValueIndex = index + 1;
        index += valueCount;
        return true;
    }

    private static void WriteHelloReply(CommandContext context)
    {
        var reply = context.Reply;
        reply.WriteArrayHeader(HelloFieldCount * 2);
        reply.WriteBulkString("server"u8);
        reply.WriteBulkString("redis"u8);
        reply.WriteBulkString("version"u8);
        reply.WriteBulkString(ServerIdentity.Version);
        reply.WriteBulkString("proto"u8);
        reply.WriteInteger(SupportedProtocol);
        reply.WriteBulkString("id"u8);
        reply.WriteInteger(context.Connection.Id);
        reply.WriteBulkString("mode"u8);
        reply.WriteBulkString("standalone"u8);
        reply.WriteBulkString("role"u8);
        reply.WriteBulkString("master"u8);
        reply.WriteBulkString("modules"u8);
        reply.WriteArrayHeader(0);
    }

    private static void ClientId(CommandContext context) => context.Reply.WriteInteger(context.Connection.Id);

    private static void ClientGetName(CommandContext context)
    {
        if (context.Connection.Name is { } name)
            context.Reply.WriteBulkString(name);
        else
            context.Reply.WriteNullBulkString();
    }

    private static void ClientSetName(CommandContext context)
    {
        if (TrySetName(context, context[2]))
            context.Reply.WriteOk();
    }

    private static void ClientSetInfo(CommandContext context)
    {
        var attribute = context[2];
        if (!Ascii.EqualsIgnoreCase(attribute, "lib-name"u8) && !Ascii.EqualsIgnoreCase(attribute, "lib-ver"u8))
        {
            context.Reply.WriteError("ERR Unrecognized option '"u8, attribute, "'"u8);
            return;
        }

        if (!IsValidClientAttribute(context[3]))
        {
            context.Reply.WriteError("ERR "u8, attribute, " cannot contain spaces, newlines or special characters."u8);
            return;
        }

        context.Reply.WriteOk();
    }

    private static bool TrySetName(CommandContext context, ReadOnlySpan<byte> name)
    {
        if (!IsValidClientAttribute(name))
        {
            context.Reply.WriteError("ERR Client names cannot contain spaces, newlines or special characters."u8);
            return false;
        }

        context.Connection.Name = name.IsEmpty ? null : name.ToArray();
        return true;
    }

    private static bool IsValidClientAttribute(ReadOnlySpan<byte> value) => !value.ContainsAnyExceptInRange((byte)'!', (byte)'~');
}
