# Kritik stok seviyesi ve stok uyarıları

31 Ekim 2026: Blazor `/ui/` ürünler ekranında da **Tüm uyarılar**, **Azalan stoklar** ve **Stoğu tükenenler** vardır. Uyarılar ilk kart sayfasıyla sınırlı değildir; sunucudan tüm aktif ürünler için okunur ve sayfalanır. [Blazor dönüşümü](blazor-donusumu.md).

Ürün oluştururken **Minimum stok seviyesi (isteğe bağlı)** alanını doldurun veya mevcut üründe **Ürünler → Detay → Kritik stok seviyesi** açın. Seviyeyi yalnızca işletme sahibi değiştirebilir. Çalışanlar minimum seviyeyi, stok durumunu ve uyarıları okuyabilir.

Yeni kurulumda `python3 scripts/dev-db.py migrate`, mevcut yerel uygulamada **Rider → Stop → Run** ve tarayıcı yenileme kullanılır. `AddMinimumStock`, ürünlere nullable `minimum_stock_quantity` alanı ekler; eski ürünlerin minimum seviyesi başlangıçta boş kalır.

## Kurallar

- **Stok tükendi:** mevcut stok sıfır veya altındadır. Minimum tanımlanmasa da gösterilir.
- **Stok azalıyor:** stok pozitiftir ve tanımlanan minimumun altındadır.
- **Stok yeterli:** stok pozitiftir ve minimuma eşit/üstündedir veya minimum tanımlanmamıştır.
- Minimum 0–1.000.000 arasında, en fazla dört ondalıklı olabilir; ürünün kendi biriminde yorumlanır. Boş bırakmak azalma uyarısını kapatır. Sıfır seviyesi de pozitif miktarlarda azalma uyarısı üretmez; tükenen stok uyarısı devam eder.
- Hizmet kartlarına minimum tanımlanamaz, hizmetler uyarılara dahil edilmez. Uyarı sorgusu yalnız aktif stok ürünlerini kapsar.

Örnek: minimum **5**, stok **3** → **Stok azalıyor**. Stok **5** olduğunda **Stok yeterli**; stok **0** olduğunda **Stok tükendi** olur.

Seviye değiştirmek stok hareketi, maliyet değişimi veya cari borç oluşturmaz. Stok miktarı alış, satış, iade ve sayım hareketlerinden türetilir. Uyarı için ayrı bir değişken stok veya kalıcı bildirim kaydı tutulmaz.

## Ekranlar

- Ürün listesinde stok miktarının yanında **Stok azalıyor / Stok tükendi** etiketi yer alır. Ürün detayında minimum ve güncel stok durumu görünür. Hizmette seviye düzenleme düğmesi yoktur.
- Ürünler ekranındaki **Azalan stoklar** ve **Stoğu tükenenler** düğmeleri ilgili grubu açar.
- Genel bakıştaki **Azalan stoklar** bölümü azalan ve tükenen ürün sayılarını, ilk 5 uyarıyı ve **Tüm uyarılar** bağlantısını gösterir.
- Uyarı listesi tüm aktif stok ürünlerini kapsar; ürün kartlarının ilk 100 kayıt sınırına bağlı değildir. 50 kayıtlık sayfalarla devam edilir. Önce tükenenler, ardından azalanlar; her grup ürün kodu ve kimliğine göre sıralanır.
- Uyarıdan **Detay** ile ilk 100 kartın dışındaki ürün de açılabilir; yetkili kullanıcı minimumunu değiştirebilir, stok hareketlerini görebilir veya sayım yapabilir.
- Mevcut sekmede satış, alış, iade, sayım ve minimum değişikliği sonrası veriler yeniden alınır. Başka oturumdaki değişiklikler ekranı yenileyince görülür. Bu özellik e-posta/SMS/push bildirimi veya otomatik sipariş oluşturmaz.

