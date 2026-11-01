# Müşteriye son satış fiyatı ve geçmiş satıştan yeni sepet

Blazor arayüzünde de `http://localhost:5289/sales` üzerinden kullanılır. Son fiyat ürün satırının altında, tekrar sepet **Detay → Bu satıştan yeni sepet** yolundadır. Ortak API ve tarayıcı sepet alanı kullanılır; yeni migration gerekmez. Blazor testi: `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --blazor-only`.

## Son satış fiyatını görme

**Satışlar → Yeni satış** ekranında kayıtlı müşteriyi ve ürünü seçin. Ürün satırının altında **Bu müşteriye son satış** bölümü açılır. Tarih, satış numarası, miktar, birim fiyat, KDV oranı/türü, varsa satır iskontosu ve iskonto sonrası birim değerler gösterilir. Barkodla eklenen ürünlerde de aynı bilgi alınır.

- İşletme sahibi işletmenin satış geçmişini görür. Kasiyer yalnız kendi oluşturduğu satışlardan fiyat görür; başka kasiyerin veya sahibin fiyat geçmişi açılmaz.
- Genel Müşteri kartında kişiye özel geçmiş gösterilmez. Başka müşterinin fiyatı varsayılmaz.
- Son kayıt, İstanbul saatine göre bugüne kadar olan satışlar içinde **işlem tarihi → kayıt zamanı → satış kimliği → satır sırası** azalan düzende seçilir. Geçmiş tarihli bir belgenin bugün girilmesi, daha yeni işlem tarihli fiyatı geçersiz kılmaz.
- Tamamen iade edilmiş satır elenir. Kısmi iadede satırın orijinal satış fiyatı gösterilir. Aynı üründen bir belgede birden fazla satır varsa son satır sırası esas alınır.
- Önceki fiyat bulunamazsa açıkça belirtilir; mevcut satış fiyatı kendiliğinden değiştirilmez.

**Son fiyatı kullan** veya **İskonto sonrası son fiyatı kullan** düğmesi, fiyat değiştirme yetkisi olan kullanıcıya açıktır. Seçildiğinde önceki satışın iskonto sonrası birim fiyatı, KDV oranı ve fiyat türü uygulanır; satırın mevcut iskontosu temizlenir. Eski iskonto ikinci kez uygulanmaz. Önceki iskonto gerekçesi taşınmaz.

İskonto sonrası birim, kesinleşmiş satır tutarının orijinal miktara bölünmesiyle hesaplanır. KDV hariç/dahil birim değerler ayrı gösterilir ve dört ondalığa yuvarlanır. Yaklaşık değerlerde yeni satırın toplamını kontrol edin; farklı miktarda kuruş farkı olabilir. Pozitif birim dört ondalıkta sıfıra yuvarlanıyorsa otomatik uygulama kapatılır; fiyat elle belirlenmelidir. Gerçekte bedelsiz satırın sıfır fiyatı ayrıca tanınır.

Son fiyat bir geçmiş kaydıdır; güncel fiyat önerisi değildir. Ürün seçildiğinde varsayılan fiyat güncel kart fiyatıdır. Müşteri değişikliği, geç gelen geçmiş fiyat yanıtı veya barkod sorgusu elle girilmiş fiyatın üzerine kendiliğinden geçmiş fiyat yazmaz. Satış kaydındaki fiyat/iskonto yetki kontrolleri sunucuda uygulanmaya devam eder.

## Eski satıştan yeni sepet

**Satışlar → satış detayı → Bu satıştan yeni sepet** düğmesini kullanın.

Yeni sepet:

