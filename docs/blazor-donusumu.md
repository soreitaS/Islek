# Blazor WebAssembly dönüşümü

30 Ekim 2026: ayrı `Islek.Web` projesi eklendi. İlk çalışan geçiş paketi kayıt/giriş/çıkış, aktif işletme seçimi/oluşturma ve ürün listesi/ekleme akışıdır. İkinci paket ürün kartı/fiyat düzenleme, gerekçeli arşivleme/etkinleştirme, değişiklik geçmişi, barkod, minimum stok seviyesi ve tarih filtreli stok hareketlerini ekler. Uygulamanın tamamı henüz taşınmadı.

## Açma ve geliştirme

Rider'da çözümü yeniden yükleyin, paketleri restore edin ve **İşlek.Api** projesinin **blazor** launch profilini seçip Run'a basın. Bu profil API'yi çalıştırıp `http://localhost:5289/ui/` adresini açar. Mevcut `http` profiliyle çalıştırıp bu adresi elle açmak da mümkündür. HTTPS profili kullanılıyorsa `https://localhost:7014/ui/` açılır. Aynı portu kullanan profillerden yalnız biri çalıştırılmalıdır.

Terminalden mevcut `python3 scripts/dev-db.py run-api` komutu veya `scripts/run-api.command` aynı şekilde kullanılabilir. Yeni bir UI sunucusu başlatmak gerekmez: `İşlek.Api`, proje referansı üzerinden Blazor dosyalarını sunar. `Islek.Web` tek başına çalıştırıldığında API ve aynı origin oturumu sağlanmış olmaz; bu aşamada API üzerinden çalıştırılır.

Mevcut arayüz `/` adresindedir. Blazor sol menüsünde henüz taşınmamış bir modül seçildiğinde aynı işletme tercihiyle mevcut arayüz açılır. Ürünler, cari kartı/iletişim, cari ekstre, devir, toplu tahsilat ve satış listesi/oluşturma ekranları Blazor içinde kalır; diğer ekranların taşınması sırayla devam eder. Satışa bağlı sonraki tahsilat/iade, rapor ve diğer henüz taşınmamış işlemler mevcut arayüzden yapılır. İki arayüz aynı veritabanını ve oturumu kullanır; örnek/ayrı iş verisi oluşturulmaz.

## Dosyalar

| Konum | Sorumluluk |
| --- | --- |
| `Islek.Web/Pages/` | Her ekran için ayrı `.razor` sayfası: Home, Login, Register, Tenants, Products, Parties, CsvTransfers, Sales |
| `Islek.Web/Layout/MainLayout.razor` | Mevcut tasarımdaki sol menü, üst çubuk, kullanıcı/işletme bilgisi, çıkış ve altbilgi |
| `Islek.Web/Components/` | İşletme erişim kapısı, liste/detail/modallar ve ürün/cari/satış işlem formları |
| `Islek.Web/Services/ApiClient.cs` | Aynı origin HTTP, CSRF, hata mesajları ve erişim kaybı bildirimi |
| `Islek.Web/Services/WorkspaceSession.cs` | Oturum sahibinin ve seçilen üyeliğin UI durumu |
| `Islek.Web/Models/` | API yanıtları ve form modelleri; sunucu/EF bağımlılığı içermez |
| `İşlek.Api/wwwroot/assets/app.css` | İki arayüzün ortak tasarım kaynağı; renkler, sol menü, tablolar, formlar ve telefon kırılımları |
| `Islek.Web/wwwroot/css/app.css` | Yalnız Blazor HTML/bileşen uyarlamaları; ayrı bir tasarım sistemi içermez |

Tasarım kararı: mevcut UI görünümü korunur. Blazor doğrudan `/assets/app.css` dosyasını yükler; renk/ölçü kopyası oluşturulmaz. Marka ve SVG ikonları mevcut çizimlerle aynıdır. Girişte iki sütunlu tanıtım alanı, işletme kartları, yeşil sol menü, üst bilgi çubuğu, mobil açılır menü, ürün filtresi/tablosu ve native modal pencereleri mevcut yerleşimi izler. `UiDialog`, `Brand`, `UiIcon` ve `AuthFrame` tekrar kullanılabilir parçalardır. Yeni taşınan ekranlarda da aynı desen uygulanır. Ürün ve cari CSV işlemleri Blazor ürünler ekranı ve ortak CSV aktarımı sayfasından kullanılabilir. Stok sayımı ve stok uyarıları 31 Ekim paketiyle Blazor’a taşındı.

Yeni sayfa `Pages` altında `.razor` dosyası ve `@page` yolu ile eklenir. Tekrar kullanılan parçalar `Components` altında tutulur. İş kuralları UI'ye taşınmaz; API üzerinden yürütülür. Domain veya Infrastructure projesi tarayıcıya referans edilmez.

## İlk paketin davranışı

- Kayıt sonrasında kullanıcı giriş ekranından oturum açar. HttpOnly oturum çerezi JavaScript veya C# tarafından okunmaz, tarayıcı tarafından aynı origin isteklere eklenir.
- Yazma istekleri güncel kullanıcıya bağlı CSRF belirteci ile gönderilir. Token localStorage'a yazılmaz. API yetkilendirmesi, üyelik kontrolü ve RLS devam eder.
- İşletme seçilmeden ürün API'sine istek yapılmaz. Sayfa yenilenince kullanıcı oturumu korunur, işletme yeniden seçilir. Seçim üyelik listesi üzerinden yeniden doğrulanır.
- İşletme sahibi ürün/hizmet ekler; çalışan/kasiyer ürünleri okuyabilir. Pozitif başlangıç stoğunda maliyet ve tarih gerekir. Hizmete geçildiğinde gizli stok alanları isteğe eklenmez.
- Fiyatlar `decimal` ve dört ondalıkla ele alınır. Tablo Türkçe sayı biçimi kullanır. Ürün/hizmet/aktif/arşiv filtreleri ve ürün detay penceresi bulunur. Ürün ekleme aynı tasarımdaki modal içinde yapılır; Escape, Vazgeç ve kapatma düğmesi ile kapanır. Sayfalı liste ilk 100 kaydı yükler; **Daha fazla ürün yükle** ile devam edilir. Arama yüklenen kayıtlar içindedir ve bu sınır ekranda belirtilir.
- 401 yanıtı kullanıcı/işletme bilgisini; 403 yanıtı seçili işletme/veri görünümünü temizler. Yetki kaybı sonraki API isteğinde anlaşılır; arka planda anlık bildirim henüz yoktur.
- WASM derleme izni CSP'de yalnız `/ui` altında açılır; inline script ve genel JavaScript eval izni verilmez.
- Blazor paketleri, eklenen sunucu paketinin NuGet güvenlik denetiminden geçen `10.0.13` sürümündedir. Güvenlik denetimi kapatılmadı. Dağıtım ortamının .NET runtime güncelliği ayrıca sürdürülmelidir.

