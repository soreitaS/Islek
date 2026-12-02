namespace Islek.Infrastructure.Parties;

public static class PublicStatementLimits
{
    public const int MaxDays = 366;
    public const int MaxMovements = 1000;
    public const int PageSize = 50;
    public const int MaxPage = (MaxMovements + PageSize - 1) / PageSize;

    public static bool IncludesPeriod(DateOnly from, DateOnly to) => to.DayNumber - from.DayNumber is >= 0 and < MaxDays;
}

public sealed class PublicStatementLimitException(string message) : Exception(message);

public sealed record PublicPartyStatement(string BusinessName, string PartyName, string CurrencyCode, DateOnly From, DateOnly To,
    DateTimeOffset ExpiresAtUtc, decimal OpeningBalance, decimal DebitTotal, decimal CreditTotal, decimal ClosingBalance,
    DateOnly Today, decimal CurrentBalance, DateTimeOffset CalculatedAtUtc, decimal PageOpeningBalance, bool HasMore,
    IReadOnlyList<PublicStatementEntry> Entries);

public sealed record PublicStatementEntry(DateOnly OperationDate, StatementEntryType Type, string DocumentNumber,
    decimal Debit, decimal Credit, decimal Balance);
