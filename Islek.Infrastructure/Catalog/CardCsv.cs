using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Islek.Domain.Catalog;
using Islek.Domain.Parties;
using Islek.Domain.Sales;

namespace Islek.Infrastructure.Catalog;

public sealed record CsvRecord(int Line, string[] Values);
public sealed record ImportRow(int Line, string[] Values, List<string> Errors);
public sealed record ParsedCards(string[] Headers, List<ImportRow> Rows, List<string> Errors);

public static class CardCsv
{
    public const int MaxBytes = 1048576;
    public const int MaxRows = 500;
    public static string[] Headers(string kind) => kind switch {
        "products" => ["Kod", "Ad", "Barkod", "Birim", "Tur", "BirimFiyat", "KdvOrani", "FiyatTipi", "MinimumStok", "Kategori", "Marka", "Aktif"],
        "parties" => ["Kod", "Ad", "Musteri", "Tedarikci", "Telefon", "Eposta"],
        _ => throw new ArgumentException("Ürün veya cari içe aktarma türü seçin.")
    };
    public static string Template(string kind) => string.Join(';', Headers(kind)) + "\r\n" + (kind == "products"
        ? "ORNEK-001;Örnek ürün;8690000000001;Adet;Stok;120,00;20;Dahil;5;Aksesuar;Örnek marka;Evet\r\n"
        : "CARI-001;Örnek müşteri;Evet;Hayir;+90 532 123 45 67;ornek@example.test\r\n");