## Geçiş sırası

- [x] Ayrı WebAssembly projesi, aynı origin sunumu ve yönlendirme
- [x] Kayıt/giriş/çıkış, işletme seçimi ve oluşturma
- [x] Ürün listesi, arama/sayfalama, ürün/hizmet ekleme ve başlangıç stoğu
- [x] Ürün düzenleme/fiyat/arşiv, barkod, kritik stok seviyesi ve kart/stok geçmişi
- [x] Stok sayımı/düzeltme ve stok uyarı listeleri
- [x] Ürün/cari CSV ekranları
- [x] Cari listesi, kart oluşturma/detay ve iletişim düzenleme
- [x] Cari ekstre
- [x] Cari devir bakiyesi ve gerekçeli düzeltmeler
- [x] Toplu tahsilat ve açık kalemlere dağıtım
- [x] Satış listesi, yeni satış, satır iskontosu, peşin/karma ödeme ve salt okunur satış detayı
- [x] Sepet taslakları, otomatik saklama, bekletme ve geri yükleme
- [x] Barkodla ürün ekleme ve kamerayla okutma
- [ ] Fiyat hafızası ve geçmiş satıştan yeni sepet
- [ ] Satış sonrası tahsilat, iadeler, vade düzenleme ve paylaşım
- [ ] Mal girişi, tedarikçi ödemeleri ve alış iadeleri
- [ ] Kasa/banka/POS, gider, rapor ve ekip yönetimi
- [ ] Kamera ve WhatsApp/dosya paylaşımı JavaScript modüllerinin bağlanması
- [ ] Tüm akışlar doğrulandıktan sonra Blazor'u ana adrese alma ve eski UI'yi kaldırma

Çevrimdışı satış/PWA bu geçişin ilk paketine dahil değildir. API'ye kayıt için bağlantı gerekir.

## Doğrulama

```sh
dotnet restore İşlek.slnx
dotnet build İşlek.slnx --no-restore -m:1
.local/browser-venv/bin/python scripts/browser/smoke-ui.py --blazor-only
```

Yayın paketi için aynı test, `ISLEK_UI_TEST_API=/yayinin/tam/yolu/İşlek.Api.dll` ortam değişkeniyle çalıştırılabilir; içerik kökü yayın klasörü olur. Bu değişken yalnız test sunucusunu seçer, normal uygulama ayarı değildir.

Tarayıcı testi yerel PostgreSQL'de geçici bir veritabanı ve 5298 portunda geçici API açar; sonunda ikisini temizler. Chrome ve mevcut tarayıcı test ortamı gerekir. Kayıt/giriş, gerçek CSRF, işletme izolasyonu, başlangıç stoğu, hizmete geçiş, HTML kaçışları, çalışan rolü, üyelik iptali, çıkış, derin bağlantı ve telefon görünümü kontrol edilir. Ekran görüntüleri `.local/ui-artifacts/blazor-products-*.png` altındadır.

İlk paket doğrulaması: çözüm derlemesi ve Release publish başarılı; aynı tarayıcı akışı hem Debug çıktısında hem yayımlanan pakette geçti. Mevcut PostgreSQL/API testlerinin 310'u da geçti, atlanan test olmadı. Test sunucuları kapatıldı ve geçici veritabanları kaldırıldı.

Tasarım uyumu kontrolü: tarayıcı testi eski UI ve Blazor için sol menü genişliği/rengi, üst çubuk yüksekliği, ana içerik konumu ve birincil düğme rengini karşılaştırır. Giriş, ürün listesi, mobil menü ve ürün ekleme penceresinin masaüstü/telefon görüntüleri `.local/ui-artifacts` altında tutulur. Bu karşılaştırma tüm ekranların piksel bazında eşitliği iddiası değildir; taşınmamış özelliklerin kontrolleri mevcut UI’dedir.

Son tasarım doğrulaması: ortak stil ölçü/renk karşılaştırması, modal açma/Escape/Vazgeç, ürün filtreleri, mobil menü ve aynı işletmeyle mevcut arayüze geçiş dahil Blazor tarayıcı testi geçti. Çözüm sıfır uyarı ve sıfır hatayla derlendi.

## Ürün yönetimi paketi

**Ürünler → Detay** içinden işletme sahibi aşağıdaki işlemleri yapar:

- **Kartı ve fiyatı düzenle:** ad, kategori/marka, satış fiyatı, KDV ve dahil/hariç fiyat biçimi; değişiklik nedeni zorunludur. Fiyat dört, KDV iki ondalıkla sınırlandırılır. Önceki satış belgeleri değişmez.
- **Değişiklik geçmişi:** kullanıcı, tarih, gerekçe ve değişen alanların önceki/sonraki değerleri; 25 kayıtlık sayfalama.
- **Arşivle / Yeniden etkinleştir:** gerekçeli durum değişikliği; hareket ve stok silinmez. Form açıldıktan sonra başka oturumda durum değişirse ilk işlem niyeti korunur, otomatik tersine çevrilmez.
- **Barkod düzenle:** baştaki sıfırları koruyan metin alanı; boş bırakılarak kaldırılır. Çakışan barkodun sunucu mesajı gösterilir.
- **Kritik stok seviyesi:** yalnız aktif stok ürününde; boş değer eşiği kaldırır. Hizmette gösterilmez.
- **Stok hareketleri:** yalnız işletme sahibine, stok ürününde; tarih filtresi, dönem başı/giriş/çıkış/dönem sonu, güncel stok ve 50 hareketlik sayfalama. Hizmette gösterilmez. Bu ekrandan stok değiştirilmez.

Detay açıldığında güncel ürün API'den okunur. Değişiklikler aynı API'nin CSRF, işletme sahibi ve sürüm kontrolü üzerinden yürür. `product_changed` yanıtında form korunur, kayıt kapatılır ve **Güncel kartı yükle** ile açıkça yenileme istenir; otomatik yeniden gönderim yapılmaz. Güncel kartı yüklemek form alanlarını yeniler. Yanıt kaybından sonra eski sürümle tekrar gönderim yeni değişiklik geçmişi oluşturmaz; sunucunun sürüm kontrolüne takılır.

Çalışan/kasiyer yalnız kart detayını görür. Kart, barkod, fiyat, eşik veya stok geçmişi için işletme sahibi kontrolleri görünmez; API yetkilendirmesi ayrıca uygulanır. İş kuralları ve veritabanı şeması değişmedi.

