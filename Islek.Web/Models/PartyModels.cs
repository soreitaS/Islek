using System.ComponentModel.DataAnnotations;

namespace Islek.Web.Models;

public sealed record PartyInfo(Guid Id, string Code, string Name, bool IsCustomer, bool IsSupplier, uint Version,
    string? Phone, string? Email, bool IsGeneralCustomer);

public class PartyContactInput
{
    [StringLength(64, ErrorMessage = "Telefon en fazla 64 karakter olabilir.")] public string? Phone { get; set; }
    [StringLength(254, ErrorMessage = "E-posta en fazla 254 karakter olabilir.")] public string? Email { get; set; }
    public static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class CreatePartyInput : PartyContactInput, IValidatableObject
{
    [Required(ErrorMessage = "Cari adı gereklidir."), StringLength(200)] public string Name { get; set; } = "";
    [Required(ErrorMessage = "Cari kodu gereklidir."), StringLength(64)] public string Code { get; set; } = "";
    public bool IsCustomer { get; set; } = true;
    public bool IsSupplier { get; set; }
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (!IsCustomer && !IsSupplier) yield return new("En az bir cari türü seçin: müşteri veya tedarikçi.");
    }
}
