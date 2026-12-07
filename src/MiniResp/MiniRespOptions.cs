namespace MiniResp;

/// <summary>Settings for one <see cref="MiniRespServer"/>, read once when it starts.</summary>
public sealed class MiniRespOptions
{
    /// <summary>
    /// The clock behind expirations, absolute expiry times and server time. Pass a fake clock, such as
    /// <c>FakeTimeProvider</c>, to control expiry from a test. Defaults to <see cref="TimeProvider.System"/>.
    /// </summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// When <c>true</c>, every command received is added to <see cref="MiniRespServer.CommandLog"/>.
    /// Off by default; when off, recording costs nothing.
    /// </summary>
    public bool RecordCommands { get; init; }

    /// <summary>
    /// Seeds the server's random choices, such as <c>RANDOMKEY</c>, so a run can be repeated. When <c>null</c>,
    /// the default, choices use <see cref="Random.Shared"/>.
    /// </summary>
    public int? RandomSeed { get; init; }
}