Yeni parçalar `ProductDetails`, `ProductChangeForm`, `ProductChangeHistory` ve `ProductStockHistory` bileşenlerindedir. İlgili tarayıcı senaryoları `scripts/browser/blazor_products.py` içinde, mevcut `--blazor-only` akışından çalışır.

Ürün yönetimi doğrulaması: gerçek PostgreSQL/API ile fiyat ve ad değişikliği, aynı ürünün başka oturumda değişmesi, yanıt kaybı sonrası güvenli kontrol, aynı anda arşivleme, barkod çakışması/sıfırların korunması/kaldırma, kritik stok seviyesi, tarih filtresi, geçmiş sayfalaması ve çalışan erişimi tarayıcıda doğrulandı. Bu ürün yönetimi paketinin ardından stok sayımı ve uyarıları da taşındı; CSV ekranları da ortak Blazor aktarım sayfasında kullanılabilir.

## Stok sayımı ve uyarılar (31 Ekim 2026)

İşletme sahibi **Ürünler → Detay → Stok sayımı** veya **Stok hareketleri → Stok sayımı** yoluyla aktif stok ürününü sayar. Sayılan toplam miktar girilir; fark önizlemede gösterilir. Tarih son stok hareketinden önce olamaz. Sayım nedeni zorunludur. Miktar ve maliyet en fazla dört ondalıkla girilir. Sıfır stoktan pozitif miktara geçişte KDV hariç birim maliyet gerekir; bedelsiz ürün için açıkça 0 girilir. Stok sıfıra indirilirken veya mevcut stok sayılırken başlangıç maliyeti gönderilmez. Kesinleşen kayıt eski hareketleri değiştirmez; fark için yeni hareket oluşur.

- Güncel miktar ve hareket revizyonu API'den alınır. Miktar aynı kalsa bile araya yeni hareket girerse `stock_changed` yanıtıyla form durur. **Güncel stoğu yükle** sonrasında sayım yeniden girilir; otomatik yeni anahtarla tekrar gönderilmez.
- İstek gönderilmeden önce kullanıcı/işletmeye bağlı sessionStorage alanına işlem UUID'si ve değişmez payload yazılır. JSON ham metin olarak tutulur; decimal değerler JavaScript ile dönüştürülmez. Depolama okunamıyor veya yazılamıyorsa yeni sayım gönderilmez.
- Ağ hatası, zaman aşımı veya sunucu hatasında form **Kaydı kontrol et / tekrar dene** görünümüne geçer. Aynı anahtar ve aynı payload gönderilir; sayfa yenilense de **Sayım sonucunu kontrol et** düğmesinden kurtarılır. Başka ürün için yeni sayım başlatmadan önce bekleyen kayıt çözülür.
- Eski UI'nin `islek.pendingStockCount.{userId}.{tenantId}` alanı ve `productName` metadatası da okunur. Bekleyen kayıt başka kullanıcı/işletmeye taşınmaz. 400/404 veya `stock_changed` ile kesin reddedilen istek yeniden gözden geçirilir; sonucu belirsiz istek silinmez.
- Başarıda sayım numarası, önceki/sayılan miktar, fark, tarih, neden ve kaydeden gösterilir. Ürün bilgisi ve uyarı özeti yenilenir. Hizmet ve arşiv kartında yeni sayım düğmesi yoktur; çalışan/kasiyer sayım yapamaz.

**Ürünler → Tüm uyarılar / Azalan stoklar / Stoğu tükenenler** işletmedeki tüm aktif stok ürünlerini sunucudan okur; yüklenmiş ilk 100 kartla sınırlı değildir. Seçim filtresi, 50 kayıtlık sayfalama, mevcut/minimum miktar ve ürün detayına geçiş vardır. İlk kart sayfasında bulunmayan ürünün detayı kimliğiyle açılır. Hizmet ve arşiv kartları uyarıya girmez. Çalışanlar uyarıları ve ürün detayını okuyabilir; sayım veya eşik değiştirme kontrollerini göremez.

Bileşenler: `StockCountForm`, `StockAlertsDialog`; istek modelleri `Models/StockModels.cs`; güvenli bekleyen kayıt yönetimi `Services/StockCountPendingStore.cs`. API, domain ve veritabanı şeması korunur; yeni migration yoktur. Tasarım ortak CSS ve mevcut modal/tablo sınıflarıyla devam eder.

Tarayıcı senaryoları `scripts/browser/blazor_stock.py` üzerinden mevcut `--blazor-only` akışına bağlıdır. Normal sayım, maliyet doğrulama, eşit miktarda yeni revizyon, kayıp yanıt, yenileme sonrası aynı isteği tekrar doğrulama, eski UI formatı, işletme izolasyonu, depolama engeli, 100 kayıt sonrasındaki uyarı/ürün detayı, sayfalama ve telefon görünümü kapsanır.

Stok paketi doğrulaması: çözüm sıfır uyarı/hata ile derlendi; Release publish başarılı. Stok sayımı/uyarıları dahil tam Blazor tarayıcı akışı Debug ve yayın çıktısında geçti. Son yayın testinde stok hareketinden sayım açma ve stoğu sıfıra indirme de doğrulandı. Test sunucusu kapatıldı, geçici veritabanı kaldırıldı.

## CSV içe/dışa aktarma (31 Ekim 2026)

İşletme sahibi **Ürünler → CSV içe aktar / CSV dışa aktar** üzerinden ürün kartlarını yönetir. Sol menüdeki **CSV aktarımı** (`/ui/transfers`) sayfası hem ürün hem cari dosyalarını aynı bileşenlerle sunar. Ürün/cari listeleri de aynı CSV bileşenlerini kullanır; ortak sayfa aktarım işlemlerini bir arada sunar.

