# İşlek

**Blazor WebAssembly ekranları hazır:** ayrı `Islek.Web` projesindeki kayıt/giriş, işletme seçimi, ürün ekleme/düzenleme, fiyat/arşiv yönetimi, barkod, kritik stok seviyesi, ürün/stok geçmişi, stok sayımı/düzeltme, stok uyarıları, ürün/cari CSV aktarımı, cari kartı/iletişim/ekstre, devir bakiyesi, toplu tahsilat, satış listesi/oluşturma, sepet taslakları, barkod/kamera, son fiyat/tekrar sepet ve satış sonrası tahsilat/iade, vade düzenleme, vade takip listesi, paylaşım, mal girişi, tedarikçi ödeme, alış iadesi ve tedarikçiden para iadesi, kasa/banka/POS, transfer, POS komisyonları, kasa sayımı, işletme giderleri, dönemsel kârlılık, satış raporu, genel bakış ve ekip/yetki yönetimi ekranları API çalışırken `http://localhost:5289/` adresinde açılır. Blazor ana adreste çalışır; eski ekran dosyaları kaldırılmıştır. [Çalıştırma, dosya yapısı ve geçiş sırası](docs/blazor-donusumu.md).

**Vade takibi** hazır: yeni satışa isteğe bağlı vade tarihi eklenir; **Satışlar → Vade takibi** ve genel bakış kartları geciken, bugün vadesi gelen, yaklaşan ve vadesiz alacakları kalan tutarlarıyla gösterir. Tahsilat ve iadeler listeye yansır. Satış detayından gerekçeli vade atama/değiştirme/kaldırma ve kullanıcı izli geçmiş hazırdır. [Vade rehberi](docs/vade-takibi.md).

Küçük işletmeler için telefon kullanımına uygun satış, stok ve cari hesap uygulaması.

Proje başlangıç aşamasında. .NET 10 API, PostgreSQL/EF Core, Identity ile giriş ve işletme üyeliği kuruldu. Giriş/kayıt, işletme seçimi, genel bakış, ürün/cari ve ekip ekranları hazır. İşletme sahibi kart ve ekip yönetir; çalışan kart okuyabilir. Çok satırlı mal girişi, stok artışı, tedarikçi borcu ve kısmi/tam tedarikçi ödemesi hazır. Cariye çok satırlı satış, stok düşümü ve müşteri borcu kaydı hazır. Satışa bağlı kısmi/tam tahsilat, kalan borç ve ödeme geçmişi hazır. Tarih filtreli, sayfalı cari ekstre ve hareket bazında net bakiye hazır. Ürün bazında tarih filtreli, sayfalı stok hareketleri ve birikimli stok görünümü hazır. Gerekçeli stok sayımı/düzeltme, eksik/fazla fark ve kullanıcı izi hazır. Minimum stok seviyesi, azalan/tükenen stok uyarıları ve genel bakış özeti hazır. Satışa bağlı kısmi/tam ürün iadesi, stok geri girişi ve müşteriye kısmi/tam geri ödeme kaydı hazır.

Tarih aralığına göre KDV hariç satış, iade, maliyet, brüt kâr ve ürün sıralaması: [Satış raporu](docs/satis-raporu.md).

**Genel bakış → Günlük işletme özeti:** işletme sahibine bugünkü satış, satış iadesi, net satış, müşteri tahsilatı ve para çıkışları gösterilir. Türkiye günü sunucudan alınır; stok/vade kartları korunur. [Günlük özet ve hesaplama rehberi](docs/gunluk-isletme-ozeti.md).

