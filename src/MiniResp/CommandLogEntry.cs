namespace MiniResp;

/// <summary>One command received by the server, recorded when <see cref="MiniRespOptions.RecordCommands"/> is on.</summary>
/// <param name="ConnectionId">The id of the connection that sent it, as returned by <c>CLIENT ID</c>.</param>
/// <param name="Database">The database the connection had selected when the command arrived.</param>
/// <param name="Name">The command name in upper case, such as <c>SET</c>.</param>
/// <param name="Arguments">The arguments after the name, as the exact bytes received.</param>
/// <param name="ReceivedAt">When the command arrived, according to <see cref="MiniRespOptions.TimeProvider"/>.</param>
public sealed record CommandLogEntry(
    long ConnectionId,
    int Database,
    string Name,
    IReadOnlyList<byte[]> Arguments,
    DateTimeOffset ReceivedAt);
