namespace MiniResp.Storage;

internal sealed class Entry(object value, long expiresAt)
{
    public const long NoExpiry = -1;

    public object Value { get; set; } = value;

    public long ExpiresAt { get; set; } = expiresAt;

    public long Sequence { get; init; }

    public bool HasExpiry => ExpiresAt != NoExpiry;

    public bool IsExpiredAt(long now) => HasExpiry && now > ExpiresAt;
}
