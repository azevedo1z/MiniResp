using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using MiniResp.Execution;
using MiniResp.Text;

namespace MiniResp.Commands;

internal static class ServerCommands
{
    private static readonly ImmutableArray<ConfigParameter> ConfigParameters =
    [
        new("databases", Engine.DatabaseCount.ToString(CultureInfo.InvariantCulture)),
        new("replica-read-only", "yes", Alias: "slave-read-only"),
    ];

    public static IEnumerable<CommandDefinition> Definitions =>
    [
        new("info", -1, Info),
        new("time", 1, Time),
        new("sentinel", -1, RejectAsUnknown, CommandFlags.AllowedWhileSubscribed | CommandFlags.BypassesTransactionQueue),
    ];

    public static IEnumerable<CommandGroup> Groups =>
    [
        new("config", new CommandDefinition("config|get", -3, ConfigGet)),
        new(
            "cluster",
            new("cluster|info", 2, ClusterDisabled),
            new("cluster|myid", 2, ClusterDisabled),
            new("cluster|nodes", 2, ClusterDisabled),
            new("cluster|shards", 2, ClusterDisabled),
            new("cluster|slots", 2, ClusterDisabled)),
    ];

    private static void RejectAsUnknown(CommandContext context)
    {
        context.Connection.MarkTransactionRejected();
        UnknownCommandReply.WriteUnknownCommand(context);
    }

    private static void Info(CommandContext context)
    {
        var report = BuildReport(context.Engine, ParseSections(context));
        context.Reply.WriteBulkString(Encoding.ASCII.GetBytes(report));
    }

    private static InfoSections ParseSections(CommandContext context)
    {
        if (context.ArgumentCount == 1)
            return InfoSections.All;

        var sections = InfoSections.None;
        for (var index = 1; index < context.ArgumentCount; index++)
            sections |= ParseSection(context[index]);

        return sections;
    }

    private static string BuildReport(Engine engine, InfoSections sections)
    {
        var text = new StringBuilder();
        if (sections.HasFlag(InfoSections.Server))
            AppendServerSection(engine, text);

        if (sections.HasFlag(InfoSections.Replication))
        {
            if (text.Length > 0)
                text.Append("\r\n");

            text.Append("# Replication\r\nrole:master\r\nconnected_slaves:0\r\n");
        }

        return text.ToString();
    }

    private static InfoSections ParseSection(ReadOnlySpan<byte> name)
    {
        if (Ascii.EqualsIgnoreCase(name, "server"u8))
            return InfoSections.Server;

        if (Ascii.EqualsIgnoreCase(name, "replication"u8))
            return InfoSections.Replication;

        return Ascii.EqualsIgnoreCase(name, "default"u8) || Ascii.EqualsIgnoreCase(name, "all"u8) || Ascii.EqualsIgnoreCase(name, "everything"u8)
            ? InfoSections.All
            : InfoSections.None;
    }

    private static void AppendServerSection(Engine engine, StringBuilder text)
    {
        var uptime = engine.TimeProvider.GetUtcNow() - engine.StartedAt;
        text.Append("# Server\r\n")
            .Append("redis_version:").Append(Encoding.ASCII.GetString(ServerIdentity.Version)).Append("\r\n")
            .Append("redis_mode:standalone\r\n")
            .Append(CultureInfo.InvariantCulture, $"arch_bits:{IntPtr.Size * 8}\r\n")
            .Append(CultureInfo.InvariantCulture, $"uptime_in_seconds:{(long)uptime.TotalSeconds}\r\n")
            .Append(CultureInfo.InvariantCulture, $"uptime_in_days:{(long)uptime.TotalDays}\r\n");
    }

    private static void ConfigGet(CommandContext context)
    {
        var matches = FindRequestedParameters(context);
        context.Reply.WriteArrayHeader(matches.Count * 2);
        
        foreach (var (name, parameter) in matches)
        {
            context.Reply.WriteBulkString(name);
            context.Reply.WriteBulkString(Encoding.ASCII.GetBytes(parameter.Value));
        }
    }

    private static List<(byte[] Name, ConfigParameter Parameter)> FindRequestedParameters(CommandContext context)
    {
        var matches = new List<(byte[] Name, ConfigParameter Parameter)>();
        var listed = new HashSet<ConfigParameter>();
        for (var index = 2; index < context.ArgumentCount; index++)
        {
            var requested = context[index];
            if (IsPattern(requested))
            {
                foreach (var parameter in ConfigParameters)
                {
                    var name = Encoding.ASCII.GetBytes(parameter.Name);
                    if (GlobPattern.IsMatch(requested, name, ignoreCase: true) && listed.Add(parameter))
                        matches.Add((name, parameter));
                }
            }
            else if (FindByName(requested) is { } parameter && listed.Add(parameter))
                matches.Add((requested.ToArray(), parameter));
        }

        return matches;
    }

    private static bool IsPattern(ReadOnlySpan<byte> name) => name.IndexOfAny("*?["u8) >= 0;

    private static ConfigParameter? FindByName(ReadOnlySpan<byte> requested)
    {
        foreach (var parameter in ConfigParameters)
            if (parameter.IsNamed(requested))
                return parameter;

        return null;
    }

    private static void Time(CommandContext context)
    {
        var microseconds = (context.Engine.TimeProvider.GetUtcNow() - DateTimeOffset.UnixEpoch).Ticks / TimeSpan.TicksPerMicrosecond;
        context.Reply.WriteArrayHeader(2);
        context.Reply.WriteBulkString(microseconds / TimeSpan.MicrosecondsPerSecond);
        context.Reply.WriteBulkString(microseconds % TimeSpan.MicrosecondsPerSecond);
    }

    private static void ClusterDisabled(CommandContext context) =>
        context.Reply.WriteError("ERR This instance has cluster support disabled"u8);

    [Flags]
    private enum InfoSections
    {
        None = 0,
        Server = 1,
        Replication = 2,
        All = Server | Replication,
    }

    private sealed record ConfigParameter(string Name, string Value, string? Alias = null)
    {
        public bool IsNamed(ReadOnlySpan<byte> requested) =>
            Ascii.EqualsIgnoreCase(requested, Name) || (Alias is not null && Ascii.EqualsIgnoreCase(requested, Alias));
    }
}