- Şablon ve dışa aktarma dosyaları mevcut API'den UTF-8 BOM ile indirilir. İndirmede yetki veya sunucu hatası varsa CSV diye hata belgesi indirilmez; ekranda mesaj ve yeniden deneme imkânı vardır. Dışa aktarma tüm işletmeyi kapsar, liste filtresi/arama ve ilk 100 kartla sınırlı değildir.
- İçe aktarma CSV uzantısı, 1 MiB dosya sınırı ve katı UTF-8 okuması ile başlar. En fazla 500 kayıt ve tüm kart doğrulamaları sunucunun mevcut ayrıştırıcısından gelir. Satır numarası, başlıklar, değerler ve satır/genel hataları aynı tasarımdaki önizleme tablosunda gösterilir.
- Önizleme kayıt oluşturmaz. Yalnız tüm satırları geçerli ve token içeren önizleme onaylanabilir. Dosya değiştiğinde önceki okuma/önizleme iptal edilir; eski token ve tablo anında kaldırılır. Sonradan dönen eski yanıt yeni dosyaya uygulanmaz.
- Onay öncesinde UUID, token, tür, satır sayısı ve dosya adı `islek.cardImport.{userId}.{tenantId}.{kind}` oturum alanına yazılır. Eski UI ile aynı format kullanılır. Okuma/yazma engelinde onay isteği gönderilmez. Ürün/cari veya başka işletme/kullanıcının bekleyen kaydı karışmaz.
- Sonuç belirsizse dosya seçimi kapanır ve **Aktarımı kontrol et / tekrar dene** gösterilir. Yenilemeden sonra **Aktarım sonucunu kontrol et** üzerinden aynı anahtar/token gönderilir; yeni aktarım anahtarı oluşturulmaz. Önizlemenin süresi ve güvenli tekrar durumu sunucuda doğrulanır.
- Onay anındaki kart çakışması `import_changed` ile reddedilirse hiçbir satır kaydedilmez; eski önizleme kaldırılıp yeniden önizleme istenir. Başarılı aktarım sonrası ürün listesi ve stok uyarı özeti yenilenir.
- Yalnız kart verisi aktarılır: mevcut kartlar güncellenmez, stok/maliyet veya cari açılış bakiyesi taşınmaz. Ürünlerde kategori/marka/arşiv, carilerde müşteri/tedarikçi rolleri ve iletişim alanları mevcut CSV sözleşmesiyle korunur.

Yeni bileşenler `CardCsvActions`, `CardImportDialog`, `Pages/CsvTransfers.razor`; servisler `CsvDownloads` ve `CardImportPendingStore`; sözleşmeler `Models/CardCsvModels.cs` içindedir. Ortak tasarım korunur. Yeni migration veya paket gerekmez. İşletme sahibi olmayan kullanıcıda düğmeler ve menü görünmez; API yetkilendirmesi ayrıca uygulanır.

Test senaryoları `scripts/browser/blazor_csv.py` üzerinden mevcut `--blazor-only` akışına bağlıdır: gerçek dosya indirme/yükleme, hatalı UTF-8, boyut/satır sınırı, dosya değişimi, önizlemeden vazgeçme, depolama hatası, onay anı çakışması, kayıp yanıt/kurtarma, tür/işletme ayrımı, Türkçe/fiyat/barkod hassasiyeti, HTML kaçışı, tüm kartların dışa aktarılması ve başka işletmeye geri aktarım.

CSV paketi doğrulaması: çözüm sıfır uyarı/hata ile derlendi; Release publish başarılı. Ürün/cari CSV senaryoları dahil tam Blazor tarayıcı akışı hem Debug hem yayın çıktısında geçti. İndirme/yükleme, tüm kartların aktarımı, kayıp yanıt sonrası aynı anahtarla tekrar, atomik çakışma reddi, yetki/işletme/tür ayrımı ve mobil görünüm doğrulandı. Test sunucusu kapatıldı ve geçici veritabanı kaldırıldı.

## Cari kartları ve iletişim (31 Ekim 2026)

Sol menüde **Cariler** artık `/ui/parties` Blazor ekranını açar. Mevcut tasarımdaki avatarlar, ilişki rozetleri, filtre sekmeleri, tablo ve modal formları korunur.

- Müşteri/tedarikçi filtreleri vardır; iki role sahip cari iki grupta da görünür. Ad, kod, telefon veya e-posta ile Türkçe harf/aksan duyarsız arama yapılır. İlk 100 kart yüklenir; **Daha fazla cari yükle** ile devam edilir. Arama/filtrenin yüklenen kayıtlar üzerinde çalıştığı ekranda belirtilir.
- İşletme sahibi **Cari ekle** ile ad/unvan, benzersiz kod, en az bir rol ve isteğe bağlı telefon/e-posta girer. Aynı cari müşteri ve tedarikçi olabilir. Kodun büyük harfle saklanması ve iletişim normalizasyonu mevcut API/domain üzerinden yürür.
- **Detay** her açılışta güncel kartı API'den okur. Kod, telefon, e-posta ve roller gösterilir. **İletişim bilgilerini düzenle** yalnız işletme sahibine açılır; kart adı/kodu/rolleri bu API'de düzenlenmediği için bunlara sahte düzenleme kontrolü eklenmez.
- Telefon ülke koduyla saklanır; yerel ve uluslararası girişler mevcut kurallarla normalize edilir. Telefon/e-posta birlikte ve atomik kaydedilir. İki alan da boş bırakılarak temizlenebilir; boş değerler açıkça null gönderilir.
- `party_changed` durumunda form değerleri korunur ve kayıt düğmesi durur. **Güncel iletişim bilgisini yükle** formu sunucudaki değerlerle yeniler; eski form otomatik uygulanmaz. Kayıp yanıt sonrası aynı eski sürümle tekrar, başka değişikliğin üzerine yazmaz.
- Sistem **Genel Müşteri** kartında kişisel iletişim düzenleme düğmesi yoktur; ilgili açıklama gösterilir. Çalışan/kasiyer listeyi ve iletişim detayını okuyabilir, ekleme/düzenleme/CSV kontrollerini göremez. İşletme değişiminde liste ve açık detaylar yeniden oluşturulur.
- Cari listesindeki CSV içe/dışa aktarma aynı güvenli bileşenlere bağlıdır. Aktarım sonrasında liste yenilenir. Dışa aktarma arama/filtrelerden bağımsızdır ve Genel Müşteri kartını içermez.

Satışa bağlı tahsilat ve ayrı bakiye ekranları bu pakette taşınmadı; mevcut UI'de kullanılabilir. Detayda hesaplanmamış bakiyeler sıfırmış gibi gösterilmez. API/domain/veritabanı şeması değişmedi; yeni migration yoktur.

Dosyalar: `Pages/Parties.razor`, `Components/PartyCatalog.razor`, `PartyCreateForm`, `PartyDetails`, `PartyContactForm`, ortak `PartyContactFields` ve `Models/PartyModels.cs`. Tarayıcı senaryoları `scripts/browser/blazor_parties.py` üzerinden mevcut `--blazor-only` akışındadır.

Cari paketi doğrulaması: çözüm sıfır uyarı/hata ile derlendi ve Release publish başarılı. Tam Blazor tarayıcı akışı Debug ve yayın çıktısında geçti. Cari oluşturma, iki rol, Türkçe arama, iletişim normalizasyonu/atomik hata/temizleme, sürüm çakışması, kayıp yanıt, Genel Müşteri kısıtı, CSV ile 102 kayıt ve sayfalama, çalışan erişimi, işletme izolasyonu ve mobil görünüm doğrulandı. Test sunucusu kapatıldı ve geçici veritabanı kaldırıldı.


