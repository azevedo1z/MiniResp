using System.Buffers;
using System.Text;

namespace MiniResp.Execution;

internal static class UnknownCommandReply
{
    /// <summary>
    /// Most bytes of the client's input echoed in an unknown command error: the name is cut to this length, and the
    /// argument list stops once it is reached, each argument counting with its two quotes and trailing space.
    /// The reference server truncates the same way.
    /// </summary>
    private const int MaxQuotedLength = 128;

    public static void WriteUnknownCommand(CommandContext context)
    {
        var message = new ArrayBufferWriter<byte>();
        message.Write("ERR unknown command '"u8);
        message.Write(TruncateAsCString(context[0], MaxQuotedLength));
        message.Write("'"u8);
        if (context.ArgumentCount > 1)
        {
            message.Write(", with args beginning with: "u8);
            WriteArgumentList(context, message);
        }

        context.Reply.WriteError(message.WrittenSpan);
    }

    public static void WriteUnknownSubcommand(CommandContext context, CommandGroup group)
    {
        var message = new ArrayBufferWriter<byte>();
        message.Write("ERR unknown subcommand '"u8);
        message.Write(TruncateAsCString(context[1], MaxQuotedLength));
        message.Write("'. Try "u8);
        message.Write(Encoding.ASCII.GetBytes(group.Name.ToUpperInvariant()));
        message.Write(" HELP."u8);
        context.Reply.WriteError(message.WrittenSpan);
    }

    private static void WriteArgumentList(CommandContext context, ArrayBufferWriter<byte> message)
    {
        var listedLength = 0;
        for (var index = 1; index < context.ArgumentCount && listedLength < MaxQuotedLength; index++)
        {
            var argument = TruncateAsCString(context[index], MaxQuotedLength - listedLength);
            message.Write("'"u8);
            message.Write(argument);
            message.Write("' "u8);
            listedLength += argument.Length + 3;
        }
    }

    private static ReadOnlySpan<byte> TruncateAsCString(ReadOnlySpan<byte> value, int maxLength)
    {
        var terminator = value.IndexOf((byte)0);
        if (terminator >= 0)
            value = value[..terminator];

        return value.Length > maxLength ? value[..maxLength] : value;
    }
}
