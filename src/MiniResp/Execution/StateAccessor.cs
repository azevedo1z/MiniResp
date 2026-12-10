using System.Text;
using MiniResp.Storage;
using MiniResp.Text;

namespace MiniResp.Execution;

internal sealed class StateAccessor(Engine engine)
{
    public void SetString(int databaseIndex, byte[] key, byte[] value)
    {
        using (engine.EnterAccessorScope())
            GetDatabase(databaseIndex).Set(key, value, Entry.NoExpiry);
    }

    public byte[]? GetString(int databaseIndex, byte[] key)
    {
        using (engine.EnterAccessorScope())
        {
            return GetDatabase(databaseIndex).FindLive(key) switch
            {
                null => null,
                { Value: byte[] value } => [.. value],
                _ => throw WrongType(),
            };
        }
    }

    public void HashSet(int databaseIndex, byte[] key, byte[] field, byte[] value)
    {
        using (engine.EnterAccessorScope())
        {
            var database = GetDatabase(databaseIndex);
            var hash = FindHash(databaseIndex, key);
            database.SetHashField(key, ref hash, field, [.. value]);
        }
    }

    public byte[]? HashGet(int databaseIndex, byte[] key, byte[] field)
    {
        using (engine.EnterAccessorScope())
            return FindHash(databaseIndex, key)?.Get(field)?.ToArray();
    }

    public KeyValuePair<byte[], byte[]>[] HashGetAll(int databaseIndex, byte[] key)
    {
        using (engine.EnterAccessorScope())
        {
            return FindHash(databaseIndex, key)?.Fields
                .Select(pair => KeyValuePair.Create(pair.Key.ToArray(), pair.Value.ToArray()))
                .ToArray() ?? [];
        }
    }

    public bool Exists(int databaseIndex, byte[] key)
    {
        using (engine.EnterAccessorScope())
            return GetDatabase(databaseIndex).FindLive(key) is not null;
    }

    public bool Delete(int databaseIndex, byte[] key)
    {
        using (engine.EnterAccessorScope())
            return GetDatabase(databaseIndex).Remove(key);
    }

    public List<byte[]> Keys(int databaseIndex, byte[] pattern)
    {
        using (engine.EnterAccessorScope())
        {
            return
            [
                .. GetDatabase(databaseIndex).LiveKeys()
                    .Where(key => GlobPattern.IsMatch(pattern, key))
                    .Select(key => key.ToArray()),
            ];
        }
    }

    public TimeSpan? GetTtl(int databaseIndex, byte[] key)
    {
        using (engine.EnterAccessorScope())
        {
            if (GetDatabase(databaseIndex).FindLive(key) is not { HasExpiry: true } entry)
                return null;

            var remaining = entry.ExpiresAt - engine.Clock.Now;
            return remaining >= (long)TimeSpan.MaxValue.TotalMilliseconds
                ? TimeSpan.MaxValue
                : TimeSpan.FromMilliseconds(remaining);
        }
    }

    public bool SetTtl(int databaseIndex, byte[] key, TimeSpan ttl)
    {
        using (engine.EnterAccessorScope())
        {
            var database = GetDatabase(databaseIndex);
            if (database.FindLive(key) is not { } entry)
                return false;

            var milliseconds = (long)Math.Ceiling(ttl.TotalMilliseconds);
            database.SetExpiry(key, entry, engine.Clock.Now + milliseconds);
            return true;
        }
    }

    public bool RemoveTtl(int databaseIndex, byte[] key)
    {
        using (engine.EnterAccessorScope())
        {
            var database = GetDatabase(databaseIndex);
            if (database.FindLive(key) is not { } entry)
                return false;

            database.Persist(key, entry);
            return true;
        }
    }

    public void FlushAll()
    {
        using (engine.EnterAccessorScope())
            engine.FlushAll();
    }

    private Database GetDatabase(int databaseIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(databaseIndex, "database");
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(databaseIndex, Engine.DatabaseCount, "database");
        return engine.GetDatabase(databaseIndex);
    }

    private HashValue? FindHash(int databaseIndex, byte[] key) =>
        GetDatabase(databaseIndex).FindLive(key) switch
        {
            null => null,
            { Value: HashValue hash } => hash,
            _ => throw WrongType(),
        };

    private static InvalidOperationException WrongType() =>
        new(Encoding.ASCII.GetString(ErrorReplies.WrongType));
}