## Cari ekstre (31 Ekim 2026)

**Cariler → Detay → Cari ekstre** artık Blazor içinde açılır. İşletme sahibi müşteri, tedarikçi ve Genel Müşteri kartının ekstresini okuyabilir. Çalışana düğme gösterilmez; mevcut API de erişimi reddeder.

- Başlangıç/bitiş sınırları dahil tarih filtresi, **Göster** ve **Tüm tarihler** aynı tasarımla korunur. Ters tarih aralığı gönderilmez.
- Dönem başı, borç, alacak ve dönem sonu API'den alınır; pozitif/negatif/sıfır bakiye açıklanır. Hareket olmayan dönemde devreden bakiye kaybolmaz.
- 50 satırlık sayfalarda devreden net bakiye, belge türü/numarası, referans, ilişkili satış/mal girişi, ödeme yöntemi ve yerel kayıt zamanı gösterilir. Dönem toplamları sayfalamadan etkilenmez. On hareket türü mevcut API sözleşmesiyle desteklenir.
- Yükleme hatasında eski sonuç kaldırılır. **Yeniden dene** aynı tarihleri ve istenen sayfayı tekrar okur. Pencere kapatıldığında veya detaya dönüldüğünde bekleyen okuma iptal edilir.
- Mobilde yalnız hareket tablosu yatay kayar. Ekstre veri değiştirmez; yeni migration veya paket gerekmez. Devir kaydı ve toplu tahsilat sonraki paketlerle taşındı.

Bileşen `Components/PartyStatementView.razor`, sözleşmeler `Models/PartyStatementModels.cs`, gerçek belge/taban verili tarayıcı senaryoları `scripts/browser/blazor_statement.py` içindedir. Cari detayından açılır; API, üyelik ve RLS kuralları korunur.

Ekstre paketi doğrulaması: çözüm sıfır uyarı/hata ile derlendi; Release publish başarılı. Ekstre dahil tam Blazor tarayıcı akışı hem Debug hem yayın çıktısında geçti. Gerçek satış/tahsilatlarla 54 hareketin 50+4 sayfalanması, sayfa ve dönem devri, dahil tarih sınırları, hareketsiz dönem/cari, negatif tedarikçi bakiyesi, Genel Müşteri, HTML kaçışı, istenen sayfayı/filtreyi koruyan hata sonrası yeniden deneme, çalışan düğme/API kısıtı ve mobil tablo kaydırma doğrulandı. Geçici sunucu kapatıldı ve test veritabanı kaldırıldı.


## Cari devir bakiyesi ve düzeltmeleri (31 Ekim 2026)

**Cariler → Detay → Devir bakiyesi** Blazor içinde açılır. Mevcut modal, form, özet ve geçmiş kartı tasarımı korunur. İşletme sahibi kullanır; çalışan/kasiyer ve Genel Müşteri için devir düğmesi yoktur.

- Cari rollerine göre müşteri/tedarikçi seçilir. Her rolün mevcut devri ve sürümü ayrı gösterilir. Bakiye yönü, pozitif tutar, İstanbul gününe göre devir tarihi ve zorunlu açıklama alınır. Avans için ters yön seçilebilir.
- Tutar `decimal` ve iki ondalıkla doğrulanır; ilk devir sıfır olamaz. Düzeltmede yeni toplam girilir, ilk tarih kilitlidir; sıfırlama için 0 girilebilir. Ekstreye yazılacak işaretli fark önizlenir. Son karar ve ilk işlem/tahsil edilmiş tutar sınırları mevcut API/domain tarafından doğrulanır.
- Başarılı kayıttan sonra son devirler ve geçmiş yeniden okunur. Geçmiş 25 kayıtla sayfalanır; numara, rol/sürüm, toplam, ekstreye fark, tarih, kaydeden, kayıt zamanı ve gerekçe gösterilir. Geçmiş sayfalama, düzenleme formunun sürümünü sessizce değiştirmez.
- **Cari ekstreyi aç** aynı pencerede güncel ekstreyi okur; **Devir bakiyesine dön** forma döner. Satış/alış, stok veya kasa hareketi oluşturulmaz.
- Göndermeden önce UUID ve komut, eski UI ile ortak `islek.pendingPartyOpening.{userId}.{tenantId}` oturum alanına yazılır. Depolama okunamaz/yazılamazsa yeni POST gönderilmez. Aynı alanda bekleyen başka komut varsa önce o gösterilir.
- Ağ/sunucu hatasında **Kaydı kontrol et / tekrar dene** yalnız aynı UUID ve komutu gönderir. Yenileme sonrasında **Cariler → Devir sonucunu kontrol et** ile devam edilir. Başka işletme/kullanıcının bekleyen kaydı kullanılmaz. Depolama temizlenemezse sonuç yeniden kontrol edilebilir; kayıt iki kez eklenmez.
- `party_opening_changed` eski sürümü durdurur ve **Güncel devir bilgisini yükle** ister. Eski değerler otomatik yeniden gönderilmez. Kesin 400/404 reddinde bekleyen komut kaldırılır ve güncel form istenir; belirsiz sonuç/anahtar çakışmasında komut korunur.

Dosyalar: `Components/PartyOpeningDialog.razor`, `Models/PartyOpeningModels.cs`, `Services/PartyOpeningPendingStore.cs`; cari detayına ve liste kurtarma düğmesine bağlanır. API, domain ve veritabanı şeması değişmedi; yeni migration veya paket gerekmez. Tarayıcı senaryoları `scripts/browser/blazor_openings.py` üzerinden tam Blazor akışında çalışır.

Devir paketi doğrulaması: çözüm sıfır uyarı/hata ile derlendi; Release publish başarılı. Tam Blazor tarayıcı akışı Debug ve yayın çıktısında geçti. İlk kayıt, gerekçeli düzeltmenin yalnız fark oluşturması, sıfırlama, avans, müşteri/tedarikçi ayrımı, ekstre neti, eski sürümün reddi, depolama engelinde POST gönderilmemesi, kayıp yanıt sonrası yenileme ve aynı UUID/komutla mükerrersiz tekrar, işletme izolasyonu, 25 kayıtlık geçmiş sayfalama, Genel Müşteri/çalışan kısıtları ve mobil görünüm doğrulandı. Geçici test sunucusu kapatıldı ve test veritabanı kaldırıldı.


## Toplu tahsilat ve açık kalemlere dağıtım (31 Ekim 2026)

