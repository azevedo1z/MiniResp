using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using MiniResp.Text;

namespace MiniResp.Execution;

/// <summary>A command such as CLIENT that has no handler of its own and runs the subcommand named by its first argument.</summary>
internal sealed class CommandGroup(string name, params CommandDefinition[] subcommands)
{
    private readonly byte[] _arityError = Encoding.ASCII.GetBytes($"ERR wrong number of arguments for '{name}' command");
    private readonly FrozenDictionary<byte[], CommandDefinition>.AlternateLookup<ReadOnlySpan<byte>> _subcommands = subcommands
            .ToFrozenDictionary(command => command.Token, ByteStringComparer.AsciiIgnoreCase)
            .GetAlternateLookup<ReadOnlySpan<byte>>();

    public string Name { get; } = name;

    public byte[] Token { get; } = Encoding.ASCII.GetBytes(name);

    public ReadOnlySpan<byte> ArityError => _arityError;

    public static bool AcceptsArgumentCount(int count) => count >= 2;

    public bool TryFindSubcommand(ReadOnlySpan<byte> token, [MaybeNullWhen(false)] out CommandDefinition subcommand) =>
        _subcommands.TryGetValue(token, out subcommand);
}
