using System.Buffers;

namespace MiniResp.Protocol;

internal sealed class CommandArguments
{
    /// <summary>Bytes first rented for the arguments; enough for a typical command such as <c>SET key value</c> without growing.</summary>
    private const int InitialDataCapacity = 256;

    /// <summary>Argument slots first allocated; most commands have fewer, and the array doubles when one has more.</summary>
    private const int InitialArgumentCapacity = 8;

    /// <summary>
    /// Largest buffer kept between commands. A bigger one, grown by a large value, goes back to the pool on
    /// <see cref="Clear"/> so an idle connection does not hold it; smaller ones are kept to avoid renting again.
    /// </summary>
    private const int RetainedDataCapacity = 64 * 1024;

    private byte[] _data = ArrayPool<byte>.Shared.Rent(InitialDataCapacity);
    private Range[] _ranges = new Range[InitialArgumentCapacity];
    private int _dataLength;
    private int _openArgumentStart;

    public int Count { get; private set; }

    public ReadOnlySpan<byte> this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)Count, nameof(index));
            return _data.AsSpan(_ranges[index]);
        }
    }

    public byte[] ToArray(int index) => this[index].ToArray();

    public void Clear()
    {
        Count = 0;
        _dataLength = 0;
        
        if (_data.Length > RetainedDataCapacity)
        {
            ArrayPool<byte>.Shared.Return(_data);
            _data = ArrayPool<byte>.Shared.Rent(InitialDataCapacity);
        }
    }

    public void Load(IReadOnlyList<byte[]> arguments)
    {
        Clear();
        foreach (var argument in arguments)
            Add(argument);
    }

    public void Add(in ReadOnlySequence<byte> value)
    {
        var length = checked((int)value.Length);
        EnsureDataCapacity(length);
        value.CopyTo(_data.AsSpan(_dataLength));
        AddArgumentRange(_dataLength, length);
        _dataLength += length;
    }

    public void Add(ReadOnlySpan<byte> value)
    {
        EnsureDataCapacity(value.Length);
        value.CopyTo(_data.AsSpan(_dataLength));
        AddArgumentRange(_dataLength, value.Length);
        _dataLength += value.Length;
    }

    public void BeginArgument() => _openArgumentStart = _dataLength;

    public void Append(byte value)
    {
        EnsureDataCapacity(1);
        _data[_dataLength++] = value;
    }

    public void EndArgument() => AddArgumentRange(_openArgumentStart, _dataLength - _openArgumentStart);

    private void AddArgumentRange(int start, int length)
    {
        if (Count == _ranges.Length)
            Array.Resize(ref _ranges, _ranges.Length * 2);

        _ranges[Count++] = new Range(start, start + length);
    }

    private void EnsureDataCapacity(int additional)
    {
        var required = _dataLength + additional;
        if (required <= _data.Length)
            return;

        var grown = ArrayPool<byte>.Shared.Rent(GrownCapacity(_data.Length, required));
        _data.AsSpan(0, _dataLength).CopyTo(grown);
        ArrayPool<byte>.Shared.Return(_data);
        _data = grown;
    }

    private static int GrownCapacity(int current, int required)
    {
        var doubled = (int)Math.Min(current * 2L, Array.MaxLength);
        return Math.Max(required, doubled);
    }
}
