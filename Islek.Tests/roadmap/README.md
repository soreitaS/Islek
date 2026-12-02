# İşlek geliştirme takip listesi

Oluşturulma: **1 Kasım 2026**. Kaynak: [ürün yol haritası ve analiz](../../docs/gelistirme-yol-haritasi-2026-11-01.md).

**A1, A2, A3 ve A4 tamamlandı.** Sıradaki ana paket A5 maliyet kontrolü ve toplu fiyat yönetimi. A2.1 geçmiş tarih itibarıyla yaşlandırma sonraki teslimde ele alınacak. [A4 paket kabulü](../../docs/guvenli-cari-ekstre-baglantisi.md#11-a4-paket-kabulü).

Bu dosya bundan sonraki geliştirmelerin adım adım takip listesidir. Tamamlanan alt işlerde `[ ]` yerine `[x]` kullanılır. Bir paketin sonundaki **paket kabulü**, ilgili işler ve doğrulamalar tamamlandıktan sonra işaretlenir. Koşullu paketlerde ihtiyaç doğrulanmadıysa kutular açık kalır; erteleme gerekçesi karar kaydına yazılır.

Mevcut satış, stok, cari, kasa/banka/POS ve Blazor dönüşümü bu yeni listede tekrar yapılacak iş sayılmaz. Yeni ekranlarda mevcut Blazor tasarımı ve sunucu yetki kuralları korunur.

## Uygulama sırası

| Sıra | Paket | Başlama koşulu |
| --- | --- | --- |
| Hazırlık | A0 — Pilot hazırlığı | İlk gerçek müşteri verisi öncesinde tamamlanır; yerel geliştirmeyle birlikte ilerler |
| Erken araştırma | E0 — E-belge sağlayıcı seçimi | Hedef mükellef ve belge ihtiyaçları belirlenir |
| 1 | A1 — Günlük işletme özeti | Tamamlandı; [son kabul](../../docs/gunluk-isletme-ozeti.md#87-a1-son-paket-kabulü) |
| 2 | A2 — Güncel alacak yaşlandırma | Tamamlandı; [paket kabulü](../../docs/musteri-alacak-yaslandirma.md#16-a2-senaryoları-ve-paket-kabulü) |
| 3 | A3 — Tahsilat çalışma listesi | Tamamlandı. [Paket kabulü](../../docs/tahsilat-calisma-listesi-ve-odeme-sozu.md#18-a3-senaryo-doğrulaması-ve-paket-kabulü) |
| 4 | A4 — Güvenli cari ekstre paylaşımı | Tamamlandı. [Paket kabulü](../../docs/guvenli-cari-ekstre-baglantisi.md#11-a4-paket-kabulü) |
| 5 | A5 — Maliyet ve toplu fiyat yönetimi | Mevcut fiyat geçmişi ve maliyet kayıtları |
| İhtiyaca göre öne | E1 — Giden e-Fatura/e-Arşiv | E0; pilotun belge gereksinimine göre sıra değişir |
| 6 | A6 — Mali müşavir dışa aktarımı | Müşavirin dosya biçimi onayı |
| Sonraki | A7–A12 — Talebe bağlı modüller | Pilot ihtiyaçları ve belirtilen bağımlılıklar |
| Sonraki dönem | A13 — Büyük entegrasyonlar | Her alt başlık için ayrı fizibilite ve kapsam kararı |
| Ücretli sürüm öncesi | T0 — Fiyatlandırma ve abonelik | Birim maliyet ve ödeme isteği doğrulaması |

Takvim ve efor, paket kapsamı netleşince belirlenir. E-belge olmadan hedef işletmenin iş akışı yürümüyorsa E1 öne alınır. E-belge tamamlanana kadar İşlek satış özeti resmî belge yerine sunulmaz; pilotun mevcut yasal belge süreci sürer.

## A0 — Pilot hazırlığı

### A0.1 Hedef kullanıcı ve pilot kapsamı

- [ ] İlk hedef sektörü seç; telefon aksesuarı/küçük perakende varsayımını görüşmelerle doğrula.
- [ ] 3–5 pilot işletme için satış, veresiye, tahsilat, iade ve gün sonu senaryolarını çıkar.
- [ ] Mevcut program/defter kullanımını, sorunları ve geçiş beklentilerini kaydet.
- [ ] Çek/senet, teklif, e-belge ve bağlantı kesintisi ihtiyaçlarını ayrı ayrı sorgula.
- [ ] Her pilotun resmî belge sürecini ve İşlek'in bu süreçteki sınırını belirle.
- [ ] Pilotun dahil/haric kapsamını, destek sorumlusunu ve geri bildirim kanalını yaz.

### A0.2 Hesap kurtarma

- [ ] E-posta gönderim sağlayıcısını, geliştirme/test ortamını ve sırların saklanmasını belirle.
- [ ] E-posta sahipliği doğrulama akışını ve Blazor ekranlarını ekle.
- [ ] Şifremi unuttum ve yeni parola belirleme ekranlarını ekle.
- [ ] Süreli ve tek kullanımlık token, hız sınırı ve hesap varlığını ifşa etmeyen yanıtları uygula.
- [ ] Parola değişimi sonrası mevcut oturumların davranışını belirle ve uygula.
- [ ] Kullanılmış/süresi dolmuş token, hatalı bağlantı, tekrar istek ve e-posta gönderim hatalarını doğrula.

### A0.3 Yayın ve işletim

- [ ] Alan adı, sunucu ve PostgreSQL barındırma düzenini seç.
- [ ] Mevcut yayın paketini hedef ortama uyarlayıp HTTPS ve güvenilir proxy ayarlarını doğrula.
- [ ] Veritabanı erişimini sınırla; uygulama sırlarını ve kalıcı Data Protection anahtarlarını yapılandır.
- [ ] Sağlık kontrolü, hata kaydı ve servis kesintisi bildirimi oluştur; loglarda sır ve müşteri verisini azalt.
- [ ] Sürüm güncelleme, geri dönüş ve destek müdahalesi adımlarını yaz.
- [ ] Gerçek telefonda giriş, satış, kamera barkod, WhatsApp, PNG/PDF ve müşteri bağlantısını dene.

### A0.4 Yedek ve geri yükleme

- [ ] Kabul edilebilir veri kaybını ve toparlanma süresini pilot için belirle.
- [ ] Veritabanı, gerekli anahtarlar ve saklanan belgeler için otomatik yedek planı kur.
- [ ] Yedek şifreleme, ayrı saklama alanı, erişim ve saklama süresini belirle.
- [ ] Yedek başarısızlığının fark edildiğini ve sorumluya bildirildiğini doğrula.
- [ ] Gerçekçi örnek iş verisiyle ayrı veritabanına geri yükleme tatbikatı yap.
- [ ] Geri yüklenen stok, cari ve hesap toplamlarını kaynakla karşılaştır; toparlanma süresini kaydet.

### A0.5 Veri ve kullanım koşulları

- [ ] İşlenen kişisel/ticari verileri ve kullanılan alt sağlayıcıları listele.
- [ ] Veri sorumlusu/işleyen rollerini, işleme dayanaklarını ve aydınlatmayı uzman görüşüyle netleştir.
- [ ] Saklama, imha, dışa aktarma ve kullanıcı başvurusu süreçlerini tanımla.
- [ ] Dış sağlayıcılara veri aktarımı ve gerekli sözleşme koşullarını değerlendir.
- [ ] **A0 paket kabulü:** hesap kurtarma, hedef ortam, telefon kontrolleri, geri yükleme ve pilot kullanım sınırları doğrulandı.

## E0 — E-belge sağlayıcı ve kapsam araştırması

- [ ] Pilotun mükellefiyetini ve gerekli belge türlerini mali müşavirle netleştir.
- [ ] 2–3 sağlayıcı adayı için belge türü bazında güncel yetkileri kontrol et.
- [ ] Sandbox, API belgeleri, kimlik doğrulama ve destek kanalını karşılaştır.
- [ ] Kontör, abonelik, kurulum, saklama ve destek ücretlerini yazılı kapsamla karşılaştır.
- [ ] Durum sorgulama, tekrar gönderim, webhook, iptal/itiraz ve belge dışa aktarımını incele.
- [ ] İlk sürümde desteklenecek ve engellenecek belge senaryolarını listele.
- [ ] Satıcı/cari vergi profilinde eksik alanları çıkar: unvan, VKN/TCKN, vergi dairesi, adres ve etiketler.
- [ ] Sağlayıcı seçimini, gerekçesini, maliyetini ve saklama sorumluluklarını karar kaydına yaz.
- [ ] Seçilen sağlayıcıda test erişimini hazırla; sırları depoya ekleme.
- [ ] **E0 paket kabulü:** sağlayıcı, test erişimi, ilk belge kapsamı ve gerçek ücretler belli.

## 1. A1 — Günlük işletme özeti

### İş kuralları ve API

- [x] Kartların adlarını ve hesaplama sözleşmesini belirle: satış, iade, net satış, müşteri tahsilatı ve para çıkışları. [Hesaplama sözleşmesi](../../docs/gunluk-isletme-ozeti.md).
- [x] KDV dahil/hariç esasını, Türkiye gününü ve kullanılacak işlem tarihlerini tanımla. [Alan/tarih eşlemesi ve doğrulama sözleşmesi](../../docs/gunluk-isletme-ozeti.md#61-alan-bazında-kdv-ve-tarih-eşlemesi).
- [x] Müşteriye para iadesi, tedarikçi ödemesi, tedarikçiden para iadesi ve giderleri ayrı tanımla. [Hareket sınıflandırması ve kabul örnekleri](../../docs/gunluk-isletme-ozeti.md#41-ödeme-ürün-iadesi-ve-gider-ayrımı).
- [x] Satış anı ve sonradan tahsilatı bir kez say; toplu tahsilat dağıtımlarını tekrar gelir sayma. [Kaynak seçimi, tek sayım kuralları ve kabul örnekleri](../../docs/gunluk-isletme-ozeti.md#31-kaynak-seçimi-ve-tek-sayım-kuralları). Sorguda uygulandı ve PostgreSQL testlerinde doğrulandı.
- [x] Hesaplar arası transfer anaparasını işletme geliri/giderinden ayır. [Transfer bacakları, komisyon ve mutabakat sözleşmesi](../../docs/gunluk-isletme-ozeti.md#51-transfer-anaparası-ve-komisyonun-sorguda-ayrılması). Sorguda uygulandı ve PostgreSQL testlerinde doğrulandı.
- [x] Tüm kayıtları kapsayan ve tutarlı veri görüntüsü kullanan sunucu sorgusunu/API'sini ekle. [Günlük özet API'si](../../docs/gunluk-isletme-ozeti.md#8-api-ve-doğrulama); 101 kayıt, tahsilat/iade/komisyon ve eşzamanlı yazma senaryoları gerçek PostgreSQL ile doğrulandı.
- [x] Owner yetkisini, tenant izolasyonunu ve finansal yanıtların önbellek politikasını uygula. [Güvenlik kontrolleri](../../docs/gunluk-isletme-ozeti.md#81-yetki-izolasyon-ve-önbellek-kabulü): güncel rol/aktif üyelik, dolu verilerle tenant geçişi, RLS ve 200/400/401/403 yanıtlarında `no-store` doğrulandı.

### Blazor ve doğrulama

- [x] Mevcut Genel Bakış tasarımına günlük kartları ekle; stok/vade kartlarını koru. [Blazor günlük kartları](../../docs/gunluk-isletme-ozeti.md#82-blazor-genel-bakış-kartları): beş kart, sunucu tarihi, mevcut kart stilleri ve bağımsız yükleme bağlandı.
- [x] Kartlardan ilgili rapor veya listeye tarih filtresiyle geçiş sağla. [Günlük kart ayrıntıları](../../docs/gunluk-isletme-ozeti.md#83-kartlardan-tarihli-ayrıntıya-geçiş): satış/iade/net satış aynı günlük raporu; tahsilat ve para çıkışları tarihli, sayfalı belge listesini açar. Başlangıç tarihi kartın API tarihidir.
- [x] Boş gün, yükleme, hata ve yeniden deneme durumlarını ekle. Boş gün sıfır; yükleme/hata sırasında eski tutarlar gizlenir. Günlük özet hatası stok/vade kartlarını engellemez; tarayıcıda doğrulandı.
- [x] Kart adedi gösteriliyorsa ilk 100 kayıt yerine tam sunucu sayısını kullan. [Tam kart sayımları](../../docs/gunluk-isletme-ozeti.md#84-ürün-ve-cari-kartlarının-tam-sayımı): ürün/müşteri/tedarikçi adetleri sunucuda sayılır; önizleme yalnız beş ürün yükler. 100 üzeri kayıt, çift rol, arşiv/Genel Müşteri, hata ve işletme değişimi doğrulandı.
- [x] Gün sınırı, farklı günlerde satış/iade, karma ödeme ve toplu tahsilatı doğrula. [Mali işlem tarihleri kabulü](../../docs/gunluk-isletme-ozeti.md#85-gün-sınırı-ve-farklı-işlem-tarihleri-kabulü): dolu kayıtlarla Türkiye gece yarısı, beş ayrı güne yayılan satış/tahsilat/iade, nakit+banka ve toplu tahsilat/devir payları doğrulandı. Rapor testleri 23/23 başarılı.
- [x] 100'den fazla kayıtta toplamların eksiksizliğini ve mevcut raporlarla mutabakatını doğrula. [Hacimli mali kayıt kabulü](../../docs/gunluk-isletme-ozeti.md#86-100-üzeri-mali-kayıt-ve-rapor-mutabakatı): 101'er kaynak belge, 404 para çıkışı, 50/100'lük sayfaların gerçek satır toplamları ve satış/kârlılık/hesap hareketi mutabakatı doğrulandı. 23 rapor testi başarılı.
- [x] Mobil görünümü ve yetkisiz kullanıcı erişimini kontrol et; kullanım rehberini güncelle. Chrome 1440/390/320 px, Employee/Cashier için kart/istek yokluğu, 403/işletme değişimi/çıkışta temizleme ve geciken yanıt doğrulandı. [Kullanım ve test rehberi](../../docs/gunluk-isletme-ozeti.md#82-blazor-genel-bakış-kartları).
- [x] **A1 paket kabulü:** günlük kartlar doğru toplamlarla mevcut Genel Bakış'ta çalışıyor. [Son kabul kanıtları](../../docs/gunluk-isletme-ozeti.md#87-a1-son-paket-kabulü): tam paket 327/327; günlük kartlar ve mevcut raporlar için iki Chrome akışı başarılı. Stok/vade kartları, tarihli ayrıntılar, rol/işletme sınırları ve mobil görünüm doğrulandı.

## 2. A2 — Müşteri bazlı güncel alacak yaşlandırma

- [x] İlk sürümün bugünkü borcu raporladığını açıkça tanımla. [Güncel borç kapsamı](../../docs/musteri-alacak-yaslandirma.md): rapor okunurken kesinleşmiş kayıtların pozitif açık satış/devir bakiyesi; Türkiye günü gecikmeye referans. İleri tarihli kesinleşmiş kayıtlar mevcut güncel hesaba dahil; geçmiş tarih kapanışı A2.1 kapsamında.
- [x] Vadesi gelmemiş, bugün, 1–30, 31–60, 61–90, 90+ gün ve vadesiz gruplarını tanımla. [Grup koşulları ve sınır örnekleri](../../docs/musteri-alacak-yaslandirma.md#6-vade-ve-gecikme-grupları): her açık kalem tek grupta; 90+ bu sözleşmede 91 gün ve üzeri; bugün vadeli/vadesiz geciken toplama dahil değil.
- [x] Gecikmeyi satış tarihinden değil vade tarihinden hesapla. [Güncel vade ve değişiklik etkileri](../../docs/musteri-alacak-yaslandirma.md#7-güncel-vadenin-seçimi-ve-değişikliklerin-etkisi): en yüksek revizyon, null ile vade kaldırma, takvim günü farkı ve yeniden gruplama kuralları kesinleştirildi. A2 sorgusunda uygulandı; en yüksek revizyon ve null ile vade kaldırma PostgreSQL testinde doğrulandı.
- [x] Kısmi tahsilat ve iadeler sonrası açık satış tutarını mevcut kayıtlarla hesapla. [Açık satış hesabı](../../docs/musteri-alacak-yaslandirma.md#8-kısmi-tahsilat-ve-iadeler-sonrası-açık-satış-hesabı): `max(0, satış − ürün iadesi − satış tahsilatları + para iadesi)`; toplu tahsilatın satış payı bir kez sayılır, geri ödenecek tutar ayrı korunur. A2 sorgusunda uygulandı; toplu tahsilat/iade/para iadesi PostgreSQL testinde doğrulandı.
- [x] Müşteri devir açık kalemlerini dahil et; vadesiz devirleri ayrı göster. [Müşteri devir sözleşmesi](../../docs/musteri-alacak-yaslandirma.md#9-müşteri-devir-açık-kalemi-ve-vadesiz-grup): bakiye son Customer revizyonundan, tahsilatlar ilk devir kimliğine bağlı paylardan; pozitif `B − C` kalanı Vadesiz grubuna bir kez eklenir. A2 sorgusu ve Blazor açık kalem ayrıntısında uygulandı.
- [x] Ters bakiye/avans ve tedarikçi borcunu otomatik mahsup etme; ayrı gösterim kuralını belirle. [Dört yönlü bakiye gösterimi](../../docs/musteri-alacak-yaslandirma.md#10-ters-bakiye-avans-ve-tedarikçi-tarafının-ayrı-gösterimi): yalnız pozitif müşteri alacağı yaşlandırılır; müşteri lehine tutar ve tedarikçi yönleri ayrı gösterilir. A2 sorgusu ve Blazor kartları dört yönü ayrı gösterir; avans/mahsup işlemi eklenmedi.
- [x] Müşteri, açık kalem ve mevcut cari borç toplamları için mutabakat kur. [Mutabakat sözleşmesi](../../docs/musteri-alacak-yaslandirma.md#11-açık-kalem-müşteri-toplamı-ve-cari-ekstre-mutabakatı): kalem/grup toplamı = pozitif müşteri alacağı; dört yönün işaretli toplamı = aynı snapshot/tarih kapsamındaki tam ekstre neti. [Yaşam döngüsü kabulünde](../../docs/musteri-alacak-yaslandirma.md#162-işlem-yaşam-döngüsü-mutabakatı) liste, ayrıntı, mevcut tahsilat açık kalemleri, tam cari ekstre kapanışı ve cari hareket toplamı her aşamada karşılaştırıldı. Ayrıntıda kalem/müşteri toplam farkı uyarısı var; ayrı bir canlı dört yönlü ekstre mutabakat durumu alanı eklenmedi.
- [x] Sunucuda müşteri arama, gecikme filtresi, sıralama ve sayfalama ekle. [API sözleşmesi](../../docs/musteri-alacak-yaslandirma.md#13-sunucu-sorgusu-ve-api): güncel kod/ad araması, yedi dilim ve toplu gecikme filtresi, dört sıralama seçeneği ve kararlı müşteri sayfalaması.
- [x] Genel toplamları liste sayfasından bağımsız hesapla. Arama/görünüm/filtre kapsamındaki bütün müşteriler SQL'de toplanır; 101 müşteri, sayfa dışı offset ve toplam-satır arasındaki eşzamanlı düzeltmede tek snapshot doğrulandı.
- [x] Owner erişimi ve tenant izolasyonunu uygula; kasiyere finansal toplam açma. TenantOwner/TenantAccess, 401/403/400 ve no-store; Employee, tüm satış izinleri açık Cashier, yabancı ve bağlamsız tenant kontrolleri API/PostgreSQL testlerinde doğrulandı.
- [x] Blazor müşteri yaşlandırma listesini ve açık kalem ayrıntısını ekle. **Genel bakış → Müşteri yaşlandırma → Açık kalemler**. [Kullanım ve doğrulama](../../docs/musteri-alacak-yaslandirma.md#14-blazor-listesi-ve-açık-kalem-ayrıntısı): 51 müşteride liste sayfalaması, 52 açık kalemde ayrıntı sayfalaması, filtreyi koruyarak dönüş, satış ayrıntısı, hata/yeniden deneme, 1440/390/320 px, geciken yanıt/işletme değişimi ve Employee/Cashier ekran kısıtları Chrome ile doğrulandı.
- [x] Mevcut toplu tahsilat ekranına seçili müşteriyle geçiş ekle. Müşteri satırı ve açık kalem ayrıntısında **Toplu tahsilat**; aktif/pozitif borçlu müşteriyle mevcut ekran açılır. Dönüşte toplamlar yenilenir, filtre/sayfa korunur. [Tahsilat geçişi ve kabul kanıtları](../../docs/musteri-alacak-yaslandirma.md#15-seçili-müşteriyle-toplu-tahsilata-geçiş): satış/devir dağıtımı, vazgeçme, kısmi/tam ödeme, yanıt kaybında tekrar kontrol ve farklı müşterinin bekleyen kaydından seçilen müşteriye dönüş Chrome'da doğrulandı. 12 odaklı PostgreSQL testi başarılı.
- [x] Dilim sınırları, kısmi ödeme, iade, devir, vadesiz ve kapanmış borç senaryolarını doğrula. [Kabul matrisi ve işlem adımları](../../docs/musteri-alacak-yaslandirma.md#16-a2-senaryoları-ve-paket-kabulü): 9 A2 PostgreSQL testi; negatif ilk devirden pozitife dönüş, son revizyon/ilk kimlik, ileri tarihli ödeme, ürün/para iadeleri, Türkiye gece yarısı, liste ve ayrıntı snapshot'ı, Owner yetki iptali dahil.
- [x] **A2 paket kabulü:** müşteri ve gecikme toplamları mevcut açık borçlarla mutabık. 4 Kasım 2026: **336 başarılı, 0 hatalı, 0 atlanan** tam .NET/PostgreSQL testi; iki Chrome akışı başarılı. Arama/filtre/sıralama/sayfalama, 1440/390/320 px, rol/işletme sınırı, mali toplamlar, tahsilat ve yanıt kaybı kurtarması doğrulandı. [Son kabul](../../docs/musteri-alacak-yaslandirma.md#163-son-kabul-sonucu).

### A2.1 — Geçmiş tarih itibarıyla yaşlandırma, sonraki teslim

- [ ] Geçmiş tarihli rapor talebini pilotta doğrula ve kapsama alma kararı ver.
- [ ] İşlem tarihi/kayıt zamanı ayrımını ve sonradan girilen hareket politikasını tanımla.
- [ ] Vade geçmişi, devir düzeltmeleri, ödeme ve iadelerden geçmiş bakiyenin kurulabilirliğini incele.
- [ ] Eksik geçmiş veri varsa gereken veri modelini veya desteklenecek tarih sınırını belirle.
- [ ] Tarih seçimi ve geçmiş bakiye hesaplamasını ayrı rapor olarak ekle.
- [ ] Rapor tarihinden sonraki ödeme/iade ve sonradan yapılan vade/devir düzeltmelerini doğrula.
- [ ] **A2.1 paket kabulü:** geçmiş rapor, o tarihin kurallarını kullanıyor; bugünkü bakiye eski tarihe taşınmıyor.

## 3. A3 — Tahsilat çalışma listesi ve ödeme sözü

- [x] Müşteri görüşme notu, temas zamanı, ödeme sözü tutarı/tarihi ve sonraki takip alanlarını tasarla. [A3 alan ve ilişki sözleşmesi](../../docs/tahsilat-calisma-listesi-ve-odeme-sozu.md): temas/not, müşteri bazlı söz ve takip işi ayrı; UTC temas/Türkiye takvim günü, tutar-tarih birlikteliği, tek etkin söz/açık takip, manuel tamamlama ve borçtan ayrım tanımlandı.
- [x] Ödeme sözünü satış vadesinden ayrı sakla; gerekçeli değişiklik geçmişini tanımla. [Ayrı saklama/geçmiş sözleşmesi](../../docs/tahsilat-calisma-listesi-ve-odeme-sozu.md#10-ödeme-sözünün-ayrı-saklanması-ve-gerekçeli-geçmişi): sabit söz kimliği, eklemeli revizyonlar, zorunlu gerekçe, düzeltme/erteleme/iptal/kapatma/yeni sözle değiştirme, tek etkin söz ve atomik yenileme tanımlandı. Satış vadesi ve mali hareketler değişmez. Fiziksel saklama/migration ve komutlar yetki uygulaması adımında eklendi.
- [x] Not ve söz kayıtlarında yetki, sürüm çakışması ve tekrar istek davranışını uygula. [Veri modeli/API ve doğrulama](../../docs/tahsilat-calisma-listesi-ve-odeme-sozu.md#11-veri-modeli-api-yetki-sürüm-ve-tekrar-istek-uygulaması): altı tablo, FORCE RLS/bileşik FK, tek etkin söz/açık takip, immutable geçmiş ve ertelenmiş başlık tutarlılığı, müşteri WorkVersion + kayıt revizyonu, kalıcı idempotency yanıtı, 201/200/400/401/403/404/409, cookie/CSRF ve güncel Owner kontrolü. 9 A3 testi ve toplam 345 test başarılı; yerel şema/rol izinleri uygulandı. Blazor bu adımın kapsamında değil.
- [x] Bugün aranacaklar, geciken sözler ve tamamlanan takipler filtrelerini ekle. Türkçe müşteri araması, sayfadan bağımsız iş ve müşteri sayımları, güncel A2 bakiye yönleri. Geciken söz filtresi günü geçmiş ve kalan tutarı pozitif olan etkin sözleri getirir. [İşletme çalışma listesi API'si](../../docs/tahsilat-calisma-listesi-ve-odeme-sozu.md#12-işletme-bazlı-çalışma-listesi-ve-filtreler).
- [x] Öncelik sırasını gecikme, tutar ve verilen sözle açıklanabilir biçimde oluştur. İş türü ve Türkiye gününe göre öncelik grubu belirlenir. Aynı grupta tarih, gecikmiş alacak, toplam alacak ve söz tutarı sırayı belirler. API satırda öncelik nedenini verir. [Sıralama kuralları ve doğrulama](../../docs/tahsilat-calisma-listesi-ve-odeme-sozu.md#124-açık-işlerin-öncelik-sırası).
- [x] Müşteri ayrıntısında borç, temas geçmişi, söz ve sonraki işi birlikte göster. İşletme sahibi müşteri kartındaki **Tahsilat takibi** düğmesiyle görünümü açar. [Kullanım ve doğrulama](../../docs/tahsilat-calisma-listesi-ve-odeme-sozu.md#13-cari-ayrıntısında-tahsilat-takibi).
- [x] Tahsilat sonrası sözün karşılanma durumunu gerçek ödemelerle değerlendir; manuel sonuç kaydını ayrı tut. Cari ayrıntısı ve çalışma listesi net tahsilattan karşılanan ve kalan tutarı hesaplar. Son manuel sonuç ayrı gösterilir. [Hesap kuralları ve doğrulama](../../docs/tahsilat-calisma-listesi-ve-odeme-sozu.md#14-ödeme-sözünün-tahsilatla-karşılanması).
- [x] Listeden mevcut toplu tahsilat akışını aç. **Genel bakış → Tahsilat çalışma listesi → Toplu tahsilat** seçili müşterinin mevcut tahsilat ekranını açar. Dönüşte arama ve filtre korunur, alacak ve söz tutarları yeniden okunur. [Kullanım ve doğrulama](../../docs/tahsilat-calisma-listesi-ve-odeme-sozu.md#15-çalışma-listesinden-toplu-tahsilat).
- [x] Güncel borçla hatırlatma hazırla; kopyalama ve WhatsApp yönlendirmesini kullan. Liste, seçili müşterinin bakiye ve telefonunu yeniden okuyup düzenlenebilir mesaj açar. [Kullanım ve doğrulama](../../docs/tahsilat-calisma-listesi-ve-odeme-sozu.md#16-güncel-borç-hatırlatması).
- [x] WhatsApp açılması, kullanıcı gönderim beyanı ve sağlayıcı teslim durumunu birbirinden ayır. Açma isteği ve “Gönderdim” beyanı kalıcı geçmişte ayrı zamanlarla tutulur. Sağlayıcı alanı “Teslim bilgisi yok” gösterir. Sağlayıcı entegrasyonu A10 kapsamındadır. [Hatırlatma geçmişi](../../docs/tahsilat-calisma-listesi-ve-odeme-sozu.md#17-whatsapp-hatırlatma-geçmişi).
- [x] Söz değişikliği, kısmi ödeme, borcun kapanması ve farklı kullanıcıların eşzamanlı düzenlemesini doğrula. İki yetkili kullanıcının aynı revizyona yazmasında tek değişiklik kabul edildi ve eski sürüm için güncel kaydı yükleme akışı doğrulandı.
- [x] **A3 paket kabulü.** İşletme sahibi kime, ne zaman ve hangi söz için döneceğini takip edebiliyor. 28 Kasım 2026'da 353 .NET/PostgreSQL testi ve iki Chrome akışı geçti. [Kabul senaryoları ve sonuçlar](../../docs/tahsilat-calisma-listesi-ve-odeme-sozu.md#18-a3-senaryo-doğrulaması-ve-paket-kabulü).

## 4. A4 — Güvenli cari ekstre bağlantısı

- [x] Mevcut satış snapshot'ından ayrı cari paylaşım sözleşmesini belirle. İşletme sahibi bağlantıyı tek cari ve sabit dönem kapsamıyla açar. Alıcı, kapsam içindeki canlı ekstreyi ayrı bir adres ve erişim kaydıyla görüntüler. [Paylaşım sözleşmesi ve kabul örnekleri](../../docs/guvenli-cari-ekstre-baglantisi.md#1-paylaşım-sözleşmesi).
- [x] Tek cari, tarih aralığı, açılış/kapanış bakiyesi ve gösterilecek hareketleri tanımla. Tek adlandırılmış cari, iki sınırı dahil sabit dönem, işlem tarihi esaslı bakiye hesabı ve on hareket türü belirlendi. [Kurallar ve kabul örnekleri](../../docs/guvenli-cari-ekstre-baglantisi.md#2-cari-kapsamı-dönem-bakiye-ve-hareketler).
- [x] Bugünkü bakiye, dönem kapanışı ve son hesaplama zamanının gösterim sözleşmesini belirle. Bugünkü bakiye Türkiye günü kesimiyle ayrı kartta, son hesaplama Türkiye saatiyle gösterilecek. [Gösterim kuralları ve kabul örnekleri](../../docs/guvenli-cari-ekstre-baglantisi.md#3-bugünkü-bakiye-ve-son-hesaplama-zamanı).
- [x] Süreli, iptal edilebilir ve tahmin edilemez bağlantı oluştur; token'ı hash olarak sakla. Owner yönetim uçları ve token doğrulayıcısı hazır. SHA-256 özeti saklanır ve ham token yalnız ilk oluşturma yanıtında görünür. [Bağlantı yönetimi ve doğrulama](../../docs/guvenli-cari-ekstre-baglantisi.md#4-bağlantı-oluşturma-son-geçerlilik-ve-iptal).
- [x] İstek sınırı, erişim kaydı, token loglarını maskeleme ve önbellek engelini uygula. Ekstre paylaşımı için bağımsız IP kotası, kalıcı erişim kaydı, uygulama ve Caddy log koruması ile önbelleksiz yanıtlar hazır. [Güvenlik ve erişim kaydı](../../docs/guvenli-cari-ekstre-baglantisi.md#5-paylaşım-erişimi-ve-log-koruması).
- [x] Alıcı veri sözleşmesini belirle. Maliyet, kâr, iç not, banka bilgisi ve diğer cariler izinli alan listesi dışında. [Alıcı alanları ve kabul örnekleri](../../docs/guvenli-cari-ekstre-baglantisi.md#6-alıcı-veri-sözleşmesi).
- [x] Hareket sayısı ve tarih kapsamını sınırla, büyük ekstre için kontrollü sayfalama ekle. Alıcı API’si 366 gün, 1.000 dönem hareketi ve sayfada 50 satır sınırını uygular. [Paylaşım ve sayfalama sınırları](../../docs/guvenli-cari-ekstre-baglantisi.md#7-paylaşım-sınırları-ve-sayfalama).
- [x] Bağlantı oluşturma, kopyalama, WhatsApp'ta açma ve iptal ekranlarını ekle. Alıcı sayfasında bugünkü bakiye, dönem kapanışı, son hesaplama zamanı ve sayfa gezinmesi hazır. [İşletme ve alıcı ekranları](../../docs/guvenli-cari-ekstre-baglantisi.md#8-işletme-ve-alıcı-ekranları).
- [x] Süresi dolan ve iptal edilen bağlantıları, işletme izolasyonunu ve alıcı JSON/HTML veri sınırlarını doğrula. 361 .NET/PostgreSQL testi ve Chrome ekstre akışı geçti. [Güvenlik senaryoları](../../docs/guvenli-cari-ekstre-baglantisi.md#9-süre-iptal-ve-veri-güvenliği-doğrulaması).
- [x] Hassas portal erişimi için ek doğrulama kararını kaydet. A4 sınırlı ekstre paylaşımında süreli bağlantı kullanılır. Hassas portal için doğrulanmış hesap ve çok faktörlü giriş gerekir. [Karar ve doğrulama ölçütleri](../../docs/guvenli-cari-ekstre-baglantisi.md#10-hassas-portal-erişimi-kararı).
- [x] **A4 paket kabulü.** Geçerli bağlantıyla yalnız bağlantının yetkilendirdiği ekstre görünür. 361 .NET/PostgreSQL testi, iki Chrome paylaşım akışı, EF model ve Caddy kontrolleri geçti. [Kabul sonuçları](../../docs/guvenli-cari-ekstre-baglantisi.md#11-a4-paket-kabulü).

## 5. A5 — Maliyet kontrolü ve toplu fiyat yönetimi

### Fiyat önerisi

- [x] Güncel maliyet, satış fiyatı, hedef brüt marj ve önerilen fiyat sözleşmesini belirle. Hareketli ortalama maliyet, KDV hariç karşılaştırma fiyatı ve hedef marj formülü belirlendi. [Hesaplama kuralları ve örnekler](../../docs/maliyet-ve-toplu-fiyat-yonetimi.md#1-fiyat-önerisi-hesaplama-sözleşmesi).
- [x] Brüt marj ile maliyet üzerine ekleme yüzdesini ayır ve KDV esasını belirle. İki yüzde KDV hariç hesaplanır. Kart fiyatı, kayıtlı KDV oranı ve fiyat tipiyle nete çevrilir. [Yüzde ve KDV kuralları](../../docs/maliyet-ve-toplu-fiyat-yonetimi.md#2-brüt-marj-maliyet-üzerine-ekleme-ve-kdv).
- [x] Eksik ve sıfır maliyet için uyarı ve öneri kurallarını belirle. Kayıtlı sıfır maliyet görünür, maliyetle hesaplanan yüzdeler ve hedef marj önerisi boş kalır. [Uyarılar ve kabul örnekleri](../../docs/maliyet-ve-toplu-fiyat-yonetimi.md#3-eksik-ve-sıfır-maliyet).
- [ ] Maliyet altı uyarısını yetkiye uygun göster; kasiyere alış fiyatını açma.

### Toplu değişiklik

- [ ] Kategori, marka ve ürün seçimiyle toplu fiyat önizlemesi ekle.
- [ ] Yüzde/tutar değişimi ve hedef marj seçeneklerinden ilk sürüm kapsamını belirle.
- [ ] Eski/yeni fiyatı, değişim oranını ve yetkili kullanıcıya marj etkisini göster.
- [ ] Güncellemeden önce onay ve gerekçe al; işlem kimliği ve sürüm kontrolünü uygula.
- [ ] Seçilen ürünlerden biri değiştiğinde tüm işlem/ürün bazlı davranışı açıkça tanımla.
- [ ] Uygulayan kullanıcıyı ve eski/yeni değerleri mevcut fiyat geçmişine yaz.
- [ ] Geri almayı geçmişi silmeden yeni fiyat değişikliği olarak uygula.
- [ ] Yuvarlama, geçersiz fiyat, eşzamanlı değişiklik, tekrar istek ve eski satışların korunmasını doğrula.
- [ ] **A5 paket kabulü:** fiyat değişimi önizleme, onay ve izlenebilir geçmişle tamamlanıyor.

## E1 — Tek sağlayıcıyla giden e-Fatura ve e-Arşiv

Bağımlılık: E0. Hedef işletmenin ihtiyacına göre A3–A5'ten önce yapılabilir.

### E1.1 Vergi profili ve belge taslağı

- [ ] İşletme ve cari vergi alanlarını doğrulamalarla ekle.
- [ ] Alıcı mükellefiyet sorgusunu ve belge türü seçimini sağlayıcı sözleşmesine göre uygula.
- [ ] Desteklenen satış/KDV/iskonto senaryolarının belge eşlemesini yap.
- [ ] Desteklenmeyen tevkifat, istisna ve ihracat gibi senaryoları açık hata ile engelle.
- [ ] Satıştan ayrı belge taslağı ve durum geçmişi modelini oluştur.
- [ ] Sağlayıcı sırlarını tenant bazında şifreli ve sınırlı erişimle sakla.

### E1.2 Güvenilir gönderim

- [ ] Outbox işleyicisi, tekrar deneme, hata takibi ve durum mutabakatı işlerini kur.
- [ ] Dış gönderimi satış transaction'ından ayır; mevcut stok/cari/tahsilat kaydını tekrar üretme.
- [ ] Belge kimliği ve sağlayıcı referansıyla mükerrer belgeyi önle.
- [ ] Timeout veya kayıp yanıtta yeniden göndermeden önce durumu sorgula.
- [ ] İletildi/kabul edildi/reddedildi gibi durumları belge türüne göre eşle.
- [ ] Webhook doğrulaması, tekrar ve sırası değişen bildirimlerin işlenmesini ekle.
- [ ] Kaçan bildirimler için periyodik sağlayıcı sorgusuyla mutabakat yap.

### E1.3 Belge yönetimi ve arayüz

- [ ] Resmî XML, imza/doğrulama verisi ve sağlayıcının resmî görüntüsünü sakla/göster.
- [ ] Satış özeti ile resmî belgeyi ekranda açıkça ayır.
- [ ] Belge önizleme, gönderme, durum, hata ve güvenli yeniden kontrol ekranlarını ekle.
- [ ] İptal/itiraz/iade kurallarını mali müşavir ve sağlayıcıyla netleştir; stok/cari ters hareketiyle ilişkilendir.
- [ ] Saklama süresi, dışa aktarma, yedek ve sağlayıcı değişiminde belge taşıma sürecini yaz.

### E1.4 Kabul

- [ ] Sandbox'ta standart e-Fatura ve e-Arşiv akışlarını tamamla.
- [ ] KDV/iskonto/yuvarlama ve sağlayıcı toplamlarını mevcut satışla karşılaştır.
- [ ] Timeout, servis yeniden başlama, mükerrer bildirim, ret ve iptal senaryolarını doğrula.
- [ ] Tenant izolasyonu ve belge/sır erişim yetkilerini doğrula.
- [ ] Sağlayıcı ve mali müşavirle örnek belge kabul kontrolünü tamamla.
- [ ] **E1 paket kabulü:** desteklenen belgeler mükerrer mali hareket veya resmî belge oluşturmadan yönetiliyor.

### E1.5 Gelen faturalar, sonraki teslim

- [ ] Gelen belge listesini, belge ayrıntısını ve sağlayıcıdan alma akışını ekle.
- [ ] Tedarikçi/ürün eşleştirme ve kullanıcı onaylı mal girişi taslağı oluştur.
- [ ] Daha önce işlenen belgeyi tekrar stok/borç kaydına dönüştürmeyi engelle.
- [ ] Kısmi eşleştirme, hatalı satır ve zaten mevcut mal girişiyle ilişkilendirmeyi doğrula.
- [ ] **E1.5 paket kabulü:** gelen faturalar onayla işleniyor; stok ve borç bir kez oluşuyor.

## 6. A6 — Mali müşavire dönem dışa aktarımı

- [ ] İlk müşavirle dosya biçimini ve gerekli sütunları örnek dosya üzerinden onayla.
- [ ] Satış, iade, tahsilat, gider ve POS komisyonunu ayrı kayıt türleriyle sun.
- [ ] E-belge varsa resmî belge kimliklerini ve durumlarını dahil et.
- [ ] Tarih aralığı, KDV ve tutar esasını dosyada açıkça belirt.
- [ ] Tam kayıtları kapsayan CSV/Excel çıktısı ve kontrol toplamları ekle.
- [ ] Dışa aktarımı Owner yetkisine bağla; erişim izini sakla.
- [ ] Müşavirin örnek dosyayı okuyabildiğini ve dönem toplamlarının mutabık olduğunu doğrula.
- [ ] Geriye tarihli değişiklik ihtiyacını değerlendir; gerekiyorsa tüm mali yazma uçlarını kapsayan dönem kilidi için ayrı kapsam çıkar.
- [ ] **A6 paket kabulü:** doğrulanmış biçimde dönem dosyası alınabiliyor; doğrulanmamış ürün entegrasyonu iddia edilmiyor.

## 7. A7 — Teklif yönetimi, ihtiyaç doğrulanırsa

- [ ] Pilotun teklif kullanımını doğrula; kapsam ve öncelik kararı al.
- [ ] Taslak, gönderildi, kabul, ret ve satışa dönüştü durumlarını tanımla.
- [ ] Teklif numarası, geçerlilik tarihi ve ürün/fiyat/KDV/iskonto taslağını ekle.
- [ ] Teklif kaydının stok ve cari hareketi üretmediğini koru.
- [ ] Teklif ekranı ve müşteriyle paylaşılacak çıktıyı ekle.
- [ ] Satışa dönüşümde güncel stok, fiyat ve yetkiyi yeniden doğrula; farkları kullanıcıya göster.
- [ ] Aynı teklifin ikinci kez satışa dönüşmesini engelle.
- [ ] **A7 paket kabulü:** teklif mevcut satış akışına güvenle dönüşüyor; önceki teklif korunuyor.

## 8. A8 — Çek ve senet, ihtiyaç doğrulanırsa

- [ ] Hedef işletmelerin çek/senet kullanımını ve örnek evrak akışlarını çıkar.
- [ ] Müşteriden/tedarikçiden evrak alma-verme ve borç kapanma kurallarını belirle.
- [ ] Portföy, ciro, bankaya teslim, tahsil, iade ve karşılıksız durumlarını tasarla.
- [ ] Evrak, vade, taraf, tutar ve durum geçmişi modelini ekle.
- [ ] Evrak teslimi ile nakit/banka tahsilatını ayrı tut; mükerrer borç kapatmayı önle.
- [ ] Liste, yaklaşan vade, ayrıntı ve gerekçeli durum değişikliği ekranlarını ekle.
- [ ] Kısmi işlem kapsamını ve desteklenmeyen durumları belirle.
- [ ] Tekrar istek, geçersiz durum geçişi, iade/karşılıksız ve cari/hesap mutabakatını doğrula.
- [ ] **A8 paket kabulü:** evrakın nerede olduğu ve mali etkisi tutarlı biçimde izleniyor.

## 9. A9 — Kurulabilir PWA ve bağlantı durumu

- [ ] Desteklenecek tarayıcı/telefonları ve kurulum kabul senaryolarını belirle.
- [ ] Manifest, uygulama ikonları ve ana ekrana ekleme desteğini ekle.
- [ ] Service worker'ın yalnız uygun statik kaynakları önbelleğe almasını sağla.
- [ ] Özel API yanıtlarını ve müşteri paylaşım belgelerini çevrimdışı önbellekten uzak tut.
- [ ] Yeni sürüm algılama, güncelleme bildirimi ve açık sepeti koruma davranışını tasarla.
- [ ] Bağlantı kesilince anlaşılır durum göster; henüz kesinleşmemiş işlemi satış tamamlandı diye gösterme.
- [ ] Mevcut taslakların kullanıcı/işletme kapsamını ve çıkış/hesap değişimi davranışını doğrula.
- [ ] Telefon kurulumu, sürüm değişimi, kesinti ve bağlantı geri dönüşünü dene.
- [ ] **A9 paket kabulü:** uygulama kurulabiliyor; bağlantı ve güncelleme durumu doğru gösteriliyor.

## 10. A10 — Otomatik WhatsApp bildirimleri, sağlayıcı koşullu

Bağımlılık: A3; resmî platform ve güvenilir arka plan işleri.

- [ ] Önce uygulama içi manuel hatırlatma kuyruğunu ve erteleme/iptal davranışını tamamla.
- [ ] Resmî WhatsApp Business Platform/sağlayıcı, işletme hesabı ve gönderici düzenini seç.
- [ ] Güncel platform kuralları, ücretler, alıcı izinleri ve mesaj şablonlarını doğrula.
- [ ] İzin/çıkış kayıtlarını ve mesaj almayı durdurma akışını ekle.
- [ ] Vade öncesi/sonrası takvimini ve gönderim sıklığı sınırlarını belirle.
- [ ] Gönderim anında güncel borcu kontrol et; kapanmış borca mesaj gönderme.
- [ ] Tekrar önleme, yeniden deneme, zamanlama ve başarısız iş takibini uygula.
- [ ] Sağlayıcı webhook'uyla gönderim/teslim/hata durumlarını doğrula.
- [ ] Manuel gönderim beyanı ile sağlayıcı durumlarını ayrı göster.
- [ ] Alıcı, içerik, ücret ve izin senaryolarını sağlayıcının test ortamında doğrula.
- [ ] **A10 paket kabulü:** otomasyon resmî kanal üzerinden izin ve teslim durumlarıyla izleniyor.

## 11. A11 — Banka mutabakatı ve ödeme bağlantısı, talebe bağlı

### A11.1 Banka hareketi dosyası

- [ ] İlk bankanın dosya biçimini gerçekçi örnekle belirle.
- [ ] Tarih, açıklama, tutar ve referans içe aktarma önizlemesi ekle.
- [ ] Mükerrer satır/dosya kontrolü ve işlem eşleştirme önerisi oluştur.
- [ ] Kullanıcı onayıyla mevcut tahsilat/ödeme/transfer kaydına bağla; kayıt türünü tahminle kesinleştirme.
- [ ] Eşleşmeyen, kısmi ve zaten kaydedilmiş hareketleri doğrula.
- [ ] **A11.1 paket kabulü:** banka dosyası mükerrer mali kayıt oluşturmadan mutabakata yardımcı oluyor.

### A11.2 API ve online ödeme

- [ ] Yetkili banka/ödeme sağlayıcısı, kapsam ve maliyeti belirle.
- [ ] Ödeme bağlantısını doğru cari, tutar ve para birimiyle ilişkilendir.
- [ ] Sağlayıcı imzasını ve ödeme durumunu sunucuda doğrula; tarayıcı dönüşünü tahsilat kanıtı sayma.
- [ ] Kısmi ödeme, komisyon, para iadesi ve mükerrer bildirim kurallarını uygula.
- [ ] Sağlayıcıyla periyodik ödeme mutabakatı ve hata çözüm ekranı ekle.
- [ ] Başarısız/yarım kalan ödeme, kayıp bildirim ve tekrar bildirim senaryolarını doğrula.
- [ ] **A11.2 paket kabulü:** yalnız doğrulanmış ödeme mevcut açık kalemlere bir kez işleniyor.

## 12. A12 — Sektörel stok geliştirmeleri, pilot koşullu

Her alt pakete yalnız pilot ihtiyacı doğrulandıktan sonra başlanır.

### A12.1 Karantina ve arızalı stok

- [ ] Satılabilir, arızalı/karantina ve hurda ayrımını tasarla.
- [ ] İadede stok durumunu seçme ve gerekçeli durum değişikliği ekle.
- [ ] Tedarikçiye gönderim ve sağlam stoğa dönüş hareketlerini tanımla.
- [ ] Satışın karantina miktarını kullanılabilir stok saymadığını doğrula.
- [ ] **A12.1 paket kabulü:** arızalı ürün satılabilir stoktan ayrı izleniyor.

### A12.2 Set ve uyumluluk

- [ ] Marka/model/uyumluluk ve ürün arama ihtiyacını doğrula.
- [ ] Satıcının girdiği uyumluluk etiketlerini ve arama filtrelerini ekle.
- [ ] Set bileşenleri ve hizmet satırlarını tanımla; setin stok davranışını belirle.
- [ ] Set fiyatı/iskonto/KDV dağılımını satış anında sabitle.
- [ ] Kısmi iade ve bileşen stoğu tutarlarını doğrula.
- [ ] **A12.2 paket kabulü:** set ve uyumluluk yanlış stok veya iade tutarı üretmeden çalışıyor.

### A12.3 Tedarik önerileri

- [ ] Yeterli satış geçmişi ve tedarik süresi verisinin bulunup bulunmadığını değerlendir.
- [ ] Net satış hızı, satılabilir stok ve tedarik süresini görünür kıl.
- [ ] Veri yetersizliğini ve tahmin sınırlarını göster.
- [ ] Kullanıcı onaylı öneri listesi oluştur; otomatik satın alma yapma.
- [ ] **A12.3 paket kabulü:** tedarik önerisinin dayanağı kullanıcı tarafından anlaşılabiliyor.

## 13. A13 — Sonraki dönem için ayrı projeler

### A13.1 Çevrimdışı kesin satış

- [ ] Kesintide satış ihtiyacını ve cihaz başına iş yükünü pilot verisiyle doğrula.
- [ ] Stok rezervasyonu, fiyat değişikliği, üyelik iptali ve çok cihaz çatışma politikasını belirle.
- [ ] Yerel komut kuyruğu, tekrar önleme, şifreleme/veri temizliği ve senkronizasyonu tasarla.
- [ ] Bekleyen, onaylanan ve reddedilen işlem durumlarını kullanıcıya açık göster.
- [ ] Çatışma çözümü, yeniden bağlanma ve sunucu mutabakatını ayrı prototipte doğrula.
- [ ] **A13.1 karar kapısı:** fizibilite ve kabul senaryoları onaylandı; ardından ayrıntılı uygulama listesi çıkar.

### A13.2 Pazaryeri ve e-ticaret

- [ ] İlk platformu gerçek talep ve entegrasyon maliyetine göre seç.
- [ ] Ürün eşleme, stok, sipariş, satış, iade, komisyon ve e-belge kapsamını çıkar.
- [ ] Çift kayıt, senkronizasyon gecikmesi ve stok çakışması kurallarını belirle.
- [ ] **A13.2 karar kapısı:** tek platform için uygulanabilir kapsam ve kabul senaryoları hazır.

### A13.3 Native mobil uygulama

- [ ] PWA'nın karşılamadığı somut cihaz veya kullanım ihtiyacını kaydet.
- [ ] Mobil teknoloji, dağıtım, güncelleme ve bakım maliyetini karşılaştır.
- [ ] **A13.3 karar kapısı:** native uygulamanın gerekli olduğu ve ilk kapsamı doğrulandı.

### A13.4 Fotoğraf/ses ve AI/OCR

- [ ] İlk kullanım senaryosunu seç: belge fotoğrafından veya sesten işlem taslağı.
- [ ] Sağlayıcı maliyeti, veri aktarımı ve kişisel/ticari veri koşullarını değerlendir.
- [ ] Belirsiz alanları işaretleyen ve kullanıcı onayı gerektiren prototip hazırla.
- [ ] Tutarları mevcut deterministik hesaplayıcıyla doğrula; AI çıktısını doğrudan mali kayıt yapma.
- [ ] **A13.4 karar kapısı:** doğruluk, süre kazancı ve maliyet pilot örneklerinde ölçüldü.

e-İrsaliye, e-SMM, üretim/BOM, saha satışı ve yazarkasa/ÖKC için talep doğrulanırsa ayrı analiz ve görev listesi hazırlanır; bu başlıkların varlığı geliştirme taahhüdü değildir.

## T0 — Fiyatlandırma ve ücretli sürüm

- [ ] İşletme başına belge, mesaj, depolama, PDF üretimi ve destek kullanımını ölç.
- [ ] Entegratör, barındırma, yedekleme ve ödeme sağlayıcı maliyetlerini çıkar.
- [ ] Pilotların ödeme isteğini ve ödeme yapmama gerekçelerini kaydet.
- [ ] Rakip fiyatlarını aynı KDV, ödeme dönemi, kullanıcı ve kullanım limitiyle karşılaştır.
- [ ] Plan, dahil kullanım, aşım ve iptal koşullarını birim maliyetle belirle.
- [ ] Abonelik yaşam döngüsü ve ödeme başarısızlığı/erişim politikasını tasarla.
- [ ] Kullanım ölçümü, faturalama ve müşteri veri dışa aktarımını ücretli sürüm kapsamına al.
- [ ] **T0 karar kapısı:** fiyat ve kapsam maliyet/veriyle destekleniyor; sınırsız kullanım varsayımına dayanmıyor.

## M0 — Pilot ölçümü ve öncelik gözden geçirme

- [ ] İlk kurulumdan ilk satışa kadar geçen süreyi ölç.
- [ ] Üç ürünlü satışta süre, adım ve hata sayısını ölç.
- [ ] Haftalık tekrar kullanım ve terk nedenlerini takip et.
- [ ] Tahsilat çalışma listesi kullanımı ve hatırlatma sonrası gerçek tahsilatı ölç.
- [ ] Açıklanamayan kasa farklarını, destek taleplerini ve işlem hatalarını kaydet.
- [ ] İlk ölçümlere göre iyileştirme hedeflerini belirle; hedefleri başarı sonucu gibi sunma.
- [ ] Pilot geri bildirimleriyle koşullu paketlerin sırasını güncelle.
- [ ] **M0 ilk değerlendirme:** ilk pilot dönemi sonuçları ve sonraki öncelikler karar kaydına yazıldı.

## Her paket için tamamlanma kuralı

Bir paketin kabul kutusunu işaretlemeden önce iş kuralları, gerekli API/Blazor değişiklikleri, uygun otomatik kontroller, mobil kullanım ve ilgili yetki/tenant kontrolleri tamamlanmış olmalı. Yapılan doğrulama ve bilinen sınırlar özellik rehberine yazılmalı. Sadece ekranın görünmesi veya isteğin başarılı dönmesi yeterli değildir. Dış sağlayıcı beklenen işlerde bağımlılık notu düşülür; tamamlandı işareti verilmez.

Bu takip dosyasının oluşturulması, içindeki özelliklerin uygulandığı veya sunucunun yayına alındığı anlamına gelmez.

## Karar ve tamamlama kaydı

Tamamlanan paketleri, ertelenen koşullu işleri ve öncelik değişikliklerini aşağıdaki tabloya ekle. Commit alanı yalnız gerçekten oluşturulduğunda doldurulur.

| Tarih | Paket | Karar / tamamlanan kapsam | Doğrulama veya rehber | Commit |
| --- | --- | --- | --- | --- |
| 2 Aralık 2026 | A4 / Paket kabulü | Güvenli cari ekstre paylaşımı tamamlandı. 361 test, Chrome ekstre ve satış paylaşımı, EF model ve Caddy kontrolleri geçti. Sıradaki ana paket A5. | [A4 paket kabulü](../../docs/guvenli-cari-ekstre-baglantisi.md#11-a4-paket-kabulü) | — |
| 2 Aralık 2026 | A4 / Hassas portal erişimi | A4 bağlantısı tek cari ve sabit dönem özeti için kullanılır. Portal erişimi doğrulanmış alıcı hesabı ve çok faktörlü giriş gerektirir. Hassas işlemlerde yeniden doğrulama istenir. | [A4 hassas portal kararı](../../docs/guvenli-cari-ekstre-baglantisi.md#10-hassas-portal-erişimi-kararı) | — |
| 1 Kasım 2026 | A1 / Kart sözleşmesi | İlk alt görev tamamlandı; A1 paketi ve API/UI geliştirmesi açık | [Kaynak kodla karşılaştırılmış hesaplama sözleşmesi](../../docs/gunluk-isletme-ozeti.md) | — |
| 1 Kasım 2026 | A1 / KDV ve tarih sözleşmesi | İkinci alt görev tamamlandı; alan bazlı tarihler, Türkiye günü ve tarih doğrulaması tanımlandı | [Sözleşme ve sonraki API testleri için kabul örnekleri](../../docs/gunluk-isletme-ozeti.md#6-gün-kapsam-ve-veri-tutarlılığı) | — |
| 1 Kasım 2026 | A1 / Ödeme, iade ve gider ayrımı | Üçüncü alt görev tamamlandı; kaynak belge/hareket eşlemesi, ayrıntı gösterimi ve kabul örnekleri tanımlandı | [Ödeme, ürün iadesi ve gider ayrımı](../../docs/gunluk-isletme-ozeti.md#41-ödeme-ürün-iadesi-ve-gider-ayrımı) | — |
| 1 Kasım 2026 | A1 / Tahsilat tek sayım sözleşmesi | Dördüncü alt görevin sorgu kuralları tamamlandı; iki bağımsız kaynak, dağıtım dışlama ve tekrar istek kabul örnekleri belirlendi. API uygulaması açık | [Tahsilat kaynak seçimi ve kabul örnekleri](../../docs/gunluk-isletme-ozeti.md#31-kaynak-seçimi-ve-tek-sayım-kuralları) | — |
| 1 Kasım 2026 | A1 / Transfer ayrımı sözleşmesi | Beşinci alt görevin kuralları tamamlandı; transfer anaparası dışlama, tek komisyon kaynağı ve mutabakat kabul örnekleri belirlendi. API uygulaması açık | [Transfer ayrımı ve kabul örnekleri](../../docs/gunluk-isletme-ozeti.md#51-transfer-anaparası-ve-komisyonun-sorguda-ayrılması) | — |
| 1 Kasım 2026 | A1 / Sunucu sorgusu ve API | Altıncı alt görev tamamlandı; günlük endpoint, Repeatable Read toplamları ve sekiz yeni PostgreSQL test senaryosu eklendi. Blazor kartları açık | [API ve doğrulama](../../docs/gunluk-isletme-ozeti.md#8-api-ve-doğrulama) | — |
| 1 Kasım 2026 | A1 / Yetki, izolasyon ve önbellek | Yedinci alt görev tamamlandı; üç güvenlik testi eklendi. Tenant API'lerinin erken erişim hataları da `no-store` kapsamında. Blazor kartları açık | [Güvenlik kabulü](../../docs/gunluk-isletme-ozeti.md#81-yetki-izolasyon-ve-önbellek-kabulü) | — |
| 1 Kasım 2026 | A1 / Blazor günlük kartları | Beş günlük kart mevcut tasarımla Genel Bakış'a eklendi. Boş/yükleme/hata/yeniden deneme, mobil ve rol/işletme güvenliği kabulü de tamamlandı. Tarih filtreli kart geçişleri açık | [Blazor kullanım ve tarayıcı doğrulaması](../../docs/gunluk-isletme-ozeti.md#82-blazor-genel-bakış-kartları) | — |
| 1 Kasım 2026 | A1 / Tarih filtreli kart geçişleri | Beş kart bağlandı; satış raporu seçili gün ve metrikle, para hareketleri tarih/sayfalama ile açılıyor. 323 test ve iki odaklı Chrome akışı başarılı | [Kartlardan ayrıntıya geçiş](../../docs/gunluk-isletme-ozeti.md#83-kartlardan-tarihli-ayrıntıya-geçiş) | — |
| 1 Kasım 2026 | A1 / Tam kart sayımları | Genel Bakış ürün/müşteri/tedarikçi adetleri liste sınırından ayrıldı. Üç PostgreSQL testi ve Chrome'da 113/102/101 adet, hata/yeniden deneme ve geciken yanıt kontrolü başarılı | [Kart sayımı ve kabul kuralları](../../docs/gunluk-isletme-ozeti.md#84-ürün-ve-cari-kartlarının-tam-sayımı) | — |
| 1 Kasım 2026 | A1 / Gün sınırı ve işlem tarihleri | Gece yarısı testleri dolu kayıtlarla güçlendirildi; beş ayrı gün, karma tahsilat ve satış/devir dağılımlı toplu tahsilat senaryosu eklendi. 23 rapor testi başarılı, atlanan yok | [Tarihli işlem kabul kanıtları](../../docs/gunluk-isletme-ozeti.md#85-gün-sınırı-ve-farklı-işlem-tarihleri-kabulü) | — |
| 1 Kasım 2026 | A1 / Hacimli mali kayıt mutabakatı | Mevcut hacim testi 101'er satış/iade/tahsilat/ödeme/gider/komisyon ve tedarikçi para iadesiyle genişletildi. 404 para çıkışında sayfa satırları ve rapor toplamları mutabık; 23 rapor testi başarılı | [100 üzeri mali kayıt kabulü](../../docs/gunluk-isletme-ozeti.md#86-100-üzeri-mali-kayıt-ve-rapor-mutabakatı) | — |
| 1 Kasım 2026 | A1 / Son paket kabulü | A1 tamamlandı. Güncel tam paket 327 başarılı, başarısız/atlanan yok; günlük özet ve mevcut rapor Chrome akışları başarılı. Sıradaki paket A2 | [A1 son kabul tutanağı](../../docs/gunluk-isletme-ozeti.md#87-a1-son-paket-kabulü) | — |
| 4 Kasım 2026 | A2 / Güncel borç kapsamı | İlk alt görev tamamlandı; güncel kayıtlı açık borç, Türkiye günü, ileri tarihli kayıtlar, müşteri/devir kapsamı ve tarihsel rapor sınırı tanımlandı. Yeni API/UI uygulanmadı | [A2 kapsam sözleşmesi](../../docs/musteri-alacak-yaslandirma.md) | — |
| 4 Kasım 2026 | A2 / Vade grupları | İkinci alt görev tamamlandı; yedi grup, 0/1/30/31/60/61/90/91 gün sınırları, müşteri/grup toplamları ve gün değişimi kuralları tanımlandı. Sorgu/API/UI açık | [Vade grupları ve kabul örnekleri](../../docs/musteri-alacak-yaslandirma.md#6-vade-ve-gecikme-grupları) | — |
| 4 Kasım 2026 | A2 / Güncel vade seçimi | Üçüncü alt görevin sözleşmesi tamamlandı; son revizyon, vade kaldırma/yeniden atama, gecikme ve eski komut tekrarının etkisi tanımlandı. A2 uygulaması açık | [Güncel vade sözleşmesi](../../docs/musteri-alacak-yaslandirma.md#7-güncel-vadenin-seçimi-ve-değişikliklerin-etkisi) | — |
| 4 Kasım 2026 | A2 / Açık satış hesabı | Dördüncü alt görevin sözleşmesi tamamlandı; kısmi tahsilat, toplu tahsilat satış payı, ürün/para iadesi ve satış bazında sıfırlama kuralları tanımlandı. Dokuz hesap örneği kontrol edildi; A2 sorgusu açık | [Tahsilat/iade sonrası satış borcu](../../docs/musteri-alacak-yaslandirma.md#8-kısmi-tahsilat-ve-iadeler-sonrası-açık-satış-hesabı) | — |
| 4 Kasım 2026 | A2 / Müşteri devir kalemi | Beşinci alt görevin sözleşmesi tamamlandı; ilk kayıt kimliği, son toplam bakiye, devir tahsilatları, düzeltme sınırı ve Vadesiz katkısı tanımlandı. A2 uygulaması açık | [Devir açık kalem hesabı](../../docs/musteri-alacak-yaslandirma.md#9-müşteri-devir-açık-kalemi-ve-vadesiz-grup) | — |
| 4 Kasım 2026 | A2 / Ters bakiye ve tedarikçi gösterimi | Altıncı alt görevin sözleşmesi tamamlandı; dört bakiye yönü, Diğer bakiyeler görünümü, belge bazlı işlem sınırları ve otomatik mahsup yasağı tanımlandı. A2 uygulaması açık | [Ayrı bakiye gösterimi](../../docs/musteri-alacak-yaslandirma.md#10-ters-bakiye-avans-ve-tedarikçi-tarafının-ayrı-gösterimi) | — |
| 4 Kasım 2026 | A2 / Kalem-müşteri-ekstre mutabakatı | Yedinci alt görevin sözleşmesi tamamlandı; kalem/grup/müşteri toplamları, dört yönlü ekstre eşitliği, aynı snapshot/tarih kapsamı ve hata durumu kuralları tanımlandı. A2 uygulaması açık | [Mutabakat kapsamı ve örneği](../../docs/musteri-alacak-yaslandirma.md#11-açık-kalem-müşteri-toplamı-ve-cari-ekstre-mutabakatı) | — |
