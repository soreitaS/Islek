namespace Islek.Domain.Common;

public abstract class Entity
{
    public Guid Id { get; protected set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public uint Version { get; private set; }

    protected static Guid RequireId(Guid id) => id != Guid.Empty
        ? id : throw new ArgumentException("Kimlik boş olamaz.", nameof(id));

    protected static string RequireText(string value, int maxLength)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        value = value.Trim();
        return value.Length <= maxLength ? value
            : throw new ArgumentException($"Metin {maxLength} karakteri aşamaz.", nameof(value));
    }
}
