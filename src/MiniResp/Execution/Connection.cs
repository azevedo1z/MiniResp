using MiniResp.Protocol;
using MiniResp.Storage;
using MiniResp.Text;

namespace MiniResp.Execution;

internal sealed class Connection(long id) : IKeyWatcher
{
    private HashSet<byte[]>? _channels;
    private List<(Database Database, byte[] Key)>? _watchedKeys;
    private List<byte[][]>? _queuedCommands;

    public long Id { get; } = id;

    public int DatabaseIndex { get; set; }

    public byte[]? Name { get; set; }

    public bool CloseRequested { get; private set; }

    public int SubscriptionCount => _channels?.Count ?? 0;

    public bool IsSubscribed => SubscriptionCount > 0;

    public bool InTransaction => _queuedCommands is not null;

    public bool TransactionRejected { get; private set; }

    public bool WatchedKeyChanged { get; private set; }

    public IEnumerable<(Database Database, byte[] Key)> WatchedKeys => _watchedKeys ?? [];

    public void RequestClose() => CloseRequested = true;

    public void Subscribe(ReadOnlySpan<byte> channel)
    {
        _channels ??= [with(ByteStringComparer.Ordinal)];
        _channels.GetAlternateLookup<ReadOnlySpan<byte>>().Add(channel);
    }

    public void Unsubscribe(ReadOnlySpan<byte> channel) =>
        _channels?.GetAlternateLookup<ReadOnlySpan<byte>>().Remove(channel);

    public byte[][] UnsubscribeAll()
    {
        if (_channels is null)
            return [];

        var channels = _channels.ToArray();
        _channels.Clear();
        return channels;
    }

    public void BeginTransaction() => _queuedCommands = [];

    public bool TryQueue(CommandArguments arguments)
    {
        if (_queuedCommands is null)
            return false;

        var copy = new byte[arguments.Count][];
        for (var index = 0; index < arguments.Count; index++)
            copy[index] = arguments.ToArray(index);

        _queuedCommands.Add(copy);
        return true;
    }

    public void MarkTransactionRejected() => TransactionRejected = InTransaction;

    public IReadOnlyList<byte[][]> EndTransaction()
    {
        UnwatchAll();
        
        var queued = _queuedCommands ?? [];
        _queuedCommands = null;
        TransactionRejected = false;

        return queued;
    }

    public void Watch(Database database, ReadOnlySpan<byte> key)
    {
        _watchedKeys ??= [];
        foreach (var (watchedDatabase, watchedKey) in _watchedKeys)
        {
            if (watchedDatabase == database && key.SequenceEqual(watchedKey))
                return;
        }

        var copy = key.ToArray();
        database.Watch(copy, this);
        _watchedKeys.Add((database, copy));
    }

    public void UnwatchAll()
    {
        foreach (var (database, key) in WatchedKeys)
            database.Unwatch(key, this);

        _watchedKeys = null;
        WatchedKeyChanged = false;
    }

    public void OnWatchedKeyChanged() => WatchedKeyChanged = true;
}
