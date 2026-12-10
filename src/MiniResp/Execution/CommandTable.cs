using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using MiniResp.Commands;
using MiniResp.Text;

namespace MiniResp.Execution;

internal static class CommandTable
{
    private static readonly FrozenDictionary<byte[], CommandDefinition>.AlternateLookup<ReadOnlySpan<byte>> Commands =
        ConnectionCommands.Definitions
            .Concat(ServerCommands.Definitions)
            .Concat(PubSubCommands.Definitions)
            .Concat(KeyCommands.Definitions)
            .Concat(ExpiryCommands.Definitions)
            .Concat(StringCommands.Definitions)
            .Concat(StringRangeCommands.Definitions)
            .Concat(CounterCommands.Definitions)
            .Concat(HashCommands.Definitions)
            .Concat(TransactionCommands.Definitions)
            .ToFrozenDictionary(command => command.Token, ByteStringComparer.AsciiIgnoreCase)
            .GetAlternateLookup<ReadOnlySpan<byte>>();

    private static readonly FrozenDictionary<byte[], CommandGroup>.AlternateLookup<ReadOnlySpan<byte>> Groups =
        ConnectionCommands.Groups
            .Concat(ServerCommands.Groups)
            .ToFrozenDictionary(group => group.Token, ByteStringComparer.AsciiIgnoreCase)
            .GetAlternateLookup<ReadOnlySpan<byte>>();

    public static bool TryFind(ReadOnlySpan<byte> name, [MaybeNullWhen(false)] out CommandDefinition command) =>
        Commands.TryGetValue(name, out command);

    public static bool TryFindGroup(ReadOnlySpan<byte> name, [MaybeNullWhen(false)] out CommandGroup group) =>
        Groups.TryGetValue(name, out group);
}