    // Quoted delimiters, escaped quotes and multiline fields retain their physical starting line.
    public static List<CsvRecord> Read(string csv)
    {
        if (Encoding.UTF8.GetByteCount(csv) > MaxBytes || csv.IndexOf('\0') >= 0 || csv.Contains('\ufffd'))
            throw new ArgumentException("Dosya en fazla 1 MiB ve geçerli UTF-8 metni olmalıdır.");
        csv = csv.TrimStart('\ufeff');
        var firstLine = csv.Split(['\r', '\n'], 2)[0];
        var delimiter = firstLine.Contains(';') ? ';' : ',';
        var result = new List<CsvRecord>(); var values = new List<string>(); var field = new StringBuilder();
        var quoted = false; var closed = false; var line = 1; var start = 1;
        void Field() { values.Add(field.ToString().Trim()); field.Clear(); closed = false; }
        void Record() {
            Field();
            if (values.Any(v => v.Length > 0)) result.Add(new(start, values.ToArray()));
            values.Clear();
            if (result.Count > MaxRows + 1) throw new ArgumentException("Bir dosyada en fazla 500 veri satırı olabilir.");
        }
        for (var i = 0; i < csv.Length; i++) {
            var ch = csv[i];
            if (quoted) {
                if (ch == '"') { if (i + 1 < csv.Length && csv[i + 1] == '"') { field.Append('"'); i++; } else { quoted = false; closed = true; } }
                else { field.Append(ch); if (ch == '\n' || (ch == '\r' && (i + 1 == csv.Length || csv[i + 1] != '\n'))) line++; }
            }
            else if (ch == delimiter) Field();
            else if (ch is '\r' or '\n') { Record(); if (ch == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n') i++; line++; start = line; }
            else if (ch == '"' && field.Length == 0 && !closed) quoted = true;
            else if (ch == '"' || closed) throw new ArgumentException($"Satır {line}: CSV tırnak yapısı geçersiz.");
            else field.Append(ch);
        }
        if (quoted) throw new ArgumentException($"Satır {start}: kapatılmamış tırnak var.");
        if (field.Length > 0 || values.Count > 0 || closed) Record();
        return result;
    }

    public static ParsedCards Parse(string kind, string csv, Guid tenantId)
    {
        var headers = Headers(kind); var errors = new List<string>(); var rows = new List<ImportRow>();
        List<CsvRecord> records;
        try { records = Read(csv); } catch (ArgumentException ex) { return new(headers, rows, [ex.Message]); }
        if (records.Count == 0) return new(headers, rows, ["Dosya boş. Şablonu kullanın."]);
        // Accept previously exported four-column party files without rewriting signed preview payloads.
        if (kind == "parties" && records[0].Values.SequenceEqual(headers.Take(4), StringComparer.OrdinalIgnoreCase))
            headers = headers.Take(4).ToArray();
        if (kind == "products" && records[0].Values.SequenceEqual(headers.Take(9), StringComparer.OrdinalIgnoreCase))
            headers = headers.Take(9).ToArray();
        if (!records[0].Values.SequenceEqual(headers, StringComparer.OrdinalIgnoreCase))
            return new(headers, rows, ["Başlıklar şablonla aynı sırada olmalıdır: " + string.Join(';', headers)]);
        if (records.Count == 1) errors.Add("En az bir veri satırı gereklidir.");
        foreach (var record in records.Skip(1)) {
            var row = new ImportRow(record.Line, record.Values, []); rows.Add(row);
            if (row.Values.Length != headers.Length) { row.Errors.Add($"{headers.Length} sütun bekleniyor; {row.Values.Length} sütun bulundu."); continue; }
            try { if (kind == "products") Product(row.Values, tenantId); else Party(row.Values, tenantId); }
            catch (ArgumentException ex) { row.Errors.Add(ex.Message); }
        }
        foreach (var group in rows.Where(x => x.Values.Length == headers.Length).GroupBy(x => x.Values[0].ToUpperInvariant()).Where(g => g.Count() > 1))
            foreach (var row in group) row.Errors.Add("Dosyada aynı kod birden fazla kez bulunuyor.");
        if (kind == "products") foreach (var group in rows.Where(x => x.Values.Length == headers.Length && x.Values[2].Length > 0).GroupBy(x => x.Values[2]).Where(g => g.Count() > 1))
            foreach (var row in group) row.Errors.Add("Dosyada aynı barkod birden fazla kez bulunuyor.");
        return new(headers, rows, errors);
    }
    private static decimal Number(string text, string field)
    {
        if (!Regex.IsMatch(text, @"^\d+(?:[.,]\d+)?$") || !decimal.TryParse(text.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
            throw new ArgumentException($"{field}: yalnızca sayı girin; binlik ayırıcı kullanmayın.");
        return value;
    }
    public static Product Product(string[] v, Guid tenantId)
    {
        if (string.IsNullOrWhiteSpace(v[0]) || v[0].Length > 64) throw new ArgumentException("Kod zorunludur ve en fazla 64 karakter olabilir.");
        if (string.IsNullOrWhiteSpace(v[1]) || v[1].Length > 200) throw new ArgumentException("Ad zorunludur ve en fazla 200 karakter olabilir.");
        if (v[2].Length > 128 || string.IsNullOrWhiteSpace(v[3]) || v[3].Length > 20) throw new ArgumentException("Barkod en fazla 128 karakter; birim zorunlu ve en fazla 20 karakter olmalıdır.");
        var kind = v[4] switch { "Stok" => ProductKind.Stock, "Hizmet" => ProductKind.Service, _ => throw new ArgumentException("Tur: Stok veya Hizmet olmalıdır.") };
        var mode = v[7] switch { "Dahil" => PriceMode.TaxInclusive, "Haric" => PriceMode.TaxExclusive, _ => throw new ArgumentException("FiyatTipi: Dahil veya Haric olmalıdır.") };
        var p = new Product(Guid.NewGuid(), tenantId, v[0], v[1], v[2], v[3], kind);
        var price = Number(v[5], "BirimFiyat"); var tax = Number(v[6], "KdvOrani");
        if (price > 1000000000 || decimal.Round(price, 4) != price) throw new ArgumentException("BirimFiyat: 0–1.000.000.000 ve en fazla dört ondalık olmalıdır.");
        if (tax > 100 || decimal.Round(tax, 2) != tax) throw new ArgumentException("KdvOrani: 0–100 ve en fazla iki ondalık olmalıdır.");
        p.SetSellingPrice(price, tax, mode); p.SetMinimumStockQuantity(v[8].Length == 0 ? null : Number(v[8], "MinimumStok")); if (v.Length > 9) {
            p.SetClassification(v[9], v[10]);
            p.SetActive(v[11] switch { "Evet" => true, "Hayir" => false, _ => throw new ArgumentException("Aktif: Evet veya Hayir olmalıdır.") });
        }
        return p;
    }
    public static Party Party(string[] v, Guid tenantId)
    {
        if (string.IsNullOrWhiteSpace(v[0]) || v[0].Length > 64) throw new ArgumentException("Kod zorunludur ve en fazla 64 karakter olabilir.");
        if (string.IsNullOrWhiteSpace(v[1]) || v[1].Length > 200) throw new ArgumentException("Ad zorunludur ve en fazla 200 karakter olabilir.");
        static bool Role(string text) => text switch { "Evet" => true, "Hayir" => false, _ => throw new ArgumentException("Musteri/Tedarikci: Evet veya Hayir olmalıdır.") };
        return new(Guid.NewGuid(), tenantId, v[0], v[1], Role(v[2]), Role(v[3]), v.Length > 4 ? v[4] : null, v.Length > 5 ? v[5] : null);
    }
}