**Cariler → Detay → Toplu tahsilat** Blazor içinde açılır. İşletme sahibine ve kayıtlı müşteri rolüne açıktır; Genel Müşteri ve yalnız tedarikçi kartlarında gösterilmez. Mevcut form, özet, kalem kartları, geçmiş ve belge ayrıntısı tasarımı korunur.

- Açık satış ve pozitif müşteri devirleri tüm API sayfalarından yüklenir. Tarih sırası sunucudan gelir. Yükleme boyunca toplam/kayıt sayısı değişirse veya yinelenen/eksik kalem görülürse form açılmaz; yeniden yükleme istenir. Kayıt anındaki son doğrulama mevcut sunucudadır.
- Tahsilat tutarı ve her kalemin payı `decimal` ile iki ondalık olarak doğrulanır. Toplam bire bir eşleşmeli; 1–100 pozitif pay seçilmeli ve hiçbir kalemin kalan borcu aşılmamalıdır. **Eskiden yeniye dağıt** kayıt yapmadan, seçilen tarihe uygun ilk en fazla 100 kalemi doldurur. Artan tutar önizlemede gösterilir ve tamamı dağıtılmadan kayıt yapılamaz.
- Hesaplar tüm sayfalardan okunur; nakitte kasa, kartta POS, bankada banka hesapları gösterilir. Yöntem değişiminde hesap seçimi temizlenir. Tarih hesabın açılışı ve seçili belgelerin en geç tarihinden önce olamaz. Uygun hesap/açık kalem yoksa kayıt düğmesi kapalıdır.
- Başarıda `TT-...` belgesi, müşteri, tutar, hesap/yöntem, işlem/kayıt zamanı, kullanıcı, açıklama ve kalem payları açılır. **Açık kalemlere dön** güncel borçları yeniden okur. Geçmiş 25 kayıtla sayfalanır; **Dağılımı göster** aynı ayrıntıyı açar. Okuma hatasında yeniden deneme mümkündür. Cari ekstre aynı modal içinde açılır. Satış belgesinin salt okunur ayrıntısı sonraki satış paketiyle Blazor’a bağlandı; satış sonrası işlem ekranları mevcut Satışlar arayüzündedir.
- UUID ve komut POST öncesi eski UI ile ortak `islek.pendingCollection.{userId}.{tenantId}` alanına yazılır. Okuma/yazma engelinde yeni komut gönderilmez. Bekleyen başka müşterinin komutu varsa yeni form yerine o gösterilir.
- Belirsiz sonuçta **Kaydı kontrol et / tekrar dene**, yenilemeden sonra **Cariler → Toplu tahsilat sonucunu kontrol et** aynı UUID ve komutu kullanır. Kullanıcı/işletme ayrımı korunur. Sonuç doğrulansa bile depolama temizlenemezse aynı komut korunur.
- `collection_items_changed` dağılımın tamamını durdurur. Bekleyen komut kaldırılır, **Güncel açık kalemleri yükle** istenir; eski dağılım otomatik gönderilmez. Kesin 400/404 reddi de güncel form gerektirir. Ağ/sunucu hatası ve anahtar çakışmasında bekleyen komut korunur.

Bileşenler `CollectionDialog` ve `CollectionDetails`, sözleşme/form modelleri `Models/CollectionModels.cs`, kurtarma servisi `CollectionPendingStore` içindedir. Cari kartına/liste kurtarmasına bağlanır. Yeni API, domain değişikliği, paket veya migration gerekmez. Tarayıcı senaryoları `scripts/browser/blazor_collections.py` üzerinden tam Blazor akışındadır.

Toplu tahsilat doğrulaması: çözüm sıfır uyarı/hata ile derlendi; Release publish başarılı. Son sürümün tam Blazor tarayıcı akışı Debug ve yayın çıktısında geçti. Satış/devir paylarının kaydı, ekstrede tek toplam ve satış tahsilatına bağlı pay, yöntem/hesap ayrımı, dağıtım toplamı doğrulaması, büyük tutar girişinde güvenli önizleme, değişmiş borcun atomik reddi, depolama engelinde POST gönderilmemesi, başka müşterinin bekleyen komutuyla yeni işlemin durması, kesinti/yenileme/işletme değişimi sonrası aynı UUID ve komutla mükerrersiz tekrar, 25 kayıtlık geçmiş, 101 açık kalemin yüklenmesi ve tek tahsilatta 100 kalem sınırı, boş müşteri/Genel Müşteri/tedarikçi/çalışan kısıtları ve mobil görünüm doğrulandı. Geçici test sunucusu kapatıldı ve test veritabanı kaldırıldı.


## Satış listesi ve yeni satış (31 Ekim 2026)

Sol menü **Satışlar** artık `/ui/sales` Blazor ekranını açar. İşletme sahibi ve kasiyer erişebilir; çalışan için sayfa erişim açıklaması gösterilir ve satış API'si çağrılmaz. Mevcut tablo, modal ve ürün/ödeme satırları tasarımı kullanılır.

