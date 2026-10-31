# Cari ekstre

İşletme sahibi **Cariler → Detay → Cari ekstre** yolundan seçilen carinin satış, tahsilat, satış iadesi, para iadesi, mal girişi ve tedarikçi ödeme hareketlerini tek listede görebilir. Çalışanların ekstre erişimi yoktur. Ekstre veriyi okur; ödeme, mahsup veya stok hareketi oluşturmaz.

Blazor arayüzünde de `http://localhost:5289/ui/parties` üzerinden **Detay → Cari ekstre** açılır. Cari devir kaydı ve toplu tahsilat da Blazor’a taşındı.

Rider’da uygulama çalışıyorsa **Stop → Run** yapın. Ekstre mevcut hareketleri okur. Satış iadeleri için `AddSaleReturns`, `AddSaleRefunds` ve `AddSupplierPayments` migration’ları uygulanmış olmalıdır.

## Kullanım ve bakiyeler

- Başlangıç/bitiş tarihini seçip **Göster** düğmesine basın. İki sınır da dahildir. Birini boş bırakabilirsiniz; **Tüm tarihler** filtreyi temizler.
- Dönem başı bakiyesi başlangıç tarihinden önceki tüm hareketlerin toplamıdır. Dönem sonu = dönem başı + dönem borç − dönem alacak.
- Satış, müşteriye para iadesi ve tedarikçi ödemesi **borç (+)**, müşteriden tahsilat **alacak (-)**, satış iadesi ve tedarikçiden mal girişi **alacak (-)** sütununa yazılır. Tutarlar TRY ve KDV dahil belge toplamlarıdır.
- **Pozitif net bakiye** cariden alacağınız, **negatif net bakiye** cariye borcunuzdur. Sıfır bakiye kapalıdır.
- Tarih aralığında hareket bulunmasa da devreden bakiye korunur. Tamamen hareketsiz caride tüm tutarlar sıfırdır.
- Liste eskiden yeniye işlem tarihi, aynı gündeki devirler önce, ardından UTC kayıt zamanı ve hareket UUID’siyle sıralanır. Geçmiş tarihli bir belge sonradan girilmişse işlem tarihine göre yerine yerleşir. Stok maliyetinin kayıt sırası politikası değişmez.
- Sayfalar 50 hareket gösterir. **Önceki/Sonraki** ile devam edilir. Dönem toplamları tüm dönemi kapsar; sonraki sayfaya önceki hareketlerden oluşan bakiye devredilir. İlk 100 hareketle kesilmez.

Örnek: yalnızca müşteri olan cariye **240 TL satış**, ardından **100 TL tahsilat** → satır bakiyeleri **240 → 140 TL**. Sadece tahsilat gününü seçerseniz dönem başı **240**, alacak **100**, dönem sonu **140** görünür.

Aynı cari hem müşteri hem tedarikçi ise iki tarafın hareketleri birlikte net gösterilir. Örneğin **1.200 TL mal girişi + 240 TL satış − 100 TL tahsilat**, net **−1.060 TL** (cariye borcunuz) olur. Cari detayında satışlardan kalan 140 TL ile alışlardan borcunuz 1.200 TL ayrı kalır; otomatik mahsup yapılmaz.

Belge numarası, işlem türü, açıklama ve tahsilatta bağlı satış numarası/ödeme yöntemi, tedarikçi ödemesinde bağlı mal girişi numarası/ödeme yöntemi gösterilir. Alış/satış satır maliyetleri ekstre sözleşmesinde yoktur. Telefonda geniş hareket tablosu kendi alanında yatay kaydırılabilir.

## HTTP sözleşmesi

`GET /api/v1/tenants/{tenantId}/parties/{id}/statement`

Aktif Owner üyeliği ve oturum gerekir. GET veri değiştirmediği için CSRF veya idempotency anahtarı gerektirmez. Yanıt önbelleğe alınmaz.

| Parametre | Açıklama |
| --- | --- |
| `from` | İsteğe bağlı başlangıç, `YYYY-MM-DD` |
| `to` | İsteğe bağlı bitiş, `YYYY-MM-DD` |
| `offset` | Atlanacak dönem hareketi, en az 0; varsayılan 0 |
| `limit` | Sayfa boyutu 1–100; varsayılan 50 |

Yanıt alanları:

- Cari `partyId`, `code`, `name`, `currencyCode: TRY`; seçilen `from`, `to`.
- `openingBalance`, `debitTotal`, `creditTotal`, `closingBalance`: tüm seçilen dönem için hesaplanır.
- `pageOpeningBalance`: dönem başı + bu sayfadan önceki dönem hareketleri.
- `totalCount`, `offset`, `limit`, `hasMore`, `entries`.
- Her satırda `movementId`, `documentId`, `documentNumber`, `type` (`Sale`, `Payment`, `GoodsReceipt`, `SaleReturn`, `SaleRefund`, `SupplierPayment`, `PurchaseReturn`, `SupplierRefund`, `OpeningBalance`, `CustomerCollection`), `operationDate`, `recordedAtUtc`, `reference`, `relatedSaleNumber`, `relatedReceiptNumber`, `paymentMethod`, işaretli `amount`, pozitif `debit`/`credit` ve kümülatif `balance`.

Önceki sayfa dahil son satır bakiyesiyle devam edilir. Offset toplam hareketi geçerse satırlar boş, `pageOpeningBalance` dönem sonuna eşittir. Tarih aralığı ters veya sayfalama/tarih biçimi geçersizse 400; girişsiz 401, yetkisiz 403, mevcut işletmede olmayan cari 404 döner. Boş ama mevcut cari 200 döner.

Tek yanıtın tüm sorguları aynı RepeatableRead transaction içindedir. Farklı sayfa istekleri canlı veriyi okur; arada yeni veya geçmiş tarihli hareket eklenirse sonuçlar güncellenebilir. Ekstre bu aşamada sabitlenmiş/paylaşılabilir belge, PDF veya dışa aktarım oluşturmaz.

## Doğrulama

```sh
python3 scripts/dev-db.py test
.local/browser-venv/bin/python scripts/browser/smoke-ui.py
```

Gerçek PostgreSQL testleri pozitif/negatif net bakiye, işlem/kayıt tarihi ayrımı, tarih sınırları, boş dönem devri, 100’den fazla hareket, aynı zaman damgasında kararlı sayfalama, RLS/üyelik/rol sınırları ve maliyet/anahtar gizliliğini kapsar. Chrome testi masaüstü/telefon ekstre, tarih filtresi, boş dönem ve geçersiz tarih aralığını doğrular.

## Cari devir

[Devir bakiyesi](cari-devir-bakiyesi.md) ve gerekçeli düzeltmeleri ekstrede Cari devir / düzeltme türünde gösterilir. Düzeltme yalnız farkı yazar; başlangıç tarihinden önceki devirler dönem başı bakiyesine katılır. Müşteri/tedarikçi devirleri ayrı tutulur; birleşik ekstre neti otomatik mahsup değildir.

## Toplu tahsilat

[Toplu tahsilat](toplu-tahsilat.md), bir ödemeyi müşteri satışlarına ve devir kalemine dağıtır. Cari ekstre ve hesapta toplam bir kez görünür; satış tahsilat geçmişinde yalnız o satışa ayrılan pay yer alır.
