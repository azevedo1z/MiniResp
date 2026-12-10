using MiniResp.Text;

namespace MiniResp.Storage;

internal sealed class HashValue
{
    private readonly Dictionary<byte[], byte[]> _fields = [with(ByteStringComparer.Ordinal)];
    private readonly Dictionary<byte[], byte[]>.AlternateLookup<ReadOnlySpan<byte>> _lookup;

    public HashValue() => _lookup = _fields.GetAlternateLookup<ReadOnlySpan<byte>>();

    public int Count => _fields.Count;

    public IEnumerable<KeyValuePair<byte[], byte[]>> Fields => _fields;

    public byte[]? Get(ReadOnlySpan<byte> field)
        => _lookup.TryGetValue(field, out var value) ? value : null;

    public bool Set(ReadOnlySpan<byte> field, byte[] value)
    {
        var added = !_lookup.ContainsKey(field);
        _lookup[field] = value;

        return added;
    }

    public bool Remove(ReadOnlySpan<byte> field) => _lookup.Remove(field);
}