- Liste mevcut API gibi son 100 satışı getirir; numara, müşteri ve referansta Türkçe harf duyarsız arama vardır. Toplam, kalan borç, vade ve geri ödenecek tutar API yanıtından gösterilir. Kasiyere yalnız kendi satışları döner.
- **Yeni satış** müşterileri, aktif ürün/hizmetleri ve izin varsa hesapları tüm API sayfalarından yükler. 1–100 ürün satırı, miktar/fiyat dört ondalık, KDV iki ondalık; fiyat modu dahil/hariç desteklenir. Ürün seçimi kart fiyatını/KDV'sini getirir. Fiyat değiştirme ve iskonto yetkileri hem formda hem mevcut sunucuda uygulanır.
- Veresiye satışta isteğe bağlı vade; peşinde kayıtlı müşteri veya Genel Müşteri seçilebilir. Genel Müşteri peşine geçirir; vade ve gizli ödeme alanları geçersiz biçimde gönderilmez. Yüzde/tutar iskontosu ve zorunlu neden sunucunun mevcut sözleşmesine gider. İskonto iptal edildiğinde değer/neden temizlenir.
- Peşinde tek yöntem/hesap veya en fazla 10 karma ödeme satırı vardır. Nakit→kasa, kart→POS, banka→banka eşleşir; yöntem değişiminde eski hesap kaldırılır. Kalan tutarı ödeme satırına doldurma ve toplam eşitliği doğrulaması vardır. Bu ekran banka/kart işlemi başlatmaz.
- Önizleme `decimal`, satır bazında iki ondalık ve AwayFromZero yuvarlama ile gösterilir; kesin hesap ve stok/tahsilat/cari/outbox işlemleri mevcut API transaction'ındadır. Çok büyük/geçersiz girişler çarpılmadan/sum edilmeden reddedilir; önizlemeyi bozamaz.
- Göndermeden önce UUID ve komut, eski UI ile ortak `islek.pendingSale.{userId}.{tenantId}` alanına kaydedilir. Depolama engelinde POST yoktur. Belirsiz sonuçta **Kaydı kontrol et / tekrar dene**, yenileme sonrasında **Satış sonucunu kontrol et** aynı anahtar/komutu kullanır. Başka bekleyen satış varsa yeni komut gönderilmez. Kullanıcı/işletme ayrımı korunur.
- Kesin 400/404 veya `insufficient_stock` reddi bekleyen komutu kaldırır ve **Güncel satış bilgilerini yükle** ister; eski komut otomatik gönderilmez. Anahtar çakışması, ağ ve sunucu hatası sonucu belirsiz bırakır ve komutu korur. Eski UI sepetinden gelen `draftId` içeren başarılı tekrar, ortak `DraftStore` ile tamamlandı olarak işaretlenmeden bekleyen alan silinmez.
- Başarıda güncel salt okunur **Satış detayı** açılır: satırlar, iskonto, toplam/KDV, net tahsilat, kalan/geri ödenecek tutar, vade ve yazdırma/PDF bağlantısı. Toplu tahsilat payındaki **Satışı aç**, `/ui/sales?id={saleId}` ile aynı ayrıntıya yönlenir. Üyelik/oturum yoksa erişim kapısı korunur; işletme seçimi önce yapılmalıdır.
- **Diğer satış işlemleri** aynı işletmeyle mevcut satış arayüzünü açar. Fiyat hafızası/tekrar sepet, satış sonrası tahsilat/iade, vade düzenleme ve paylaşım henüz bu Blazor formuna taşınmadı. Sepet taslakları sonraki paketle eklendi; kaydetmeden kapatma da taslağı korur. Bekleyen gönderilmiş komutlar öncelikle kontrol edilir.

Dosyalar: `Pages/Sales.razor`, `SaleCatalog`, `SaleCreateDialog`, `SaleDetails`, `Models/SaleModels.cs`, `SalePendingStore`. API/domain/veritabanı şeması değişmedi; yeni migration veya paket yoktur. Tarayıcı senaryoları `scripts/browser/blazor_sales.py` üzerinden tam Blazor akışında çalışır.

Satış paketi doğrulaması: çözüm sıfır uyarı/hata ile derlendi; Release publish başarılı. Tam Blazor tarayıcı akışı Debug ve yayın çıktısında geçti. Çok satırlı veresiye satış, stok düşümü ve hizmetin stoktan bağımsızlığı, vade, Genel Müşteri ve karma ödeme, yüzde/tutar iskontosu ve zorunlu neden, sunucu ile önizleme toplamları (yayın testinde yarım kuruş yuvarlaması dahil), büyük sayı girişinde güvenli önizleme, yetersiz stokta kayıt reddi, depolama engelinde POST olmaması, kesinti/yenileme/işletme değişimi sonrası aynı komutla tek stok düşümü, eski sepet metadata'sının tamamlanması, derin bağlantı, HTML kaçışı ve mobil form doğrulandı. Kasiyerde yalnız kendi satışları, başka satışa 404, veresiye/peşin izin ayrımı, kilitli fiyat/KDV, iskonto üst sınırı ve çalışan erişim kısıtı da geçti. Geçici sunucu kapatıldı ve test veritabanı kaldırıldı.


## Blazor sepet taslakları (31 Ekim 2026)

**Satışlar → Sepetler** ve **Yeni satış** mevcut tasarımla yerel sepetleri kullanır. Temel kayıt/sürüm/kilit kuralları değiştirilmeden `/assets/sale-drafts.js` içindeki ortak `DraftStore` kullanılır. Eski ve Blazor UI aynı kullanıcı/işletme alanındaki sepetleri okuyabilir.

- Müşteri, tarih/vade, referans, ürün/miktar/fiyat/KDV, iskonto/neden ve peşin ödeme seçimleri girildikçe otomatik saklanır. `SaleNumber` bileşeni sayısal alanların tamamlanmamış ham metnini de korur; `12,` geri açılır, tamamlanmadan satışa gönderilemez.
- **Sepet adı** isteğe bağlıdır. X/Escape taslağı korur; **Yeni satış** bu sekmenin son yedeğini açar. **Beklet ve yeni satış** mevcut kaydı Held durumuna alıp boş form açar. **Sepetler → Yeni boş satış** önceki kayıtları koruyarak ayrı UUID açar. **Vazgeç** açık taslağı, **Sil** yalnız seçilen taslağı sürüm kontrolüyle kaldırır.
- Taslak açılmadan güncel kart/hesaplar okunur. Kaydın UUID'siyle zaten satış varsa mevcut satış gösterilir ve yerel taslak kapanır. Silinmiş/tamamlanmış sepet eski sekme yedeğiyle yeniden oluşturulmaz.
- Geri açılan sepet güncel kartlarla karşılaştırılır. Kart/fiyat değişikliğinde **Güncel kart fiyatlarını uygula** veya **Değişen bilgileri kontrol ettim; sepetteki fiyatlarla devam et** gerekir. Güncel fiyat uygulaması ödeme tutarlarını kendiliğinden değiştirmez. Kasiyerin fiyat/iskonto izni mevcut API'de ve formda korunur.
- Bulunamayan/arşivlenmiş kart ve müşteri, aynı ürünün tüm satırlarına göre yetersiz stok, geçersiz sayı, tarih veya ödeme dağılımı düzeltilmeden kayıt yapılamaz. Kontrol stok rezervasyonu değildir; son doğrulama API transaction'ındadır.
- Ana alan `islek.sale-drafts.v1.{userId}.{tenantId}`, sekme yedeği aynı anahtarın `.current` ekidir. Ham metinler ve işlemdeki yazının imzası önce sekmeye yazılır; Web Locks ve revision ile ana kayıt güncellenir. Yedek yalnız uyumlu sürüm/işlemdeki yazı ile geri uygulanır. Başka sekmede değişen kayıt üzerine yazılmaz.
- Otomatik saklama durumu formda görünür. Saklama hatasında satış gönderilmez; X/Escape kaydı güvenle saklayamazsa pencere açık kalır. Hem yedek hem ana kayıt başarısızsa tarayıcıdan ayrılma uyarısı istenir. Bozuk kayıtlar sessizce silinmez.
- POST öncesi son taslak yazısı tamamlanır; sepet UUID'si satış anahtarı ve `draftId` olur. Kayıp yanıt mevcut bekleyen satış akışıyla aynı komutu tekrarlar. Farklı sekmenin farklı içerikle zaten sattığı UUID `sale_conflict` döndürürse yetkili GET ile mevcut satış gösterilir; yeni anahtarlı ikinci satış yapılmaz. Başarıdan sonra ortak taslak tamamlanır.
- Kapsam kullanıcı/işletme/tarayıcı profilidir. En fazla 20 taslak, 100 ürün, 10 ödeme satırı ve 200 KiB içerik; cihazlar arası eşitleme yoktur. Oturum kapatmak taslakları silmez. Kaydetme için API bağlantısı gerekir.

