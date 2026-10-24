namespace Islek.Domain.Tenancy;

/// <summary>Yalnızca sunucu tarafından doğrulanmış işletme üyeliğinden doldurulur.</summary>
public interface ITenantContext
{
    Guid? TenantId { get; }
}
