# Tedarikçiden para iadesi alma

Blazor’da `http://localhost:5289/receipts` → **Mal girişleri → Detay → Tedarikçiden para iadesi** kullanılabilir; mevcut arayüzde düğme **Para iadesi al** adındadır. Yeni migration gerekmez. İşletme sahibi bu yolu kullanır. **Gelen tutar**, **İade yöntemi** (nakit/banka), **Hesap**, **Paranın geldiği tarih** ve isteğe bağlı referans girilir. **Gelen iadeyi kaydet** düğmesi gerçekleşmiş para girişini kaydeder; banka transferi başlatmaz.

Örnek: 1.200 TL’lik mal girişi tamamen ödendi; 240 TL ürün iadesi yapıldı. Tedarikçiden 100 TL nakit gelince kasa 100 TL artar ve geri alınacak tutar 140 TL olur. Kalan 140 TL banka hesabına geldiğinde kayıt kapatılır. Ödenmemiş alımda veya ürün iadesi yokken para iadesi kaydedilemez.

## Hesaplama ve hareketler

- İade sonrası alım tutarı = özgün alım toplamı − ürün iadesi toplamı.
- Net ödeme = tedarikçiye ödenen − tedarikçiden geri alınan.
- Kalan borç = `max(0, iade sonrası alım tutarı − net ödeme)`.
- Geri alınacak = `max(0, net ödeme − iade sonrası alım tutarı)`.

Gelen tutar pozitif, en fazla iki ondalıklı ve güncel geri alınacak tutar kadar olabilir. Kısmi ve tam para iadesi desteklenir. Yeni ürün iadesi yapıldığında yalnızca ek geri alınacak tutar oluşur; önceki para iadeleri korunur. Yeni tedarikçi ödemeleri güncel net ödeme ve kalan borcu kullanır.

Seçilen kasa/banka hesabına pozitif, tedarikçinin carisine negatif hareket yazılır. Böylece tedarikçiden alacak azalır. Cari ekstrede **Tedarikçiden para iadesi**, kaynak MG numarası, tarih, yöntem ve referans görünür. Hesap hareketlerinde aynı kayıt TI numarasıyla gösterilir. Stok, stok maliyeti, brüt kâr ve dönem sonucu bu para hareketiyle değişmez; ürün iadesinin maliyet farkı ürün iadesi tarihinde zaten hesaplanmıştır.

Mal girişi detayında ödenen, geri alınan, net ödeme, kalan borç, geri alınacak tutar ve para iadesi geçmişi bulunur. Kayıt numarası `TI-{yıl}-{sıra}` biçimindedir. Kaydeden kullanıcı kimliği, adı ve kayıt zamanı saklanır. Hesap kodu/adı belge üzerinde korunur.

## Hesap, tarih ve erişim

Yalnızca aynı işletmedeki nakit kasa veya banka hesabı seçilebilir; POS/kart yöntemi kabul edilmez. İşlem tarihi kaynak mal girişinin, o mal girişine ait ödeme/ürün iadelerinin ve seçilen hesabın açılış tarihinin öncesinde olamaz. Tarih aralığı 2000–2100’dür. İşletme sahibi erişebilir; çalışan erişemez.

Belge, hesap hareketi, cari hareket ve outbox tek transaction içinde kaydedilir. Diğer stok/ödeme/iade işlemleriyle aynı işletme kilidi kullanılır. Eşzamanlı para iadeleri kalan alacağı aşamaz. Kayıtlar değiştirilemez/silinemez. Composite FK’ler, EF filtreleri ve PostgreSQL FORCE RLS işletme ve hesap bağlantılarını korur. Runtime rolüne yalnızca SELECT/INSERT verilir.

## Bağlantı kesilirse

Sonuç belirsizse alanlar kilitlenir; önceki anahtar ve içerik saklanır. Sayfa yenilense bile Blazor’da **Mal girişleri → Para iadesi için mal girişini aç → Tedarikçiden para iadesi sonucunu kontrol et** ile aynı istek tekrar gönderilebilir. İkinci kayıt veya ikinci para girişi oluşmaz. Önceki kayıt, güncel alacak kontrolünden önce aranır; alacak kapanmış olsa da başarılı kayıt yeniden doğrulanır. Aynı anahtar farklı içerikle gönderilirse çakışma döner.

## API

`GET /api/v1/tenants/{tenantId}/goods-receipts/{receiptId}/refunds`

Mal girişinin tüm ödeme/iade toplamları, `minimumRefundDate` ve `refunds` geçmişi döner. Tarihler belgenin işlem tarihidir. Yanıt `no-store` ile sunulur; başka işletmenin mal girişi veya iade kaydı 404 döndürür.

`POST /api/v1/tenants/{tenantId}/goods-receipts/{receiptId}/refunds`

Oturum cookie’si, `X-CSRF-TOKEN` ve yeni işlem için UUID `Idempotency-Key` gerekir:

```json
{
  "amount": 100,
  "method": "Bank",
  "accountId": "banka-hesabi-uuid",
  "operationDate": "2026-10-20",
  "reference": "Tedarikçi geri ödemesi"
}
```

`method` yalnızca `Cash` veya `Bank` olabilir. İlk kayıt 201, aynı isteğin tekrarı 200 döner. Detay: `GET .../refunds/{id}`. Kalan alacak aşılırsa 409 / `supplier_refund_exceeds_due`; hesap yoksa 400 / `account_required`; farklı içerikle anahtar tekrarı 409; diğer doğrulama hataları 400 döner. Bilinmeyen alanlar reddedilir.

Mal girişi liste/detay, tedarikçi ödeme listesi ve para iadesi listesi `refundedAmount` ve `netPaidAmount` alanlarını içerir. `remainingAmount` ve `refundDueAmount` net ödemeye göre hesaplanır. Tedarikçi bakiyeleri ve cari ekstre gelen parayı dikkate alır; satış/kârlılık raporuna ek gelir yazılmaz.

## Veritabanı ve doğrulama

`AddSupplierRefunds` migration’ı iki tabloyu, cari/hesap bağlantılarını ve izolasyon kurallarını ekler; mevcut veriler korunur. Yerel uygulama: `python3 scripts/dev-db.py migrate`.

`python3 scripts/dev-db.py test --filter SupplierRefundTests`: kısmi/tam iade, kapalı alacakta güvenli tekrar, fazla tutar, yeni ürün iadesi, nakit/banka girişleri, stok/kârın korunması, kaynak tarihler, yanlış/başka işletmeye ait hesap, eşzamanlı işlemler, outbox hatasında geri alma, RLS, değiştirilemezlik, composite FK ve API sözleşmesi.

Chrome testi masaüstü/telefon, fazla tutar kontrolü, kayıp yanıt sonrası yenileme ve tekrar, nakit + banka ile tamamlama, kaydeden kullanıcı, metin güvenliği, cari ekstre ve hesap hareketlerini kontrol eder. Testler ayrı geçici veritabanı kullanır.