Dosyalar: `SaleDraftList.razor`, `SaleCreateDialog.razor.cs`, `SaleNumber.razor`, `Models/SaleDraftModels.cs`, `/ui/js/sale-drafts.js`. JavaScript yalnız tarayıcı depolaması/DOM yakalama ve ortak sepet modüllerini bağlar; ticari kayıt mevcut API'dedir. `UiDialog` kapatma geri çağrısı başarıyla kaldırılana kadar native pencereyi açık tutar; böylece saklama hatası formu gizlemez. Veritabanı/API/domain/paket değişmedi; yeni migration yoktur.

Taslak paketi doğrulaması: çözüm sıfır uyarı/hata ile derlendi ve Release publish başarılı. Taslaklar dahil tam Blazor tarayıcı akışı Debug ve yayın çıktısında geçti. `12,` ham girişinin yenilemeden sonra geri gelmesi, X ile koruma, bekletme/boş satış, listeden açma/silme, sepet UUID'siyle tek satış ve yalnız satış anında stok düşümü, fiyat değişikliğinde kayıt engeli/güncel fiyatları uygulama, iki sekmede sürüm çakışması ve güncel kopyayı açma, depolama engelinde pencerenin açık kalması ve POST yapılmaması, depolama düzeldiğinde devam etme, HTML kaçışı, işletme ayrımı ve mobil sepet listesi doğrulandı. Mevcut peşin/karma ödeme, iskonto, kayıp yanıt ve kasiyer akışları da geçti. Son yayın turunda yerel tarih ve mevcut düğme düzeniyle sepet listesi doğrulandı. Geçici sunucu kapatıldı ve test veritabanı kaldırıldı.


## Blazor barkod ve kamera (31 Ekim 2026)

**Satışlar → Yeni satış → Barkod** alanı Blazor formuna eklendi. Mevcut barkod bölümü, düğmeler, durum mesajı ve kamera önizlemesi tasarımı korunur. İşletme sahibi ve satış izni bulunan kasiyer kullanabilir.

- Elle yazma veya USB/Bluetooth okuyucunun Enter sonlandırıcısı mevcut tam eşleşme API'sine gider. Başlangıç sıfırları, harf büyüklüğü ve özel karakterler korunur; URL sorgusu kodlanır. Enter yalnız barkodu arar, satış göndermez. Alan, Enter yakalayıcısı kurulmadan etkinleşmez.
- İlk okumada güncel aktif kart API'den alınır; form açıldıktan sonra eklenmiş ürün de seçeneklere eklenir. Hazır boş satır kullanılır veya en fazla 100 satıra kadar yenisi açılır. Stok/hizmet ipucu gösterilir.
- Ürün tek satırdaysa ham miktar geçerliliği ve 1.000.000 sınırı kontrol edilerek 1 artırılır. Mevcut fiyat, KDV, iskonto ve neden korunur. Hatalı/yarım miktarda değişiklik yapılmaz. Aynı ürün birden fazla satırdaysa yeni satır açılır; hangi fiyatın artırılacağı tahmin edilmez.
- Arama sırasında form/satış onayı bekler. Bulunamayan/pasif kart ve ağ/sunucu hatasında mevcut satırlar değişmez. Kapatma, satışa geçme ve formdan ayrılma aramayı iptal eder; eski yanıt yeni forma uygulanmaz. Ürün ekleme ticari kayıt oluşturmaz; kesin stok kontrolü satış API'sindedir.
- **Kamerayla okut**, mevcut `/assets/barcode-camera.js` ve yerel ZXing 1D okuyucusunu bağlar. Ses istenmez, video sunucuya gönderilmez. İlk başarılı okuma sonrası kamera kapanır ve yalnız çözümlenen barkod API'de aranır. Tekrarlı kareler miktarı çoğaltmaz.
- Kamera durdurma, X/Escape, sepeti bekletme/silme, satışa gönderme, rota/işletme değişimi, arka plana geçme ve 45 saniye zaman aşımı akışları kamerayı durdurur. Geç gelen izin akışının izleri de bırakılmaz. İzin/hardware/güvenli bağlam hatalarında durum mesajı gösterilir; normal liste/elle giriş kullanılabilir.
- Okutulan satırlar mevcut otomatik sepet kaydına girer. Barkod arama metni ve kamera görüntüsü taslağa alınmaz. Önceki satışın sonucu belirsizken barkod bölümü gösterilmez.

Dosyalar: `SaleBarcode.razor`, `SaleCreateDialog.Barcode.cs`, `/ui/js/barcode-camera.js`; mevcut satış formuna ve sepetin ham alan okumasına bağlıdır. API/domain/veritabanı/paket değişmedi; yeni migration veya CDN yoktur, CSP gevşetilmedi. Kamera için localhost veya geçerli HTTPS gerekir. Fiziksel telefon/okuyucu doğrulaması pilot cihazlarda ayrıca yapılmalıdır.

Barkod paketi doğrulaması: çözüm sıfır uyarı/hata ile derlendi; Release publish başarılı. Barkod/kamera dahil tam Blazor akışı Debug ve yayın çıktısında geçti. Baştaki sıfırlar ve özel karakterli barkod, Enter ile arama sırasında POST olmaması, tekrar okutunca fiyat/iskonto korunarak miktar artması, yarım miktarda reddetme, birden fazla eş satırda yenisini ekleme, sonradan oluşturulan kart, bulunamayan/sunucu hatasında satırları koruma, HTML kaçışı, kayıt öncesi sabit stok ve satış sonrası tek stok düşümü doğrulandı. Sanal canvas akışından gerçek ZXing EAN-13 çözümleme, tekrarlı karede tek ekleme, ses istenmemesi, kamera izin/hardware hataları, manuel durdurma, geç gelen izin, X/Escape, gecikmiş API yanıtının yeni forma uygulanmaması, arka plan ve sanal zamanla 45 saniye sınırı test edildi. Yayın turunda kamera API'si yokken elle girişin açık kalması da geçti. Kasiyerde barkod API/ekran erişimi ve çalışanda API reddi doğrulandı. Geçici sunucu kapatıldı ve test veritabanı kaldırıldı.