- Kaynak müşteriyi ve tüm orijinal ürün miktarlarını alır. İade edilmiş miktarlar kaynak satırdan çıkarılmaz; bu, yeni bir sipariş taslağıdır.
- Güncel ürün adı, fiyat, KDV ve fiyat türüyle açılır. Eski ödeme yöntemi/hesabı, tahsilatlar, karma ödeme satırları, vade, referans, iskonto ve iskonto gerekçeleri taşınmaz.
- İşlem tarihini bugüne ayarlar. Kayıtlı müşteride izin varsa veresiye, yoksa peşin açılır. Genel Müşteri peşin açılır ve tahsilat hesabı yeniden seçilir.
- Yeni bir taslak ve işlem UUID’si kullanır. Kaynak satışı değiştirmez veya kendiliğinden yeni satış/tahsilat oluşturmaz. Finansal kayıt için ayrıca **Satışı kaydet** gerekir.
- Önceki sepeti korur. Depolama veya sekmeler arası çakışma nedeniyle önceki sepet güvenle korunamıyorsa yeni sepet açılmaz. En fazla 20 sepet sınırı devam eder.

Arşivde/bulunamayan ürünler sessizce atılmaz. Stok, aynı ürünün birden fazla satırındaki toplam miktarla kontrol edilir; yetersiz stok veya arşiv uyarısı giderilmeden kayıt yapılamaz. Satır kaldırılabilir veya başka ürün seçilebilir. Kaydetme anında sunucu da güncel stok ve izinleri doğrular.

Tekrar sepeti de [sepet taslağı](sepet-taslagi.md) olarak tarayıcıda kullanıcı ve işletmeye özel saklanır. Yenileme/geri açmada güncel kartlar yeniden kontrol edilir. Önceki satış isteğinin sonucu belirsizken yeni tekrar sepeti başlatılmaz; önce bekleyen satışın sonucu kontrol edilir.

## API ve güvenlik

Kök: `/api/v1/tenants/{tenantId}/sales`. İki uç da oturum ve `SalesAccess` yetkisi gerektirir; veri değiştirmez.

| İstek | Yanıt |
| --- | --- |
| `GET /last-customer-price?customerId=...&productId=...` | Müşteri/ürün, `asOfDate`, varsa `lastSale` |
| `GET /{saleId}/repeat-template` | Kaynak belge bilgisi, müşteri, orijinal miktarlar ve güncel ürün/stok bilgileri |

Fiyat yanıtındaki `unitPrice` orijinal giriş fiyatıdır; `effectiveUnitPrice` iskonto sonrası ve orijinal KDV giriş türündeki birimdir. `netUnitPrice` ve `grossUnitPrice` karşılaştırma içindir. `canApplyEffectiveUnitPrice`, pozitif değerin sıfıra yuvarlanma sınırını; `isApproximate` birim yuvarlamasını belirtir. Hiç satış yoksa `lastSale: null` döner. Geçersiz müşteri türü/Genel Müşteri `400`, olmayan/başka işletmenin müşteri veya ürünü `404` döner.

Tekrar şablonunda orijinal miktarlar ve güncel ürünler bulunur. Maliyet, kâr, talep hash’i, iç referans, iskonto gerekçesi, eski vade ve hesap/tahsilat bilgileri gönderilmez. Kaynak satışın kendisini görme yetkisi yoksa `404`; Employee veya kaldırılmış üyelik `403` alır. Kasiyer fiyat değiştirme izni olmadan geçmişi okuyabilir ve güncel fiyatla kendi satışından yeni sepet açabilir; geçmiş fiyatı uygulayamaz.

Okumalar tenant filtreleri ve RLS altında tutarlı veritabanı görüntüsü kullanır. Fiyat isteklerinde müşteri/ürün/oturum/işletme ve istek sırası kontrol edilir; geç gelen sonuç başka satır veya müşteriye uygulanmaz. Yanıtlar önbelleğe alınmaz. Taslak oluşturma da sunucuda mali belge veya hareket yazmaz.

Bu özellik şema değişikliği ve yeni migration gerektirmez. API yeniden başlatılmalıdır. Doğrulama: `python3 scripts/dev-db.py test`; arayüz: `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --blazor-only`.

Sıradaki adım **güncel alış maliyeti ve hedef marja göre fiyat kontrolü/önerisi**dir. Geçmiş satışın dondurulmuş maliyeti bu hesapla değiştirilmez.
