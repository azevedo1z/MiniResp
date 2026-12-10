using System.Diagnostics.CodeAnalysis;
using MiniResp.Text;

namespace MiniResp.Storage;

internal sealed class Database
{
    private readonly Dictionary<byte[], Entry> _entries = [with(ByteStringComparer.Ordinal)];
    private readonly Dictionary<byte[], Entry>.AlternateLookup<ReadOnlySpan<byte>> _entryLookup;
    private readonly Dictionary<byte[], List<IKeyWatcher>> _watchers = [with(ByteStringComparer.Ordinal)];
    private readonly Dictionary<byte[], List<IKeyWatcher>>.AlternateLookup<ReadOnlySpan<byte>> _watcherLookup;
    private readonly Clock _clock;
    private long _lastSequence;

    public Database(Clock clock)
    {
        _clock = clock;
        _entryLookup = _entries.GetAlternateLookup<ReadOnlySpan<byte>>();
        _watcherLookup = _watchers.GetAlternateLookup<ReadOnlySpan<byte>>();
    }

    public Entry? FindLive(ReadOnlySpan<byte> key)
    {
        if (!_entryLookup.TryGetValue(key, out var entry))
            return null;

        if (entry.IsExpiredAt(_clock.Now))
        {
            _entryLookup.Remove(key);
            NotifyWatchers(key);
            return null;
        }

        return entry;
    }

    /// <summary>Removes <paramref name="key"/> when its expiry has passed, notifying its watchers, as any read would.</summary>
    public void PurgeIfExpired(ReadOnlySpan<byte> key) => FindLive(key);

    public void Set(ReadOnlySpan<byte> key, object value, long expiresAt)
    {
        NotifyWatchers(key);
        if (IsAlreadyPast(expiresAt))
        {
            _entryLookup.Remove(key);
            return;
        }

        if (_entryLookup.TryGetValue(key, out var entry))
        {
            entry.Value = value;
            entry.ExpiresAt = expiresAt;
            return;
        }

        _entryLookup[key] = new Entry(value, expiresAt) { Sequence = ++_lastSequence };
    }

    public void SetExpiry(ReadOnlySpan<byte> key, Entry entry, long expiresAt)
    {
        NotifyWatchers(key);
        if (expiresAt <= _clock.Now)
        {
            _entryLookup.Remove(key);
            return;
        }

        entry.ExpiresAt = expiresAt;
    }

    public bool Persist(ReadOnlySpan<byte> key, Entry entry)
    {
        if (!entry.HasExpiry)
            return false;

        NotifyWatchers(key);
        entry.ExpiresAt = Entry.NoExpiry;
        return true;
    }

    public void ReplaceValue(ReadOnlySpan<byte> key, Entry entry, object value)
    {
        NotifyWatchers(key);
        entry.Value = value;
    }

    public bool SetHashField(ReadOnlySpan<byte> key, [NotNull] ref HashValue? hash, ReadOnlySpan<byte> field, byte[] value)
    {
        if (hash is null)
        {
            hash = new HashValue();
            Set(key, hash, Entry.NoExpiry);
        }
        else
            NotifyWatchers(key);

        return hash.Set(field, value);
    }

    public bool Remove(ReadOnlySpan<byte> key)
    {
        if (FindLive(key) is null)
            return false;

        _entryLookup.Remove(key);
        NotifyWatchers(key);
        return true;
    }

    public bool Rename(ReadOnlySpan<byte> source, ReadOnlySpan<byte> destination)
    {
        if (FindLive(source) is not { } entry)
            return false;

        if (!source.SequenceEqual(destination))
        {
            _entryLookup.Remove(source);
            _entryLookup[destination] = entry;
            NotifyWatchers(source);
            NotifyWatchers(destination);
        }

        return true;
    }

    public void NotifyWatchers(ReadOnlySpan<byte> key)
    {
        if (_watchers.Count > 0 && _watcherLookup.TryGetValue(key, out var watchers))
        {
            foreach (var watcher in watchers)
                watcher.OnWatchedKeyChanged();
        }
    }

    public void Watch(ReadOnlySpan<byte> key, IKeyWatcher watcher)
    {
        if (!_watcherLookup.TryGetValue(key, out var watchers))
        {
            watchers = [];
            _watcherLookup[key] = watchers;
        }

        watchers.Add(watcher);
    }

    public void Unwatch(byte[] key, IKeyWatcher watcher)
    {
        if (_watchers.TryGetValue(key, out var watchers) && watchers.Remove(watcher) && watchers.Count == 0)
            _watchers.Remove(key);
    }

    public int CountLive()
    {
        RemoveExpired();
        return _entries.Count;
    }

    public IReadOnlyCollection<KeyValuePair<byte[], Entry>> LiveEntries()
    {
        RemoveExpired();
        return _entries;
    }

    public List<byte[]> LiveKeys()
    {
        RemoveExpired();
        return [.. _entries.Keys];
    }

    public byte[]? RandomKey(Random random)
    {
        RemoveExpired();
        return _entries.Count == 0 ? null : _entries.Keys.ElementAt(random.Next(_entries.Count));
    }

    public (List<KeyValuePair<byte[], Entry>> Batch, long NextCursor) Scan(long cursor, int count)
    {
        RemoveExpired();

        var batch = _entries
            .Where(pair => pair.Value.Sequence > cursor)
            .OrderBy(pair => pair.Value.Sequence)
            .Take(count + 1)
            .ToList();

        if (batch.Count <= count)
            return (batch, 0);

        batch.RemoveAt(count);
        return (batch, batch[^1].Value.Sequence);
    }

    public void Clear()
    {
        foreach (var key in _watchers.Keys)
            if (_entries.ContainsKey(key))
                NotifyWatchers(key);

        _entries.Clear();
    }

    private void RemoveExpired()
    {
        var now = _clock.Now;
        foreach (var (key, entry) in _entries)
        {
            if (entry.IsExpiredAt(now))
            {
                _entries.Remove(key);
                NotifyWatchers(key);
            }
        }
    }

    private bool IsAlreadyPast(long expiresAt) => expiresAt != Entry.NoExpiry && expiresAt <= _clock.Now;
}
