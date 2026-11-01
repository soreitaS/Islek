# İşlek — proje başlangıcı

Başlangıç tarihi: 18 Ekim 2026.

1 Kasım 2026: Blazor dönüşümü tamamlandı; ana adres Blazor'u açar, eski arayüz dosyaları kaldırıldı. Sıradaki işler ve yeni rakip analizinin değerlendirmesi: [güncel ürün yol haritası](gelistirme-yol-haritasi-2026-11-01.md). Aşağıdaki tarihlenmiş kapsam başlangıç/geçiş kararlarını tarihsel olarak korur.

30 Ekim 2026 UI kararı: ayrı `Islek.Web` Blazor WebAssembly projesi ile aşamalı dönüşüm başladı. İlk paket `/` altında çalışır; eski arayüz kalan işlemler için korunur. Güncel kapsam ve taşıma sırası: [Blazor dönüşümü](blazor-donusumu.md).

24 Ekim 2026 güncel geliştirme öncelikleri ve resmî kaynaklara dayalı rakip araştırması: [Geliştirme yol haritası](gelistirme-yol-haritasi-2026-10-24.md). Aşağıdaki ilk kapsam tarihsel başlangıç planıdır; tüm satırları tamamlanmış özellik değildir.

## Kaynağın değerlendirmesi

İncelenen kaynak: `Proje Analiz Raporu Esnaflar için Modüler Satış ve Ön Muhasebe Uygulaması.md`.

Bu dosya önceki bir analizin değerlendirmesidir; atıf yaptığı asıl analiz, ekran tasarımları ve tam modül listesi verilmemiştir. Aşağıdaki kapsam bu rapordan çıkarılan başlangıç önerisidir. Fiyatlandırma, müşteri görüşmeleri ve mevzuat maddeleri doğrulanmış sonuç sayılmaz.

Raporun en güçlü ilkeleri hareketlerden türetilen stok/bakiye, satış anındaki bilgilerin korunması, mükerrer istek koruması ve modüler monolittir. İlk risk, tüm önerileri aynı anda ilk sürüme dahil etmektir. Bu nedenle teknik temel, çalışan satış akışı ve pilot hazırlığı ayrı teslimatlar olarak ele alınır.

Ürün hipotezi: Esnaf telefondan hızlı satış yapar, kalan tutarı veresiye olarak izler ve müşterisine maliyet göstermeyen bir satış özeti paylaşır. İlk hedef kullanıcı, rapordaki örneklerden hareketle tek işletmeli telefon aksesuarı/perakende esnafıdır; görüşmelerle doğrulanacaktır.

## İlk pilot kapsamı

| Alan | Pilot davranışı |
| --- | --- |
| İşletme ve yetki | İşletme, kullanıcı üyeliği, işletme sahibi/çalışan, maliyet ve iade yetkileri |
| Ürün | Barkod, ad, birim, kategori, KDV oranı, dahil/hariç fiyat; Türkçe arama |
| Cari | Müşteri ve tedarikçi rolleri, açılış hareketi, bakiye/ekstre, vade |
| Alış ve stok | Tedarikçili mal girişi, borç ve ödeme bağlantısı, hareket geçmişi |
| Satış | Genel müşteri, isimli/veresiye satış, KDV, satır iskontosu, kısmi/tam ödeme |
| Tahsilat | Nakit, kart, banka; temel çek/senet vade ve durum kaydı |
| Düzeltme | Satış iadesi/ters hareket, gerekçe ve kullanıcı izi |
| Başlangıç | Ürün/müşteri/açılış verisini şablonla içe alma, önizleme ve hata listesi |
| Görünürlük | Günlük özet, kritik stok, vadesi gelen alacaklar; maliyet içermeyen paylaşım |
| Taşınabilirlik | CSV dışa aktarma, telefon kamera barkod denemesi |

Çek/senet durum değişiminin bakiyeyi hangi anda etkilediği geliştirme öncesinde örneklerle kararlaştırılacak; evrak kaydı otomatik olarak nakit tahsilat sayılmayacak. Kamera barkod, pilot cihazlarda doğrulanacak.

