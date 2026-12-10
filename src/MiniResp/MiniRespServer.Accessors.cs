using System.Diagnostics.CodeAnalysis;
using System.Text;
using MiniResp.Text;

namespace MiniResp;

public sealed partial class MiniRespServer
{
    /// <summary>Stores a string value, replacing any value and expiry, like <c>SET</c>.</summary>
    public void StringSet(string key, string value, int database = 0) => _state.SetString(database, EncodeUtf8(key), EncodeUtf8(value));

    /// <inheritdoc cref="StringSet(string, string, int)"/>
    public void StringSet(byte[] key, byte[] value, int database = 0)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(value);
        _state.SetString(database, key, [.. value]);
    }

    /// <summary>Returns the string value, or <c>null</c> when the key does not exist or has expired.</summary>
    public string? StringGet(string key, int database = 0) => DecodeUtf8(_state.GetString(database, EncodeUtf8(key)));

    /// <inheritdoc cref="StringGet(string, int)"/>
    public byte[]? StringGet(byte[] key, int database = 0) => _state.GetString(database, NotNull(key));

    /// <summary>Sets a hash field, creating the hash when the key does not exist, like <c>HSET</c>.</summary>
    public void HashSet(string key, string field, string value, int database = 0) =>
        _state.HashSet(database, EncodeUtf8(key), EncodeUtf8(field), EncodeUtf8(value));

    /// <inheritdoc cref="HashSet(string, string, string, int)"/>
    public void HashSet(byte[] key, byte[] field, byte[] value, int database = 0) =>
        _state.HashSet(database, NotNull(key), NotNull(field), NotNull(value));

    /// <summary>Returns the value of a hash field, or <c>null</c> when the key or the field does not exist.</summary>
    public string? HashGet(string key, string field, int database = 0) =>
        DecodeUtf8(_state.HashGet(database, EncodeUtf8(key), EncodeUtf8(field)));

    /// <inheritdoc cref="HashGet(string, string, int)"/>
    public byte[]? HashGet(byte[] key, byte[] field, int database = 0) =>
        _state.HashGet(database, NotNull(key), NotNull(field));

    /// <summary>Returns every field and value of a hash; empty when the key does not exist.</summary>
    /// <remarks>
    /// Fields are decoded as UTF-8, so two binary fields that are not valid UTF-8 can decode to the same text and
    /// make this overload throw <see cref="ArgumentException"/>; read such hashes with the <c>byte[]</c> overload.
    /// </remarks>
    public IReadOnlyDictionary<string, string> HashGetAll(string key, int database = 0) =>
        _state.HashGetAll(database, EncodeUtf8(key)).ToDictionary(pair => DecodeUtf8(pair.Key), pair => DecodeUtf8(pair.Value));

    /// <inheritdoc cref="HashGetAll(string, int)"/>
    /// <remarks>The dictionary compares its <c>byte[]</c> keys by content.</remarks>
    public IReadOnlyDictionary<byte[], byte[]> HashGetAll(byte[] key, int database = 0) =>
        new Dictionary<byte[], byte[]>(_state.HashGetAll(database, NotNull(key)), ByteStringComparer.Ordinal);

    /// <summary>Returns <c>true</c> when the key exists and has not expired.</summary>
    public bool Exists(string key, int database = 0) => _state.Exists(database, EncodeUtf8(key));

    /// <inheritdoc cref="Exists(string, int)"/>
    public bool Exists(byte[] key, int database = 0) => _state.Exists(database, NotNull(key));

    /// <summary>Removes the key; returns <c>true</c> when it existed.</summary>
    public bool Delete(string key, int database = 0) => _state.Delete(database, EncodeUtf8(key));

    /// <inheritdoc cref="Delete(string, int)"/>
    public bool Delete(byte[] key, int database = 0) => _state.Delete(database, NotNull(key));

    /// <summary>Returns the keys matching a glob-style pattern, as <c>KEYS</c> does, in no particular order.</summary>
    public IReadOnlyList<string> Keys(string pattern = "*", int database = 0) =>
        [.. _state.Keys(database, EncodeUtf8(pattern)).Select(key => DecodeUtf8(key))];

    /// <inheritdoc cref="Keys(string, int)"/>
    public IReadOnlyList<byte[]> Keys(byte[] pattern, int database = 0) => _state.Keys(database, NotNull(pattern));

    /// <summary>
    /// Returns the time left before the key expires, or <c>null</c> when the key does not exist or has no
    /// expiry; use <see cref="Exists(string, int)"/> to tell those apart.
    /// </summary>
    public TimeSpan? GetTtl(string key, int database = 0) => _state.GetTtl(database, EncodeUtf8(key));

    /// <inheritdoc cref="GetTtl(string, int)"/>
    public TimeSpan? GetTtl(byte[] key, int database = 0) => _state.GetTtl(database, NotNull(key));

    /// <summary>
    /// Sets the time left before the key expires, counted from the server clock; zero or less deletes the key,
    /// like <c>PEXPIRE</c>. Returns <c>false</c> when the key does not exist.
    /// </summary>
    public bool SetTtl(string key, TimeSpan ttl, int database = 0) => _state.SetTtl(database, EncodeUtf8(key), ttl);

    /// <inheritdoc cref="SetTtl(string, TimeSpan, int)"/>
    public bool SetTtl(byte[] key, TimeSpan ttl, int database = 0) => _state.SetTtl(database, NotNull(key), ttl);

    /// <summary>
    /// Removes the key's expiry so it never expires, like <c>PERSIST</c>. Returns <c>false</c> when the key does not exist.
    /// </summary>
    public bool RemoveTtl(string key, int database = 0) => _state.RemoveTtl(database, EncodeUtf8(key));

    /// <inheritdoc cref="RemoveTtl(string, int)"/>
    public bool RemoveTtl(byte[] key, int database = 0) => _state.RemoveTtl(database, NotNull(key));

    /// <summary>Removes every key from every database, like <c>FLUSHALL</c>.</summary>
    public void FlushAll() => _state.FlushAll();

    private static byte[] EncodeUtf8(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Encoding.UTF8.GetBytes(text);
    }

    private static byte[] NotNull(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return bytes;
    }

    [return: NotNullIfNotNull(nameof(bytes))]
    private static string? DecodeUtf8(byte[]? bytes) => bytes is null ? null : Encoding.UTF8.GetString(bytes);
}