İki kullanıcı minimum seviyeyi aynı anda değiştirirse eski ürün sürümünden gelen kayıt 409 ile reddedilir. Arayüz güncel seviyeyi yeniden açar; kullanıcı kontrol edip tekrar kaydeder. Stok hareketleri ürün kartının minimumunu değiştirmez.

## HTTP sözleşmesi

Ürün oluşturma gövdesine isteğe bağlı `minimumStockQuantity` eklenmiştir. Ürün liste/detay/oluşturma yanıtları bu alanı ve `stockStatus` (`Healthy`, `Low`, `OutOfStock`; hizmette null) içerir.

`PUT /api/v1/tenants/{tenantId}/products/{id}/stock-threshold` aktif Owner üyeliği, oturum ve güncel `X-CSRF-TOKEN` ister:

```json
{ "minimumStockQuantity": 5, "version": 12345 }
```

`version` güncel ürün yanıtından alınmalıdır. `minimumStockQuantity` alanı zorunlu olarak gönderilir; açıkça null gönderilerek temizlenebilir. Eksik/geçersiz alan veya hizmet kartı 400, bulunamayan/yabancı ürün 404, eski ürün sürümü 409 ve `code: "product_changed"` döner. Başarı 200 ile güncel ürün yanıtıdır. Çalışan 403 alır. Konfigürasyon kaydıdır; Idempotency-Key kullanılmaz.

`GET /api/v1/tenants/{tenantId}/products/stock-alerts?filter=All&offset=0&limit=50` aktif işletme üyeliği gerektirir:

| Parametre | Değer |
| --- | --- |
| `filter` | `All`, `Low` veya `OutOfStock`; varsayılan `All` |
| `offset` | Negatif olmayan başlangıç; varsayılan 0 |
| `limit` | 1–100; varsayılan 50 |

Yanıt `filter`, işletme genelindeki `lowCount`/`outOfStockCount`, seçilen gruba ait `totalCount`, `offset`, `limit`, `hasMore`, `entries` içerir. Her satır `productId`, `sku`, `name`, `unit`, `stockQuantity`, `minimumStockQuantity`, `status`, `replenishmentQuantity` taşır. Son alan minimuma ulaşmak için gereken miktardır; minimum yoksa null, minimum 0 ise sıfır olabilir. Sipariş veya satın alma önerisi otomatik uygulanmaz.

Geçersiz filtre/sayfalama 400, girişsiz istek 401, aktif üyeliği olmayan kullanıcı 403 alır. Çalışan okuyabilir. Yanıt fiyat, maliyet, cari veya ödeme bilgisi taşımaz; önbelleğe alınmaz.

## Veri güvenilirliği ve doğrulama

Minimum alanı ürünün mevcut tenant RLS, EF yazma koruması ve `xmin` eşzamanlılık kontrolü altında güncellenir. Veritabanı check kısıtı negatif/aşırı minimumu ve hizmet kartındaki minimumu reddeder. Mevcut runtime ürün UPDATE yetkisi kullanılır; yeni tablo/rol yetkisi gerekmez.

Uyarılar stok hareketlerinin toplamından sorgulanır. Genel sayılar, filtrelenmiş toplam ve sayfa PostgreSQL Repeatable Read snapshot’ında hesaplanır. EF filtreleri ve RLS tüm kaynaklarda uygulanır.

Domain/PostgreSQL/API testleri minimum hassasiyeti, eşik eşitliği, kapatma/sıfır, tükenen stok, hizmet/pasif kart, alış/satış/iade/sayım sonrası durum, stok/cari hareketlerinin korunması, 100’den fazla üründe tam kapsam ve kararlı sayfalama, eşzamanlı ayar, CSRF/Owner/çalışan/tenant sınırlarını kapsar. Chrome testi masaüstü/telefon, minimum ayarlama/temizleme, eski sürümün reddi, ürün etiketleri, durum filtresi ve genel bakış bölümünü doğrular.
