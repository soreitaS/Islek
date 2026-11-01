# İşlek geliştirme takip listesi

Oluşturulma: **1 Kasım 2026**. Kaynak: [ürün yol haritası ve analiz](../../docs/gelistirme-yol-haritasi-2026-11-01.md).

Bu dosya bundan sonraki geliştirmelerin adım adım takip listesidir. Tamamlanan alt işlerde `[ ]` yerine `[x]` kullanılır. Bir paketin sonundaki **paket kabulü**, ilgili işler ve doğrulamalar tamamlandıktan sonra işaretlenir. Koşullu paketlerde ihtiyaç doğrulanmadıysa kutular açık kalır; erteleme gerekçesi karar kaydına yazılır.

Mevcut satış, stok, cari, kasa/banka/POS ve Blazor dönüşümü bu yeni listede tekrar yapılacak iş sayılmaz. Yeni ekranlarda mevcut Blazor tasarımı ve sunucu yetki kuralları korunur.

## Uygulama sırası

| Sıra | Paket | Başlama koşulu |
| --- | --- | --- |
| Hazırlık | A0 — Pilot hazırlığı | İlk gerçek müşteri verisi öncesinde tamamlanır; yerel geliştirmeyle birlikte ilerler |
| Erken araştırma | E0 — E-belge sağlayıcı seçimi | Hedef mükellef ve belge ihtiyaçları belirlenir |
| 1 | A1 — Günlük işletme özeti | İlk geliştirme paketi |
| 2 | A2 — Güncel alacak yaşlandırma | Açık satış ve devir kalemleri mutabakatı |
| 3 | A3 — Tahsilat çalışma listesi | A2 |
| 4 | A4 — Güvenli cari ekstre paylaşımı | A2 ve mevcut paylaşım altyapısı |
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

- [ ] Kartların adlarını ve hesaplama sözleşmesini belirle: satış, iade, net satış, müşteri tahsilatı ve para çıkışları.
- [ ] KDV dahil/hariç esasını, Türkiye gününü ve kullanılacak işlem tarihlerini tanımla.
- [ ] Müşteriye para iadesi, tedarikçi ödemesi, tedarikçiden para iadesi ve giderleri ayrı tanımla.
- [ ] Satış anı ve sonradan tahsilatı bir kez say; toplu tahsilat dağıtımlarını tekrar gelir sayma.
- [ ] Hesaplar arası transfer anaparasını işletme geliri/giderinden ayır.
- [ ] Tüm kayıtları kapsayan ve tutarlı veri görüntüsü kullanan sunucu sorgusunu/API'sini ekle.
- [ ] Owner yetkisini, tenant izolasyonunu ve finansal yanıtların önbellek politikasını uygula.

### Blazor ve doğrulama

- [ ] Mevcut Genel Bakış tasarımına günlük kartları ekle; stok/vade kartlarını koru.
- [ ] Kartlardan ilgili rapor veya listeye tarih filtresiyle geçiş sağla.
- [ ] Boş gün, yükleme, hata ve yeniden deneme durumlarını ekle.
- [ ] Kart adedi gösteriliyorsa ilk 100 kayıt yerine tam sunucu sayısını kullan.
- [ ] Gün sınırı, farklı günlerde satış/iade, karma ödeme ve toplu tahsilatı doğrula.
- [ ] 100'den fazla kayıtta toplamların eksiksizliğini ve mevcut raporlarla mutabakatını doğrula.
- [ ] Mobil görünümü ve yetkisiz kullanıcı erişimini kontrol et; kullanım rehberini güncelle.
- [ ] **A1 paket kabulü:** günlük kartlar doğru toplamlarla mevcut Genel Bakış'ta çalışıyor.

## 2. A2 — Müşteri bazlı güncel alacak yaşlandırma

- [ ] İlk sürümün bugünkü borcu raporladığını açıkça tanımla.
- [ ] Vadesi gelmemiş, bugün, 1–30, 31–60, 61–90, 90+ gün ve vadesiz gruplarını tanımla.
- [ ] Gecikmeyi satış tarihinden değil vade tarihinden hesapla.
- [ ] Kısmi tahsilat ve iadeler sonrası açık satış tutarını mevcut kayıtlarla hesapla.
- [ ] Müşteri devir açık kalemlerini dahil et; vadesiz devirleri ayrı göster.
- [ ] Ters bakiye/avans ve tedarikçi borcunu otomatik mahsup etme; ayrı gösterim kuralını belirle.
- [ ] Müşteri, açık kalem ve mevcut cari borç toplamları için mutabakat kur.
- [ ] Sunucuda müşteri arama, gecikme filtresi, sıralama ve sayfalama ekle.
- [ ] Genel toplamları liste sayfasından bağımsız hesapla.
- [ ] Owner erişimi ve tenant izolasyonunu uygula; kasiyere finansal toplam açma.
- [ ] Blazor müşteri yaşlandırma listesini ve açık kalem ayrıntısını ekle.
- [ ] Mevcut toplu tahsilat ekranına seçili müşteriyle geçiş ekle.
- [ ] Dilim sınırları, kısmi ödeme, iade, devir, vadesiz ve kapanmış borç senaryolarını doğrula.
- [ ] **A2 paket kabulü:** müşteri ve gecikme toplamları mevcut açık borçlarla mutabık.