**Genel bakış → Müşteri yaşlandırma:** işletme sahibi müşteri kodu/adı arayabilir, vade grubuna göre filtreleyip sıralayabilir; **Açık kalemler** üzerinden açık satış ve devir borçlarını inceleyebilir. Satırdaki veya ayrıntıdaki **Toplu tahsilat** seçili müşteriyle mevcut tahsilat ekranını açar; dönüşte borçlar yenilenir. Müşteri lehine ve tedarikçi yönündeki bakiyeler ayrı gösterilir. [Yaşlandırma kullanım ve API rehberi](docs/musteri-alacak-yaslandirma.md#14-blazor-listesi-ve-açık-kalem-ayrıntısı).

**A3 tahsilat takibi.** İşletme sahibi cari ayrıntısından temas, ödeme sözü ve takip kaydını yönetebilir. Genel bakıştaki tahsilat çalışma listesi, öncelikli takipleri ve sözlerin gerçek tahsilatlarla karşılanma durumunu gösterir. [Kullanım ve kabul sonuçları](docs/tahsilat-calisma-listesi-ve-odeme-sozu.md#18-a3-senaryo-doğrulaması-ve-paket-kabulü).

Kasa, banka ve POS hesap kartları, tarihli açılış bakiyesi ve kullanıcı izi hazır: [Kasa ve banka rehberi](docs/kasa-banka.md). Tahsilat, tedarikçi ödemesi ve para iadesi hesaplara bağlıdır.

Hesaplar arası para aktarımı ve [POS komisyon gideri](docs/pos-komisyonu.md) hazır: [Hesap transferi](docs/hesap-transferi.md).

Kategori, ödeme hesabı ve tarihle ödenmiş işletme gideri kaydı, filtreli gider listesi ve dönem toplamı hazır: [İşletme giderleri](docs/isletme-giderleri.md).

Satış ve iade maliyetlerini, işletme giderlerini ve POS komisyonlarını birleştiren tarih filtreli [Dönemsel kârlılık özeti](docs/donemsel-karlilik.md) hazır. **Genel bakış → Dönem özeti** veya **Giderler → Dönem özeti** üzerinden açılır.

Mal girişine bağlı kısmi/tam [Tedarikçiye ürün iadesi](docs/alis-iadesi.md), stok düşümü, borç azalması, iade geçmişi ve cari ekstre bağlantısıyla hazır. **Mal girişleri → Detay → Tedarikçiye iade** üzerinden kullanılır.

Ödenmiş alım iadesinin ardından [Tedarikçiden para iadesi alma](docs/tedarikciden-para-iadesi.md), kısmi/tam kasa-banka girişi, kalan alacak ve cari/hesap hareketleriyle hazır. **Mal girişleri → Detay → Para iadesi al** üzerinden kullanılır.

Müşteriye verilecek [Satış özeti ve PDF/yazdırma](docs/satis-ozeti.md) hazır. **Satışlar → Detay → Yazdır / PDF olarak kaydet** üzerinden açılır; ürünler, tahsilatlar, iadeler ve kalan borç bulunur, maliyet/kâr ve iç hesap bilgileri bulunmaz.

[PNG/PDF dosyası ve satış bağlantısı paylaşımı](docs/satis-paylasimi.md) hazır. Özet sayfasında dosya hazırlanıp indirilebilir veya desteklenen telefonda WhatsApp’a paylaşılabilir. **Satışlar → Detay → Paylaşım bağlantıları** ile 1/7/30 günlük, giriş gerektirmeyen ve iptal edilebilir bağlantı oluşturulur. Müşterinin dışarıdan açması için gerçek HTTPS yayını ve `Sharing__PublicBaseUrl` ayarı gerekir; varsayılan yerel kurulumda bu adres tanımlı değildir.

## Çalıştırma

.NET SDK sürümü `global.json` ile sabitlenir.

```sh
dotnet restore İşlek.slnx
dotnet tool restore
dotnet build İşlek.slnx --no-restore
dotnet test Islek.Tests/Islek.Tests.csproj --no-restore
python3 scripts/dev-db.py start
python3 scripts/dev-db.py migrate
python3 scripts/dev-db.py run-api
```

- **Arayüz: [http://localhost:5289](http://localhost:5289)**
- Canlılık: `GET http://localhost:5289/health/live`
- Veritabanı hazırlığı: `GET http://localhost:5289/health/ready`
- OpenAPI (Development): `GET http://localhost:5289/openapi/v1.json`
- Kayıt/giriş/oturum: `/api/v1/auth/*`
- İşletmeler ve üyelikler: `/api/v1/tenants/*`
- Satış satırı hesaplama: `POST /api/v1/sales/calculations/line`
- Hazır istekler: [İşlek.Api.http](İşlek.Api/İşlek.Api.http)

Hesaplama uç noktası veri saklamaz; giriş ve CSRF başlığı gerektirir. `quantity`, `unitPrice`, `taxRate` ve `priceMode` zorunludur; tür `TaxInclusive` veya `TaxExclusive` olmalıdır. Tutarlar şimdilik TRY, satır bazında iki ondalık ve `AwayFromZero` yuvarlama ile hesaplanır. Dahil fiyat girişinde toplam korunur; KDV, toplam ile yuvarlanmış matrahın farkıdır. Bu, ürünün başlangıç hesaplama politikasıdır; resmî belge hesaplaması entegrasyon aşamasında ayrıca doğrulanacaktır.

## Arayüzü deneme

Rider’da **İşlek API** yapılandırmasını seçip **Run (▶)** düğmesine basın. İlk açılışta yerel PostgreSQL’i de hazırlar; durdurmak için **Stop (■)** düğmesini kullanın.

Terminalden başlatmak isterseniz `python3 scripts/dev-db.py run-api` çalışırken tarayıcıda **http://localhost:5289** adresini açın. **Hesap oluştur → işletme oluştur → ürün/tedarikçi ekle → Mal girişleri** adımlarını izleyin. Geliştirme veritabanına örnek kullanıcı veya işletme eklenmez; kendi hesabınızla başlayabilirsiniz. Masaüstü ve telefon düzenleri vardır.

Arayüz `Islek.Web` projesinde geliştirilir ve API tarafından aynı origin üzerinde sunulur; Node/npm kurulumu veya ayrı ön yüz sunucusu gerekmez. Kullanım ve tarayıcı testleri: [Arayüz rehberi](docs/arayuz.md).

## Yapı

| Proje | Sorumluluk |
| --- | --- |
| `İşlek.Api` | HTTP sözleşmeleri, doğrulama, modül uç noktaları |
| `Islek.Domain` | HTTP ve veritabanından bağımsız iş kuralları |
| `Islek.Infrastructure` | PostgreSQL, EF Core, migration ve işletme izolasyonu |
| `Islek.Tests` | İş kuralları ve gerçek PostgreSQL entegrasyon testleri |

Ürün adı **İşlek**. Yeni kodun namespace ve proje adlarında araç uyumluluğu için `Islek` kullanılır; mevcut API ve solution dosyalarının adları korunmuştur.

Şablondaki geçişli OpenAPI bağımlılığı, [GHSA-v5pm-xwqc-g5wc](https://github.com/advisories/GHSA-v5pm-xwqc-g5wc) düzeltmesini içeren `Microsoft.OpenApi 2.7.5` sürümüne sabitlenmiştir.

Kapsam, mimari varsayımlar ve sıradaki işler: [Proje başlangıcı](docs/proje-baslangici.md).

Yerel PostgreSQL kurulumu, rol ayrımı, migration ve entegrasyon testleri: [Veritabanı rehberi](docs/veritabani.md). PostgreSQL kurulu olmalıdır; `ISLEK_PG_BIN` ile araç klasörü belirtilebilir. Veritabanı testlerinin tamamı `python3 scripts/dev-db.py test` ile çalışır; bağlantı tanımlanmadan normal `dotnet test` çağrısında bu testler açıkça atlanır.

Kayıt → giriş → işletme açılışı → çalışan ekleme akışı ve yetkiler: [Kimlik ve üyelik rehberi](docs/kimlik-ve-uyelik.md). Tüm veri değiştiren isteklerde önce `/api/v1/auth/csrf` üzerinden alınan `X-CSRF-TOKEN` başlığı ve oturum cookie’leri gönderilir.

Gün sonu nakit sayımı, gerekçeli fark ve kullanıcı bazında hareket özeti: [Kasa sayımı rehberi](docs/gun-sonu-kasa-sayimi.md). Kasa ve banka ekranındaki nakit kasa satırından açılır.

Kasiyer rolü, tahsilat/iade/fiyat izinleri ve iskonto limiti: [Kasiyer yetkileri](docs/kasiyer-yetkileri.md). Ekip ekranından ayarlanır.

Mal girişi kullanımı, API ve veri kuralları: [Mal girişi rehberi](docs/mal-girisi.md).

Müşteriye son satış fiyatı ve geçmiş satıştan yeni sepet: [Son fiyat ve tekrar sepet](docs/son-fiyat-ve-tekrar-sepet.md). Ürün satırında fiyat geçmişi, satış detayında tekrar sepet bulunur.

Satış ekranı, stok/maliyet kuralları ve API: [Satış rehberi](docs/satis.md).

Tahsilat kullanımı ve API: [Tahsilat rehberi](docs/tahsilat.md).

Tek tahsilatı açık satış ve müşteri devrine dağıtma: [Toplu tahsilat rehberi](docs/toplu-tahsilat.md). Cari detayındaki Toplu tahsilat düğmesinden açılır.

Geçmiş müşteri/tedarikçi bakiyeleri ve gerekçeli düzeltme: [Cari devir rehberi](docs/cari-devir-bakiyesi.md). Cari detayındaki Devir bakiyesi düğmesinden açılır.

Cari hareketler, dönem başı/sonu bakiye ve API: [Cari ekstre rehberi](docs/cari-ekstre.md).

Satış iadesi, stok geri girişi ve geri ödenecek tutar: [Satış iadesi rehberi](docs/satis-iadesi.md).

Müşteriye geri ödeme, ödeme geçmişi ve bakiyenin kapatılması: [Para iadesi rehberi](docs/para-iadesi.md).

Mal girişine bağlı kısmi/tam ödeme: [Tedarikçi ödemesi rehberi](docs/tedarikci-odemesi.md).

Ürün giriş/çıkış/iade geçmişi: [Stok hareketleri rehberi](docs/stok-hareketleri.md).

Fiziksel sayım ve stok farkı kaydı: [Stok sayımı rehberi](docs/stok-sayimi.md).

Minimum stok ve azalan/tükenen ürünler: [Kritik stok rehberi](docs/kritik-stok.md).

**Ürünler / Cariler → CSV içe aktar** ile şablon indirme, satır hatalarını önizleme ve onaylayarak toplu kart oluşturma hazır. Dosya başına 500 kayıt; kayıp yanıt sonrası güvenli tekrar desteklenir. [CSV içe aktarma rehberi](docs/csv-ice-aktarma.md).

**Ürünler / Cariler → CSV dışa aktar** ile otomatik Genel Müşteri kartı dışındaki tüm kartlar aynı şablon düzeninde indirilebilir. Arama ve ekran filtresinden bağımsızdır; Türkçe karakterler ve fiyat hassasiyeti korunur. [CSV dışa aktarma rehberi](docs/csv-disa-aktarma.md).

**Satışlar → Yeni satış → Barkod** ile elle veya okuyucuyla ürün bulunabilir; **Kamerayla okut** ile desteklenen cihazlarda 1D barkod okunur. Aynı üründe miktar artırılır; satış kullanıcı onayıyla kaydedilir. Kamera için izin ve HTTPS veya yerel localhost gerekir. [Barkod rehberi](docs/barkod.md).

[Vade takibinden tahsilat hatırlatması](docs/tahsilat-hatirlatma.md): güncel tutar/vade ile düzenlenebilir mesaj, kopyalama, WhatsApp’ta kullanıcı tarafından gönderim ve isteğe bağlı satış özeti bağlantısı hazır.

WhatsApp paylaşımı satış detayından **Görsel / PDF paylaş**, hatırlatmadan **Görselle paylaş** ile açılır. Dosya + metin desteklenen cihazın paylaşım menüsüne aktarılır; metin bilgisayarda WhatsApp Web, telefonda WhatsApp yönlendirmesini kullanır. [Paylaşım rehberi](docs/satis-paylasimi.md).

[Cari iletişim bilgileri](docs/cari-iletisim.md): isteğe bağlı telefon/e-posta, mevcut kartta düzenleme/temizleme, ülke koduyla telefon saklama, CSV uyumu ve kayıtlı numarayla WhatsApp yönlendirmesi hazır.

[HTTPS yayın hazırlığı](docs/https-yayin.md): `python3 scripts/prepare-release.py` ile yerel Release paketi ve idempotent kurulum SQL’leri oluşturulur. Güvenilir proxy IP’leri, kalıcı anahtar dizini ve Caddy/systemd örnekleri hazırdır; gerçek yayın için alan adı ve sunucu seçilmelidir.

[Geçici HTTPS telefon denemesi](docs/telefon-denemesi.md): Rider’da **İşlek Telefon Denemesi → Run**; kapatmak için **İşlek Telefon Denemesini Kapat → Run**. Hesap/domain gerektirmeyen geçici tünel kullanılır.

[Güncel ürün yol haritası — 1 Kasım 2026](docs/gelistirme-yol-haritasi-2026-11-01.md): Blazor sonrası durum, yeni rakip analizinin değerlendirmesi, günlük özet, yaşlandırma, tahsilat, fiyat yönetimi, e-belge ve pilot hazırlığı sırası.

[24 Ekim 2026 rekabet araştırması ve önceki plan](docs/gelistirme-yol-haritasi-2026-10-24.md): tarihsel değerlendirme ve tamamlanan ilk iş paketleri.

[Ürün kartı ve fiyat yönetimi](docs/urun-karti-fiyat-yonetimi.md): ad, kategori/marka, satış fiyatı/KDV düzenleme; gerekçeli değişiklik geçmişi ve arşiv/etkinleştirme hazır. **Ürünler → Detay** üzerinden kullanılır.

[Genel Müşteri ve peşin satış](docs/pesin-satis.md): **Satışlar → Yeni satış** ekranından nakit/kart/banka hesabına tam tahsilat; satış, stok ve tahsilat tek işlemde kaydedilir. Kayıtlı müşteride veresiye seçeneği korunur.

[Satır iskontosu](docs/satir-iskontosu.md): satışta yüzde/tutar indirimi, zorunlu neden, indirim sonrası KDV/tahsilat, doğru kısmi iade ve raporlanan net iskonto hazır.

[Karma ödeme](docs/karma-odeme.md): **Satışlar → Yeni satış → Peşin → Ödemeyi böl** ile aynı satışta nakit/POS/banka tahsilatları tek işlemde kaydedilir.

[Sepet taslağı ve bekletme](docs/sepet-taslagi.md): bu tarayıcıda kullanıcı/işletmeye özel otomatik kayıt, yenileme sonrası devam, birden çok sepet, fiyat/stok kontrolü ve aynı sepetten mükerrer satış koruması hazır. **Satışlar → Sepetler** üzerinden kullanılır.
