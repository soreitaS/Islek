using System.Globalization;

namespace Islek.Infrastructure.Sales;

public sealed class NoOpenReceivableException : Exception;
public sealed class ReminderChangedException : Exception;
public sealed record SaleReminder(Guid SaleId, string Number, string CustomerName, DateOnly? DueDate,
    decimal RemainingAmount, DateTimeOffset PreparedAtUtc, string Message, string? Phone = null);

public static class SaleReminderBuilder
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    public static SaleReminder Build(Guid saleId, CustomerSaleSummary summary, string? url = null)
    {
        if (summary.RemainingAmount <= 0) throw new NoOpenReceivableException();
        var due = summary.DueDate.HasValue ? $"Vade tarihi: {summary.DueDate.Value.ToString("dd.MM.yyyy", Turkish)}." : "Bu satış için vade tarihi belirtilmemiştir.";
        var message = $"Merhaba {summary.CustomerName},\n{summary.BusinessName} işletmesinden {summary.Number} numaralı satışınıza ait ödeme hatırlatmasıdır.\nKalan ödeme tutarı: {summary.RemainingAmount.ToString("N2", Turkish)} TL.\n{due}\nÖdeme yaptıysanız bizimle iletişime geçebilirsiniz. Teşekkür ederiz.";
        if (url is not null) message += "\n\nSatış özeti: " + url;
        return new(saleId, summary.Number, summary.CustomerName, summary.DueDate, summary.RemainingAmount, summary.PreparedAtUtc, message);
    }
}