Pilot sonrası: fiyat listesi arayüzü, döviz alış fiyatı, toplu fiyat güncelleme, karantina stok, set ürün, gelişmiş hatırlatma ve dönem kilidi. Çevrimdışı satış, yerel mobil uygulama, e-belge, pazaryeri ve çoklu şube sonraki kapsamdır. Hizmet ürünü için stok davranışı veri modelinde ayrılabilir; ayrı iş akışı ihtiyaçla açılacak.

## Mimari başlangıç kararları

- Mevcut .NET 10 korunur. Tek API ve modüllere ayrılmış monolit ile başlanır. Ayrı dağıtılan mikroservisler kurulmaz.
- İlk modül satış hesaplamasıdır. API sözleşmesi `api/v1` altında; hatalar Problem Details biçimindedir. OpenAPI geliştirme ortamında açıktır.
- PostgreSQL 18 + EF Core 10 + Npgsql veri temeli kuruldu; ilk migration, EF filtreleri ve PostgreSQL RLS uygulanıyor. Ayrıntılar [veritabanı rehberinde](veritabani.md). İlk telefon uyumlu arayüz HTML/CSS ve yerel JavaScript ES modülleriyle API’nin `wwwroot` klasöründen sunulur; ayrı derleme/sunucu gerektirmez.
- Modüller: İşletme/Yetki, Katalog, Cari, Stok/Alış, Satış, Tahsilat ve Paylaşım/Raporlama. Şimdilik boş projeler oluşturulmaz. Veritabanı erişimi başlayınca Infrastructure, kullanım senaryoları büyüdüğünde Application katmanı eklenir.
- `decimal` tutarlar kullanılır. İlk hesaplama TRY içindir. Para birimi kuralları tanımlanmadan farklı döviz tutarları birlikte toplanmaz. KDV oranları kodda sabitlenmez.
- Yuvarlama başlangıç politikası: satır tutarı iki ondalık, `AwayFromZero`; belge toplamı yuvarlanmış satırların toplamıdır. İskonto, iade ve resmî belge örnekleriyle genişletilmelidir. Mevcut hesaplayıcı yalnızca iskontosuz satırı kapsar.

## Veri güvenilirliği için geliştirme koşulları

Bu liste geliştirme koşullarını içerir. İşletme izolasyonu, UTC kayıt zamanları ve temel kartların eşzamanlılık kontrolü veri katmanında uygulandı. Mal girişinde stok/cari hareketleri, idempotency, atomik outbox kaydı ve işletme/yıl bazlı numaralandırma uygulandı. Satış, stok düşümü, müşteri borcu, hareketli ortalama maliyet ve satış idempotency/outbox kaydı da hazır. Satışa bağlı kısmi/tam tahsilat, negatif cari hareketi ve ödeme outbox kaydı da hazır. Outbox dağıtıcısı henüz yok.

