using System.Text;

namespace MiniResp.Text;

internal sealed class ByteStringComparer : IEqualityComparer<byte[]>, IAlternateEqualityComparer<ReadOnlySpan<byte>, byte[]>
{
    private readonly bool _ignoreAsciiCase;

    private ByteStringComparer(bool ignoreAsciiCase) => _ignoreAsciiCase = ignoreAsciiCase;

    public static ByteStringComparer Ordinal { get; } = new(ignoreAsciiCase: false);

    public static ByteStringComparer AsciiIgnoreCase { get; } = new(ignoreAsciiCase: true);

    public bool Equals(byte[]? x, byte[]? y) =>
        ReferenceEquals(x, y) || (x is not null && y is not null && Equals(x.AsSpan(), y));

    public int GetHashCode(byte[] obj) => GetHashCode(obj.AsSpan());

    public bool Equals(ReadOnlySpan<byte> alternate, byte[] other) =>
        _ignoreAsciiCase
            ? Ascii.EqualsIgnoreCase(alternate, other)
            : alternate.SequenceEqual(other);

    public int GetHashCode(ReadOnlySpan<byte> alternate)
    {
        var hash = new HashCode();
        if (!_ignoreAsciiCase)
        {
            hash.AddBytes(alternate);
            return hash.ToHashCode();
        }

        foreach (var value in alternate)
            hash.Add(value is >= (byte)'A' and <= (byte)'Z' ? (byte)(value | 0x20) : value);

        return hash.ToHashCode();
    }

    public byte[] Create(ReadOnlySpan<byte> alternate) => alternate.ToArray();
}
