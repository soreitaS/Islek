using Islek.Domain.Common;
using System.Net.Mail;
using System.Text.RegularExpressions;

namespace Islek.Domain.Parties;

/// <summary>Aynı cari hem müşteri hem tedarikçi olabilir. Bakiye hareketlerden türetilecektir.</summary>
public sealed class Party : TenantEntity
{
    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public bool IsGeneralCustomer { get; private set; }
    public bool IsCustomer { get; private set; }
    public bool IsSupplier { get; private set; }
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public bool IsActive { get; private set; } = true;
    private Party() { }

    public Party(Guid id, Guid tenantId, string code, string name, bool isCustomer, bool isSupplier, string? phone = null, string? email = null)
    {
        if (!isCustomer && !isSupplier)
            throw new ArgumentException("Cari en az bir role sahip olmalıdır.");
        Id = RequireId(id);
        TenantId = RequireId(tenantId);
        Code = RequireText(code, 64).ToUpperInvariant();
        Name = RequireText(name, 200);
        IsCustomer = isCustomer;
        IsSupplier = isSupplier;
        SetContactDetails(phone, email);
    }
    public static Party GeneralCustomer(Guid tenantId, string code) =>
        new Party(Guid.NewGuid(), tenantId, code, "Genel Müşteri", true, false) { IsGeneralCustomer = true };

    public void SetContactDetails(string? phone, string? email)
    {
        if (IsGeneralCustomer) throw new ArgumentException("Genel Müşteri kartına kişisel iletişim bilgisi eklenemez.");
        var normalizedPhone = NormalizePhone(phone);
        var normalizedEmail = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        if (normalizedEmail is not null && (normalizedEmail.Length > 254 || normalizedEmail.Any(char.IsControl) ||
            !MailAddress.TryCreate(normalizedEmail, out var address) || address.Address != normalizedEmail ||
            !address.Host.Contains('.') || address.Host.StartsWith('.') || address.Host.EndsWith('.')))
            throw new ArgumentException("Geçerli bir e-posta adresi girin veya alanı boş bırakın (en fazla 254 karakter).");
        Phone = normalizedPhone; Email = normalizedEmail;
    }
    public static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        phone = phone.Trim();
        if (phone.Length > 64 || phone.Any(c => !(char.IsAsciiDigit(c) || c is '+' or ' ' or '(' or ')' or '-' or '.')))
            throw new ArgumentException("Telefonu ülke koduyla girin. Örn. +90 532 123 45 67.");
        phone = string.Concat(phone.Where(c => char.IsAsciiDigit(c) || c == '+'));
        if (phone.StartsWith("00")) phone = "+" + phone[2..];
        else if (phone.Length == 11 && phone[0] == '0') phone = "+90" + phone[1..];
        else if (phone.Length == 10 && phone[0] is >= '2' and <= '5') phone = "+90" + phone;
        else if (phone.Length == 12 && phone.StartsWith("90")) phone = "+" + phone;
        if (!Regex.IsMatch(phone, @"^\+[1-9][0-9]{7,14}$"))
            throw new ArgumentException("Telefonu ülke koduyla ve 8–15 rakamla girin. Örn. +90 532 123 45 67.");
        return phone;
    }
}