1. İşletmeye ait kayıtlarda `TenantId`; işletme kimliği doğrulanmış kullanıcı üyeliğinden gelir. İstek gövdesindeki tenant bilgisine güvenilmez. EF filtreleri, yazma koruması ve PostgreSQL RLS birlikte uygulanır. Giriş yapan kullanıcının aktif üyeliği her işletme isteğinde kontrol edilir; üyelik yoksa bağlam açılmadan 403 döner. Girişsiz erişim 401 döner.
2. Stok ve cari bakiye hareketlerden türetilir. Performans için özet tutulursa aynı transaction içinde güncellenir ve hareketlerle mutabakatı test edilir.
3. Satış satırında ürün adı/kodu, birim, miktar, fiyat, vergi, iskonto, para birimi ve satış anındaki birim maliyet saklanır. Geçmiş satış güncel ürün kartından yeniden hesaplanmaz.
4. Başlangıç maliyet önerisi hareketli ağırlıklı ortalamadır. Negatif stokta maliyet davranışı netleşene kadar stoklu ürün satışında eksi stok engellenir. Negatif stoğa izin verilmesi ayrı politika gerektirir.
5. Satış, stok, cari, ödeme dağıtımı ve outbox aynı veritabanı transaction'ında yazılır. Kilitleme/koşullu güncelleme ile son ürünün eşzamanlı iki satışı engellenir.
6. Kayıt oluşturan komutlarda istemci UUID'si ve işletme/işlem türü kapsamında benzersiz `Idempotency-Key` kullanılır. Aynı anahtar farklı içerikle gelirse çakışma; aynı içerikle gelirse önceki sonuç döner. Mevcut saf hesaplama uç noktası kayıt oluşturmadığından anahtar istemez.
7. İşletme/seri bazında belge numarası transaction içinde tahsis edilir. Benzersizlik ve eşzamanlılık testi yazılır. Kesintisiz numara gereksinimi ayrıca değerlendirilir; sıradan sequence bu garantiyi sağlamaz.
8. İşlem tarihi ile kayıt zamanı ayrılır; kayıt zamanı UTC, kullanıcıya gösterim Europe/Istanbul. Düzeltmeler silme yerine bağlantılı ters hareket ve denetim kaydı ile yapılır.
9. Genel müşteriyle satışta kalan borç varsa isimli cari seçilmesi istenir; anonim veresiyeye izin verilmez. Ödeme fazlası avans olarak modellenir; sessizce satış tutarına eşitlenmez.
10. Maliyet, yalnızca yetkili iç ekran/raporlarda görünür; paylaşım ayrı veri sözleşmesi kullanır. Tenant bilgisi, yetki ve maliyet içeren kayıt uç noktaları kimlik doğrulama hazır olmadan yayınlanmaz.

## Teslimat sırası ve kabul ölçütleri

| Aşama | Teslimat | Kabul ölçütü |
| --- | --- | --- |
| 0 — başlangıç | Kapsam, solution, hesaplama ve testler | Derleme başarılı; dahil/hariç KDV, yuvarlama ve geçersiz girdiler testli |
| 1 — güvenli veri temeli | İşletme/üyelik, kimlik doğrulama, PostgreSQL migration, katalog ve cari | A işletmesi B verisini okuyamaz/değiştiremez; barkod işletme içinde benzersiz |
| 2 — ilk uçtan uca akış | Mal girişi → satış → kısmi ödeme → ekstre | 10 adet giriş, 2 adet satış, 240 TL satış/100 TL ödeme: stok 8, müşteri borcu 140 TL; tüm kayıtlar atomik |
| 3 — güvenilirlik | İade, eşzamanlı stok, idempotency, outbox | Tekrarlanan satış ikinci hareket üretmez; aynı son ürünü iki kişi satamaz; iade stok/cariyi doğru tersler |
| 4 — pilot hazırlığı | Mobil ekranlar, içe/dışa aktarım, paylaşım, kamera barkod, vade/çek/senet | Temsili Excel hataları raporlanır; paylaşımda maliyet yok; gerçek telefonlarda satış tamamlanır |
| 5 — pilot | Sınırlı işletmeyle kullanım ve geri bildirim | Aşağıdaki ölçümler alınır; veri geri yükleme tatbikatı geçer |

Önerilen pilot hedefleri: kurulumdan ilk satışa 10 dakikadan kısa süre; 3 kalemli peşin satışın 60 saniye içinde bitmesi; pilotta ikinci hafta işletmelerin en az %70'inin satış girmesi; mükerrer kayıt ve tenant veri sızıntısının sıfır olması. Bu hedefler kullanıcı araştırmasıyla kesinleştirilecek; satış süresi ölçümünün başlangıç/bitiş noktaları pilotta sabitlenecek.

## Ürün kararları ve dış bağımlılıklar

