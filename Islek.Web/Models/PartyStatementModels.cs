namespace Islek.Web.Models;

public sealed record PartyStatementInfo(Guid PartyId, string Code, string Name, string CurrencyCode,
    DateOnly? From, DateOnly? To, decimal OpeningBalance, decimal DebitTotal, decimal CreditTotal,
    decimal ClosingBalance, decimal PageOpeningBalance, int TotalCount, int Offset, int Limit,
    bool HasMore, List<PartyStatementEntry> Entries);
public sealed record PartyStatementEntry(Guid MovementId, Guid DocumentId, string DocumentNumber, string Type,
    DateOnly OperationDate, DateTimeOffset RecordedAtUtc, string? Reference, string? RelatedSaleNumber,
    string? RelatedReceiptNumber, string? PaymentMethod, decimal Amount, decimal Debit, decimal Credit, decimal Balance);
