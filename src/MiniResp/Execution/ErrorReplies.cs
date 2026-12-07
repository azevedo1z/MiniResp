namespace MiniResp.Execution;

internal static class ErrorReplies
{
    public static ReadOnlySpan<byte> NotAnInteger => "ERR value is not an integer or out of range"u8;

    public static ReadOnlySpan<byte> Syntax => "ERR syntax error"u8;

    public static ReadOnlySpan<byte> DatabaseIndexOutOfRange => "ERR DB index is out of range"u8;

    public static ReadOnlySpan<byte> WrongType => "WRONGTYPE Operation against a key holding the wrong kind of value"u8;

    public static void WriteInvalidExpireTime(CommandContext context, ReadOnlySpan<byte> commandName) =>
        context.Reply.WriteError("ERR invalid expire time in '"u8, commandName, "' command"u8);
}