- Kullanıcı görüşmeleri: 5–10 esnaf; özellikle anonim satış oranı, veresiye, çek/senet, hizmet, döviz ve cihaz kullanımı.
- İlk arayüz: giriş/kayıt, işletme seçimi, genel bakış, ürün/cari ve ekip ekranları hazır; HTML/CSS ve ES modülleri kullanılır. Mal girişi ve satış ekranları hareket API’lerine bağlı.
- Kimlik doğrulama: ilk pilot e-posta/parola + HttpOnly cookie ile çalışır. İşletme sahibi kayıtlı kullanıcıyı kimliğiyle çalışan ekler. OTP, e-posta doğrulama, hesap kurtarma ve davet gönderimi için sağlayıcı/akış kararlaştırılacak.
- Ürün fiyatlandırması, deneme süresi ve ödeme sağlayıcısı açık. Abonelik kontrolü ilk satış akışını bloke eden kapsam değildir; veri erişimi/dışa aktarma politikası ürünle birlikte tanımlanacak.
- 24 Ekim 2026’da altı ürünün resmî siteleri/yardım belgeleri üzerinden rekabet araştırması yapıldı. [Bulgular ve önerilen sıra](gelistirme-yol-haritasi-2026-10-24.md). Uygulama içi rakip denemesi ve esnaf görüşmeleri henüz yapılmadı; farklılaşma maddeleri doğrulanacak hipotezlerdir.
- KVKK, saklama, ÖKC ve e-belge sınırları mali müşavir/hukuk danışmanıyla ayrıca doğrulanacak. Kaynaktaki ifadeler güncel hukuki görüş kabul edilmedi.
- Barındırma, veri lokasyonu, yedekleme/geri yükleme ve abonelik bitişi politikası pilot öncesinde netleştirilecek. İlk tartışma hedefi RPO ≤ 1 saat, RTO ≤ 4 saat; altyapı testi yapılmadan garanti sayılmaz.

## Şu an tamamlananlar

- .NET 10 API, bağımsız domain ve xUnit test projesi.
- Örnek hava durumu kodunun kaldırılması.
- `POST /api/v1/sales/calculations/line`, alan doğrulaması ve JSON enum sözleşmesi.
- TRY dahil/hariç KDV, küsuratlı miktar, bedelsiz satır ve kuruş yuvarlama kuralları.
- Canlılık uç noktası ve geliştirme OpenAPI çıktısı.
- PostgreSQL/EF Core Infrastructure projesi ve ilk migration.
- İşletme, ortak kullanıcı kimliği, üyelik, ürün ve cari tabloları; işletme içi benzersizlik, FK/check kısıtları ve `xmin`.
- EF filtreleri, yazma koruması ve PostgreSQL RLS; gerçek veritabanında izolasyon/rollback/eşzamanlılık testleri.
- Projeye özel yerel PostgreSQL kümesi, ayrı migration/uygulama rolleri ve veritabanı hazırlık uç noktası.
- ASP.NET Core Identity kayıt/giriş/çıkış, CSRF, hesap kilidi ve giriş hız sınırı.
- İşletme oluşturma ve aktif üyelik doğrulaması; işletme sahibinin çalışan ekleme/çıkarma yetkisi.
- İşletmeye bağlı ürün/cari oluşturma, listeleme ve tek kart okuma API'leri; girişsiz/yetkisiz erişimin reddi.
- Masaüstü/telefon arayüzü, gerçek API kayıtları ve Chrome’da uçtan uca kayıt/ürün/cari/ekip testleri.

İlk kimlik doğrulama ve işletme üyeliği akışı tamamlandı; ayrıntılar [kimlik/üyelik rehberinde](kimlik-ve-uyelik.md). Mal girişi ilk uçtan uca adım olarak tamamlandı; [kurallar ve deneme](mal-girisi.md). Cariye satış/stok düşümü de tamamlandı; [kurallar ve deneme](satis.md). Kısmi ödeme/tahsilat da tamamlandı; [kurallar ve deneme](tahsilat.md). Cari ekstre, tarih filtresi ve sayfalı bakiye devri de hazır; [kurallar ve deneme](cari-ekstre.md). İlk mal girişi → satış → kısmi tahsilat → ekstre akışı tamamlandı. Satışa bağlı kısmi/tam iade, stok/cari ters hareketleri, geri ödenecek tutar ve müşteriye kısmi/tam [geri ödeme kaydı](para-iadesi.md) da hazır; [iade rehberi](satis-iadesi.md). E-posta doğrulama ve hesap kurtarma ayrıca eklenecek.

