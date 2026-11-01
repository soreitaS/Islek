# Tedarikçiye ürün iadesi

Blazor’da da `http://localhost:5289/receipts` → **Mal girişleri → Detay → Tedarikçiye iade** kullanılabilir. Özgün satırlar, kalan iade miktarları, mevcut stok ve son stok tarihleri güncel API'den okunur. Aynı ürünün farklı satırları toplam stokla birlikte kontrol edilir. Kayıp yanıtta **Alış iadesi sonucunu kontrol et** aynı UUID/gövdeyle devam eder. Yeni migration gerekmez; yalnız işletme sahibine açıktır. Tedarikçiden para iadesi de belge detayından Blazor içinde kaydedilir.

İşletme sahibi **Mal girişleri → Detay → Tedarikçiye iade** yolunu kullanır. Kaynak mal girişinin satırlarından gönderilecek miktarları, iade tarihini ve nedenini girip **Alış iadesini kaydet** düğmesine basın. Seçilmeyen satırlar sıfır kalır. Detay ekranında iade geçmişi, iade sonrası alım tutarı, kalan borç ve tedarikçiden geri alınacak tutar görünür.

Örnek: 10 adet ürün 120 TL KDV dahil birim fiyatla alındı. 2 adet iade edilince stok 2 azalır, tedarikçiye borç 240 TL azalır. Alımın tamamı önceden ödenmişse 240 TL geri alınacak tutar oluşur. Bu kayıt kasa veya bankaya para girişi yapmaz; [tedarikçiden para iadesi](tedarikciden-para-iadesi.md) ayrı kaydedilir. Bu kayıt resmî iade faturası düzenlemez.

## Kurallar

- Kaynak mal girişi ve seçilen satırlar aynı işletmede olmalıdır. Aktif Owner üyeliği zorunludur; çalışan erişemez.
- Miktar pozitif, en fazla dört ondalıklı ve kaynak satırın henüz iade edilmeyen miktarı kadar olabilir. Aynı satır bir istekte iki kez seçilemez; 1–100 satır gönderilir.
- Aynı ürün farklı alış satırlarında bulunabilir. İade sınırı satır bazında, stok kontrolü ürünün toplamı üzerinden uygulanır. Yetersiz stokla iade kaydedilmez.
- Tarih kaynak mal girişinden veya seçilen ürünlerin son stok işleminden önce olamaz. Aralık 2000–2100’dür. İade sonrası stok sayımının asgari tarihine bu iade de dahil olur.
- Borç azalması güncel kart fiyatından değil, mal girişinde saklanan net ve KDV tutarlarından hesaplanır. Kısmi iadeler birikimli oranla kuruşa yuvarlanır; son iade kalan kuruşları tam olarak ters çevirir.
- Stoktan çıkan değer mevcut hareketli ortalama maliyetle hesaplanır. Son miktar çıkarken kalan stok değerinin tamamı tüketilir; miktar sıfırken artık değer kalmaz. Satışların geçmiş maliyeti değiştirilmez.
- KDV hariç iade tutarı ile çıkan stok maliyetinin farkı, iade tarihinde **Dönem özeti → Alış iadesi maliyet farkı** olarak dönem sonucuna eklenir. Negatif fark sonucu azaltır. Satış/brüt kâr raporu satış esaslı kalır.
- İade sonrası alım tutarı = özgün toplam − ürün iadesi toplamı. Net ödeme = ödenen − tedarikçiden geri alınan. Kalan borç = max(0, iade sonrası alım tutarı − net ödeme). Geri alınacak = max(0, net ödeme − iade sonrası alım tutarı). Yeni tedarikçi ödemesi güncel kalan borcu aşamaz.
- Cari hareket pozitiftir: tedarikçiye borcu azaltır veya tedarikçiden alacak oluşturur. Cari ekstrede **Alış iadesi**, kaynak MG numarası ve iade nedeni; stok hareketlerinde AI numarası ve çıkan miktar görünür.

İade belgesi, stok hareketleri, cari hareket ve outbox tek transaction içinde kesinleşir. Tüm stok/ödeme işlemleriyle aynı işletme kilidi kullanılır. Belge ve hareketler değiştirilemez/silinemez; EF filtreleri, composite foreign key’ler ve FORCE RLS işletme sınırlarını korur. Runtime rolü yeni tablolarda yalnızca SELECT/INSERT yetkilidir.

## Bağlantı kesilirse

İstek sonucu belirsizse alanlar kilitlenir. Sayfayı yenileseniz de **Mal girişleri → Alış iadesi sonucunu kontrol et** ile aynı anahtar ve içerik tekrar gönderilir. Kayıt ikinci kez oluşmaz. Önceki kayıt kontrolü stok ve kalan miktar kontrollerinden önce yapılır; stok artık sıfır olsa da başarılı işlem yeniden doğrulanabilir. Aynı anahtar farklı içerikle kullanılırsa çakışma döner.

## API

`GET /api/v1/tenants/{tenantId}/goods-receipts/{receiptId}/returns`

`returns` iade geçmişini; `returnableLines` satır kimliği, iade edilen/kalan miktar, mevcut stok ve son stok tarihini döndürür. Kaynak mal girişi yanıtının `lines[].id` alanı iade için kullanılır. Başka işletmenin belgesi 404 döndürür. Yanıtlar `no-store` ile sunulur.

`POST /api/v1/tenants/{tenantId}/goods-receipts/{receiptId}/returns`

Oturum cookie’si, `X-CSRF-TOKEN` ve yeni işlem için UUID `Idempotency-Key` başlığı gerekir:

```json
{
  "operationDate": "2026-10-20",
  "reason": "Kusurlu ürünler",
  "lines": [{ "receiptLineId": "kaynak-satir-uuid", "quantity": 2 }]
}
```

İlk gönderim 201, aynı isteğin tekrarı 200 döner. Detay: `GET .../returns/{id}`. Kalan iade miktarı aşılırsa 409 / `purchase_return_exceeds_quantity`, stok yetersizse 409 / `insufficient_stock`. Tutar/fiyat gönderilmez; bilinmeyen alanlar reddedilir.

Belge numarası `AI-{yıl}-{sıra}` biçimindedir. İşlem tarihi, kaydeden kullanıcı kimliği/adı ve kayıt zamanı saklanır. Mal girişi, ödeme listesi ve detay sözleşmelerine `returnedAmount`, `adjustedTotalAmount`, `refundDueAmount` eklenmiştir; `remainingAmount` iadeyi dikkate alır. Dönemsel kârlılık yanıtına `purchaseReturnAdjustment` eklenmiştir.

## Doğrulama ve veritabanı

`AddPurchaseReturns` migration’ı üç iade tablosunu ve stok/cari bağlantılarını ekler; mevcut kayıtlar korunur. Yerel güncelleme: `python3 scripts/dev-db.py migrate`.

`python3 scripts/dev-db.py test --filter PurchaseReturnTests`: kısmi/tam iade, kuruş kalanı, özgün fiyat, ortalama maliyet farkının dönem sonucu, mevcut stok sınırı, yinelenen ürün satırları, tarihler, eşzamanlı satış/iade/ödeme, güvenli tekrar, outbox hatasında geri alma, RLS, değiştirilemezlik, FK ve API yetkileri.

Chrome testi masaüstü/telefon formunu, kayıp yanıt sonrası yenileme ve güvenli tekrarı, tam iadeyi, nakit bakiyesinin korunmasını, stok hareketlerini ve cari ekstreyi doğrular. Testler geçici veritabanı kullanır.
