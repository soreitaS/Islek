# Tedarikçiye ödeme kaydı

Blazor’da da `http://localhost:5289/receipts` → **Mal girişleri → Detay → Ödeme yap** kullanılabilir. Güncel kalan borç ve tüm hesap sayfaları yüklenir; nakit için kasa, banka/kart için banka hesabı seçilir. Başarıda belge, liste ve ödeme geçmişi yenilenir. Kayıp yanıtta **Tedarikçi ödemesi sonucunu kontrol et** aynı UUID/gövdeyle devam eder. Yeni migration gerekmez; yalnız işletme sahibine açıktır.

İşletme sahibi **Mal girişleri → Detay → Ödeme yap** yolundan tedarikçiye yaptığı ödemeyi kaydeder. Ödeme ilgili mal girişinin borcunu azaltır; stok miktarı ve maliyeti değişmez. Banka transferi veya kart çekimi başlatılmaz.

Yeni kurulumda `python3 scripts/dev-db.py migrate` çalıştırılır. Rider’da **İşlek API → Run**, uygulama açıksa **Stop → Run** kullanılır.

## Deneme

1. 10 adet × 100 TL + %20 KDV mal girişi kaydedin. Tedarikçi borcu **1.200 TL**, stok **10** olur.
2. **Mal girişleri → Detay → Ödeme yap** açın. **500 TL**, nakit/kart/banka, ödeme tarihi ve isteğe bağlı açıklama girin.
3. **Ödemeyi kaydet** sonrası **Tedarikçiye ödenen: 500 TL**, **Tedarikçiye kalan borç: 700 TL** görünür. Stok 10 kalır.
4. Kalan 700 TL’yi kaydedince borç sıfırlanır; normal ödeme düğmesi gizlenir, geçmiş korunur.
5. **Cariler → Detay** alışlardan kalan borcu gösterir. **Cari ekstre** içinde ödeme, bağlı mal girişi numarası ve yöntem görünür.

Ödemeler belgeye bağlıdır. Aynı tedarikçinin başka mal girişindeki borcu bu ödemenin sınırını artırmaz. Aynı cari hem müşteri hem tedarikçi ise müşteri alacağı değişmez; alış borcu ve müşteri alacağı otomatik mahsup edilmez. Ekstre bunların işaretli net toplamını gösterir.

## Kurallar ve API

`/api/v1/tenants/{tenantId}/goods-receipts/{receiptId}/payments` aktif **Owner** üyeliği gerektirir. Çalışan erişemez.

- `GET`: `{ receiptId, totalAmount, paidAmount, remainingAmount, payments }`. Geçmiş yeniden eskiye işlem tarihi/kayıt zamanıyla sıralıdır; tüm yanıt aynı PostgreSQL snapshot’ından okunur.
- `GET /{id}`: yalnızca o mal girişinin ödeme belgesi; yoksa 404.
- `POST`: oturum cookie’si, güncel `X-CSRF-TOKEN` ve UUID `Idempotency-Key` ister.

```json
{
  "accountId": "11111111-1111-1111-1111-111111111111",
  "amount": 500,
  "method": "Bank",
  "operationDate": "2026-10-19",
  "reference": "İlk ödeme"
}
```

Tutar pozitif, en fazla iki ondalıklı ve ilgili mal girişinin kalan borcu kadar olmalıdır. Yöntem `Cash`, `Card` veya `Bank`; tarih mal girişi tarihinden önce ve 2100 yılından sonra olamaz. Açıklama en fazla 200 karakterdir. Tedarikçi ve mal girişi bilgileri sunucudaki özgün belgeden alınır; gövdede gönderilemez.

Yeni kayıt 201 ve Location döndürür. Aynı anahtar/içerik borç tamamen kapansa bile 200 ile aynı ödeme belgesini döndürür. Aynı anahtar farklı içerikle 409; fazla ödeme 409 ve `code: "supplier_payment_exceeds_remaining"`; geçersiz tutar/tarih/yöntem 400; yabancı veya bulunamayan mal girişi 404 döner. Girişsiz istek 401, çalışan 403 alır.

Mal girişi liste/detay ve oluşturma yanıtları `paidAmount` ve `remainingAmount` içerir. Özgün mal girişi anahtarının tekrarı stok/borç yaratmaz; aynı belgenin güncel ödeme özetini döndürür. `remainingAmount = totalAmount - paidAmount`. `/goods-receipts/supplier-balances`, mal girişi ve tedarikçi ödeme hareketlerinin işaretli toplamının tersidir. Müşteri bakiyesi sorgusuna tedarikçi ödemesi katılmaz.

## Güvenilirlik ve kapsam

Ödeme, pozitif cari hareketi ve `SupplierPaymentRecorded.v1` outbox olayı tek PostgreSQL transaction’ında oluşur. `TO-yıl-sıra` numarası, tutar, yöntem, özgün mal girişi/tedarikçi adı, işlem tarihi, UTC kayıt zamanı ve kullanıcı izi saklanır. Outbox dağıtıcısı henüz yoktur. Kesinleşmiş ödeme düzenlenemez/silinemez. Ödeme ters kaydı, avans, birden fazla belgeye ödeme dağıtımı ve kasa/banka hesabı seçimi sonraki kapsamdır.

Satış/alış/tahsilat/iade ile ortak işletme transaction kilidi kullanılır. Eşzamanlı ödemeler kalan borcu aşamaz; aynı anahtar iki hareket oluşturmaz. `supplier_payments` ve `supplier_payment_outbox` tablolarında EF işletme filtresi ve zorunlu RLS vardır; runtime rolü yalnızca SELECT/INSERT yapar. Bileşik FK’ler işletme/mal girişi/tedarikçi ve kullanıcı üyeliğini korur. Eski kayıtlar migration sırasında korunur.

Belirsiz yanıtta arayüz anahtar/gövde/mal girişi bilgisini kullanıcı ve işletmeye bağlı sessionStorage’da saklar. Yenileme sonrası, borç kapansa bile **Tedarikçi ödemesi sonucunu kontrol et** önceki komutu güvenle tekrarlar. İşlem öncesi CSRF hatası önceki belirsiz komutun anahtarını silmez. Fazla ödeme reddinde güncel kalan borç alınır ve tutar düzeltilebilir. Otomatik tekrar yapılmaz.

Gerçek PostgreSQL/API testleri kısmi/tam ödeme, fazla ödeme, eşzamanlılık, idempotency, outbox hatasında rollback, stok sabitliği, mal girişleri arasında sınır, müşteri borcunun korunması, tarih/hassasiyet, cari ekstre, RLS/Owner/CSRF sınırlarını kapsar. Chrome testi masaüstü/telefon formu, cari borç/ekstre ve kayıp yanıt/yenileme/işlem öncesi hata sonrası güvenli tekrarı doğrular.

Yeni kayıtlarda `accountId` zorunludur. Ödeme yöntemine uygun kasa/banka/POS hesabı seçilir; hesap hareketi ve cari belge aynı işlemde kaydedilir. [Hesap bağlantısı ve geçiş kuralları](kasa-banka.md).