Mal girişine bağlı kısmi/tam [tedarikçi ödemesi](tedarikci-odemesi.md), alış borcunun kapatılması ve ekstre kaydı tamamlandı.

Ürün bazında tarih filtreli ve sayfalı [stok hareketleri](stok-hareketleri.md), giriş/çıkış/iade ve her hareket sonrası stok görünümü tamamlandı.

Gerekçeli [stok sayımı/düzeltme](stok-sayimi.md), mevcut ortalama maliyetle eksik/fazla fark, kullanıcı izi ve eski stok revizyonunun reddi tamamlandı.

[Kritik stok seviyesi ve azalan/tükenen stok uyarıları](kritik-stok.md), tüm ürünleri kapsayan sayfalı uyarı listesi ve genel bakış bölümü tamamlandı.

[Tarih filtreli satış ve brüt kâr raporu](satis-raporu.md), KDV hariç tutarlar, özgün maliyetler ve sayfalı ürün sıralamasıyla tamamlandı.

[Kasa, banka ve POS hesapları](kasa-banka.md), tarihli ve değiştirilemez açılış hareketi, bakiye, işletme izolasyonu ve güvenli tekrar gönderimiyle hazır. Tahsilat, tedarikçi ödemesi ve para iadesi hesaplara bağlandı.

[Komisyonsuz hesap transferi](hesap-transferi.md), kaynak bakiye kontrolü, atomik çift hareket, kullanıcı izi ve güvenli tekrar gönderimiyle hazır. [POS komisyonu](pos-komisyonu.md), bankaya net giriş, ayrı gider kaydı ve tarih filtreli gider listesiyle hazır.

[Ödenmiş işletme giderleri](isletme-giderleri.md), sabit kategoriler, kasa/banka düşümü, tarih/kategori filtreleri, sayfalama ve kullanıcı iziyle hazır. [Dönemsel kârlılık özeti](donemsel-karlilik.md), satış/iade maliyetleri, işletme giderleri ve POS komisyonlarını aynı dönem görünümünde birleştirir; gider dağılımı ve kayıt esasları gösterilir.

[Alış iadesi](alis-iadesi.md), mal girişine bağlı kısmi/tam ürün iadesi, stok düşümü, tedarikçi borcunun azalması, ödenmiş alımlarda geri alınacak tutar ve cari/stok geçmişiyle hazır. Ortalama stok maliyeti ile özgün alış tutarının farkı dönem sonucuna ayrıca yansır. [Tedarikçiden para iadesi](tedarikciden-para-iadesi.md), kasa/banka girişi, kalan alacak sınırı, net ödeme hesabı ve cari/hesap geçmişiyle hazır.

[Satış özeti ve PDF/yazdırma](satis-ozeti.md), müşteriye uygun ayrı veri sözleşmesi, güncel tahsilat/iade toplamları ve korumalı A4 görünümüyle hazır. Maliyet/kâr ve iç hesap bilgileri çıktıya aktarılmaz.

[Satış paylaşımı](satis-paylasimi.md) için tamamlanan sıra:

- [x] Sunucudan PNG görseli ve çok sayfalı PDF dosyası oluşturma/indirme.
- [x] Desteklenen telefonlarda dosya paylaşım menüsü; WhatsApp seçimi ve indirme alternatifi.
- [x] Giriş gerektirmeyen, sabit içerikli, 1/7/30 günlük ve iptal edilebilir müşteri bağlantısı; kopyalama ve yapılandırılmış yayın adresinde WhatsApp metni hazırlama.
- [x] Geçici HTTPS adresinden dış erişim; kullanıcının genel kontrolüne olumlu geri bildirim. Deneme kullanıcı isteğiyle kapatıldı.
- [ ] Kalıcı HTTPS yayını; telefon/tarayıcı bazında kayıtlı WhatsApp dosya paylaşımı ve kamera kabul senaryoları.

