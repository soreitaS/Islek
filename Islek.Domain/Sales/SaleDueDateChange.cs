using Islek.Domain.Purchasing;

namespace Islek.Domain.Sales;

public sealed class SaleDueDateChange : PostedEntity
{
    public Guid SaleId { get; private set; }
    public int Revision { get; private set; }
    public DateOnly OperationDate { get; private set; }
    public DateOnly? PreviousDueDate { get; private set; }
    public DateOnly? DueDate { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public string CreatedByName { get; private set; } = null!;
    public string Reason { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;
    private SaleDueDateChange() { }
    public SaleDueDateChange(Guid id, Sale sale, int revision, DateOnly? previous, DateOnly? dueDate, Guid userId, string userName, string reason, string hash)
    {
        Id = RequireId(id); TenantId = sale.TenantId; SaleId = sale.Id;
        if (revision <= 0 || dueDate == previous) throw new ArgumentException("Farklı bir vade tarihi seçin veya mevcut vadeyi kaldırın.");
        if (dueDate.HasValue && (dueDate < sale.OperationDate || dueDate > new DateOnly(2100, 12, 31)))
            throw new ArgumentException("Vade tarihi satış tarihinden önce veya 2100 yılından sonra olamaz.");
        Revision = revision; OperationDate = sale.OperationDate; PreviousDueDate = previous; DueDate = dueDate;
        CreatedByUserId = RequireId(userId); CreatedByName = RequireText(userName, 200);
        Reason = RequireText(reason, 500); RequestHash = RequireText(hash, 64);
    }
}