### A2.1 — Geçmiş tarih itibarıyla yaşlandırma, sonraki teslim

- [ ] Geçmiş tarihli rapor talebini pilotta doğrula ve kapsama alma kararı ver.
- [ ] İşlem tarihi/kayıt zamanı ayrımını ve sonradan girilen hareket politikasını tanımla.
- [ ] Vade geçmişi, devir düzeltmeleri, ödeme ve iadelerden geçmiş bakiyenin kurulabilirliğini incele.
- [ ] Eksik geçmiş veri varsa gereken veri modelini veya desteklenecek tarih sınırını belirle.
- [ ] Tarih seçimi ve geçmiş bakiye hesaplamasını ayrı rapor olarak ekle.
- [ ] Rapor tarihinden sonraki ödeme/iade ve sonradan yapılan vade/devir düzeltmelerini doğrula.
- [ ] **A2.1 paket kabulü:** geçmiş rapor, o tarihin kurallarını kullanıyor; bugünkü bakiye eski tarihe taşınmıyor.

## 3. A3 — Tahsilat çalışma listesi ve ödeme sözü

- [ ] Müşteri görüşme notu, temas zamanı, ödeme sözü tutarı/tarihi ve sonraki takip alanlarını tasarla.
- [ ] Ödeme sözünü satış vadesinden ayrı sakla; gerekçeli değişiklik geçmişini tanımla.
- [ ] Not ve söz kayıtlarında yetki, sürüm çakışması ve tekrar istek davranışını uygula.
- [ ] Bugün aranacaklar, geciken sözler ve tamamlanan takipler filtrelerini ekle.
- [ ] Öncelik sırasını gecikme, tutar ve verilen sözle açıklanabilir biçimde oluştur.
- [ ] Müşteri ayrıntısında borç, temas geçmişi, söz ve sonraki işi birlikte göster.
- [ ] Tahsilat sonrası sözün karşılanma durumunu gerçek ödemelerle değerlendir; manuel sonuç kaydını ayrı tut.
- [ ] Listeden mevcut toplu tahsilat akışını aç.
- [ ] Güncel borçla hatırlatma hazırla; kopyalama ve WhatsApp yönlendirmesini kullan.
- [ ] WhatsApp açılması, kullanıcı gönderim beyanı ve sağlayıcı teslim durumunu birbirinden ayır.
- [ ] Söz değişikliği, kısmi ödeme, borcun kapanması ve farklı kullanıcıların eşzamanlı düzenlemesini doğrula.
- [ ] **A3 paket kabulü:** işletme sahibi kime, ne zaman ve hangi söz için döneceğini takip edebiliyor.

## 4. A4 — Güvenli cari ekstre bağlantısı

- [ ] Mevcut satış snapshot'ından ayrı cari paylaşım sözleşmesini belirle.
- [ ] Tek cari, tarih aralığı, açılış/kapanış bakiyesi ve gösterilecek hareketleri tanımla.
- [ ] Bağlantıda güncel bakiye olduğunu ve son hesaplama zamanını göster.
- [ ] Süreli, iptal edilebilir ve tahmin edilemez bağlantı oluştur; token'ı hash olarak sakla.
- [ ] İstek sınırı, erişim kaydı, token loglarını maskeleme ve önbellek engelini uygula.
- [ ] Maliyet, kâr, iç not ve diğer cari bilgilerini public veri sözleşmesinden çıkar.
- [ ] Hareket sayısı ve tarih kapsamını sınırla; büyük ekstre için kontrollü sayfalama ekle.
- [ ] Bağlantı oluşturma, kopyalama, WhatsApp'ta açma ve iptal ekranlarını ekle.
- [ ] Süresi dolan/iptal edilen bağlantı, tenant izolasyonu ve veri sızıntısı senaryolarını doğrula.
- [ ] Daha hassas portal erişimi için ek doğrulama gerekip gerekmediğini karar kaydına yaz.
- [ ] **A4 paket kabulü:** müşteri yalnız kendisine açılmış ekstreyi kapsamı ve süresi içinde görebiliyor.

## 5. A5 — Maliyet kontrolü ve toplu fiyat yönetimi

### Fiyat önerisi

- [ ] Güncel maliyet, satış fiyatı, hedef brüt marj ve önerilen fiyat sözleşmesini belirle.
- [ ] Brüt marj ile maliyet üzerine ekleme yüzdesini ayır; KDV esasını tutarlı uygula.
- [ ] Eksik/sıfır maliyette uyarı ver; güvenilir marj hesaplanmış gibi gösterme.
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
| — | — | Henüz yeni paket tamamlanmadı | — | — |