[CSV ile ürün ve cari içe aktarma](csv-ice-aktarma.md) sırası tamamlandı:

- [x] Ürün CSV şablonu, dosya yükleme ve tüm satırların önizlemesi.
- [x] Eksik alan, kod/barkod tekrarı, fiyat/vergi hassasiyeti ve mevcut kart çakışmalarının satır bazında gösterilmesi.
- [x] Kullanıcı onayından sonra atomik aktarım, kullanıcı izi ve kayıp yanıt sonrası güvenli tekrar.
- [x] Müşteri/tedarikçi CSV aktarımı; aynı cariye iki rol atanabilmesi.
- [x] 100. kayıttan sonraki ürün/carilerin listelerde ve satış seçimlerinde kullanılabilmesi.

Kart aktarımı stok veya açılış bakiyesi oluşturmaz. Stoklar mevcut mal girişi/sayım akışından girilir. `.xlsx` dosyasının doğrudan okunması ve mevcut kartların toplu güncellenmesi sonraki kapsamdır.

[Ürün/cari CSV dışa aktarma](csv-disa-aktarma.md) tamamlandı: tüm kartları kapsayan UTF-8 dosyası, içe aktarmayla ortak sütun düzeni, fiyat hassasiyetinin korunması, formül benzeri metinlerin korunması ve işletme sahibi yetkisi. İndirilen dosyanın başka işletmeye geri aktarımı tarayıcıda doğrulanır. Stok/bakiye ve belgeler ayrıca ele alınır.

[Satışta barkod](barkod.md) tamamlandı: mevcut ürünün barkodunu atama/değiştirme/kaldırma, çakışma ve kart sürümü kontrolü, elle/klavye okuyucusuyla giriş, tam barkodla aktif ürün bulma, güncel fiyat/vergi, aynı ürünün miktarını artırma ve yerel ZXing ile kamera okuma. Satış onayı korunur; kamera kapanışları, zaman aşımı ve geç gelen sonuçlar kontrol edilir. Sanal kamerada gerçek EAN-13 görseliyle çözümleme doğrulandı. Gerçek telefon, fiziksel okuyucu ve yayın/HTTPS denemesi pilot hazırlığında bekler.

[Vade takibi](vade-takibi.md) tamamlandı: yeni satışta isteğe bağlı tek vade, Türkiye gün sınırına göre geciken/bugün/7 gün/ileri/vadesiz sınıflandırması, tahsilat/iade/para iadesi sonrası kalan borç, tüm açık satışları kapsayan sayfalı liste ve genel bakış kartları. Satış detayı ve müşteri özeti vade tarihini taşır. Eski satışların vadesi boş kalır; sonradan vade atama/değiştirme/kaldırma, gerekçe, kullanıcı izi ve değiştirilemeyen geçmiş hazırdır. Liste ve güncel özet son vadeyi kullanır; önceki sabit paylaşımlar korunur.

[Tahsilat hatırlatması](tahsilat-hatirlatma.md) hazır: vade takibinden güncel kalan borç ve vadeyle düzenlenebilir mesaj, kopyalama, WhatsApp’ta kullanıcı tarafından alıcı seçimi ve isteğe bağlı güncel satış özeti bağlantısı. Yerelde bağlantısız mesaj kullanılabilir. [Cari iletişim bilgileri](cari-iletisim.md), ülke kodlu telefon/e-posta, owner düzenleme ve sürüm kontrolü, CSV uyumu ve kayıtlı numarayla WhatsApp yönlendirmesi tamamlandı. Sonraki kapsam: gerçek HTTPS yayını ve telefonda satış/paylaşım denemesi. Çek/senet durum değişiminin borç ve gerçek tahsilata etkisi ayrıca kararlaştırılmalıdır. Otomatik WhatsApp/SMS gönderimi henüz yoktur.

Ürün oluştururken başlangıç stoğu, maliyet ve tarih girişi de tamamlandı; açılış sayımı ürünle atomik kaydedilir ve tedarikçi borcu oluşturmaz. [Başlangıç stoğu](stok-sayimi.md).

[HTTPS yayın hazırlığı](https-yayin.md): açıkça tanımlı güvenilir proxy IP’leri, Production HSTS, yerel Release/SQL paketleme ve Linux Caddy/systemd örnekleri hazır. Kalıcı alan adı/sunucu henüz belirtilmedi. Geçici HTTPS dış erişim kontrolü yapıldı; kalıcı yayın ve cihaz bazlı pilot kabulü tamamlanmadı.

[Geçici HTTPS telefon denemesi](telefon-denemesi.md): resmi cloudflared aracının doğrulanmış yerel kurulumu, ayrı Production API, dış HTTPS sağlık kontrolü, Rider başlat/kapat yapılandırmaları ve güncel geçici müşteri bağlantısı adresi hazır. Gerçek tünelde giriş/HTTPS/CSRF kontrolleri doğrulandı. Kullanıcı genel kontrolü olumlu değerlendirdi ve deneme kapatıldı. WhatsApp/kamera için cihaz bazlı kabul sonuçları ayrıca kaydedilecek. Kalıcı yayın ayrı kapsamdır.

24 Ekim araştırmasının önerdiği ilk geliştirme paketi: mevcut ürün kartı/fiyat düzenleme → genel müşteriyle atomik peşin satış → iskonto/karma ödeme/taslak → kasiyer yetkileri → cari devir ve toplu tahsilat → fiyat hafızası/fiyat önerisi ve tahsilat çalışma listesi. İlk adım olan [ürün kartı/fiyat yönetimi](urun-karti-fiyat-yonetimi.md) tamamlandı: ad, kategori/marka, fiyat/KDV, değiştirilemeyen geçmiş, sürüm kontrolü ve arşivleme. [Genel Müşteri ve atomik peşin satış](pesin-satis.md) da tamamlandı: nakit/kart/banka hesabı, tam tahsilat, tek transaction ve güvenli tekrar. [Satır iskontosu](satir-iskontosu.md) tamamlandı: yüzde/tutar, neden, indirimli KDV/tahsilat ve kısmi iade. [Karma ödeme](karma-odeme.md) tamamlandı: aynı satışa birden fazla yöntem/hesap, tam tutar eşitliği, atomik kayıt ve güvenli tekrar. [Sepet taslağı/bekletme](sepet-taslagi.md) tamamlandı: tarayıcıda kapsamlı otomatik kayıt, geri yüklemede fiyat/stok kontrolü ve sabit işlem kimliği. [Kasiyer izinleri](kasiyer-yetkileri.md) tamamlandı: kendi satışlarına erişim, ayrı tahsilat/veresiye/iade/fiyat izinleri, iskonto sınırı ve gerekçeli değişiklik geçmişi. [Gün sonu kasa sayımı ve mutabakatı](gun-sonu-kasa-sayimi.md) tamamlandı: beklenen/sayılan nakit, gerekçeli fark, kullanıcı hareket özeti, sürüm kontrolü ve değiştirilemeyen yeniden sayım geçmişi. [Cari devir bakiyesi](cari-devir-bakiyesi.md) tamamlandı: müşteri/tedarikçi ayrımı, ters yönlü bakiyeler, gerekçeli fark düzeltmesi ve ekstre. [Toplu tahsilat ve açık kalemlere dağıtım](toplu-tahsilat.md) tamamlandı: tek ödeme, satış/devir payları, tek cari/hesap hareketi ve güvenli tekrar. [Son fiyat ve tekrar sepet](son-fiyat-ve-tekrar-sepet.md) tamamlandı: müşteri/ürün fiyat geçmişi, iskonto sonrası birim, yetkili fiyat uygulama ve güncel kart/stokla yeni taslak. Sonraki adım güncel alış maliyeti ve hedef marja göre fiyat kontrolü/önerisidir. Pilot yedek/geri yükleme, hesap kurtarma ve kalıcı yayın işleri paralel yürür. Ayrıntılı kabul ölçütleri [araştırma raporundadır](gelistirme-yol-haritasi-2026-10-24.md).
