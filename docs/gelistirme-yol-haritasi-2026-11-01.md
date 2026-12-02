# İşlek ürün yol haritası

Plan **1 Kasım 2026’da** oluşturuldu ve **2 Aralık 2026’da** güncellendi. **A1, A2, A3 ve A4 tamamlandı. Sıradaki ana paket A5 maliyet kontrolü ve toplu fiyat yönetimi.** [24 Ekim planı](gelistirme-yol-haritasi-2026-10-24.md)

Adım adım checkbox takibi: [Islek.Tests/roadmap geliştirme listesi](../Islek.Tests/roadmap/README.md).

4 Kasım 2026: A2'nin sorgu/API, Blazor listesi/açık kalem ayrıntısı, mevcut toplu tahsilata geçiş ve [paket kabulü](musteri-alacak-yaslandirma.md#16-a2-senaryoları-ve-paket-kabulü) tamamlandı. Tam paket **336/336 test**, iki A2 Chrome akışı başarılı. A2.1 geçmiş tarih itibarıyla rapor ayrı teslimdir; A3'e geçilebilir.

28 Kasım 2026'da A3 paket kabulü tamamlandı. Söz değişikliği, kısmi tahsilat, borcun kapanması ve iki yetkili kullanıcının eşzamanlı düzenlemesi doğrulandı. 353 .NET/PostgreSQL testi ve iki Chrome akışı geçti. Sıradaki paket A4 güvenli cari ekstre bağlantısı. A2.1 sonraki teslimde ele alınacak. [A3 kabul sonuçları](tahsilat-calisma-listesi-ve-odeme-sozu.md#18-a3-senaryo-doğrulaması-ve-paket-kabulü).

İncelenen yeni kaynak: kullanıcının `Documents/islek-rakip-analizi-ve-strateji.md` dosyasındaki 30 Ekim tarihli analiz. Değerlendirme, mevcut kod ve özellik rehberleriyle karşılaştırıldı; kritik rakip ve platform iddiaları resmî kaynaklardan kontrol edildi. Ücretli rakip denemeleri ve esnaf görüşmeleri bu çalışmanın kapsamında yapılmadı.

## 1. Ürün yönü

Önerilen odak: **küçük perakendeci için hızlı satış, anlaşılır veresiye takibi ve WhatsApp üzerinden kullanıcı kontrollü paylaşım**. İlk sektör varsayımı telefon aksesuarı/küçük dükkân; kesin sektör seçimi pilot görüşmelerine bağlıdır.

Önerilen sıra: **günlük işletme özeti → müşteri bazlı yaşlandırma → tahsilat çalışma listesi → güvenli cari ekstre paylaşımı → maliyet ve toplu fiyat yönetimi**. Pilot hazırlığı ve e-belge sağlayıcı araştırması bu sırayla birlikte yürür. E-belge, hedef işletmenin İşlek'i kullanabilmesi için zorunlu bir ihtiyaçsa entegrasyon paketi öne alınır.

Farklılaşma hipotezi özellik sayısı değil, şu akışın az adımda tamamlanmasıdır: **satış yap → müşterinin kalan borcunu gör → hatırlatma hazırla → tahsilatı açık kalemlere dağıt**. Bunu rakiplere üstünlük olarak ilan etmeden önce pilotta ölçmeliyiz.

## 2. Rapordaki değerlendirmeleri nasıl güncelliyoruz?

| Rapordaki öneri veya iddia | Güncel değerlendirme | Plan kararı |
| --- | --- | --- |
| Vanilla JS arayüz geliştirmeyi zorlaştırıyor | Blazor WebAssembly dönüşümü ve ana adrese geçiş tamamlandı | Yeni ekranlar `Islek.Web` içinde; mevcut tasarım korunur |
| Günlük dashboard eksik | Genel bakış, stok uyarıları, güncel satış vade grupları ve dönem raporları var; günlük satış/tahsilat kartları eksik | Genel bakışı genişlet; ikinci dashboard oluşturma |
| Yaşlandırma eksik | Güncel satış vade takibi var; müşteri toplamı, gecikme dilimleri ve ödeme sözü yok | Mevcut vade ve tahsilat altyapısını genişlet |
| WhatsApp'tan veresiye paylaşımı yeni olacak | Satış özeti, hatırlatma, WhatsApp yönlendirme ve dosya paylaşımı hazır | Yeni değer: müşteri bazlı çalışma listesi ve cari ekstre bağlantısı |
| UUID ve IndexedDB sayesinde çevrimdışı satışa hazırız | Sepet taslakları ve tekrar önleme hazır; stok/üyelik/ödeme çatışmalarını çözmez | Kurulabilir PWA ile çevrimdışı kesin satışı ayır |
| RLS, append-only ve BigInt rakiplerde yok | Rakiplerin iç mimarisi bu araştırmayla bilinemez. Blazor tutar hesapları C# `decimal` kullanır | Güvenliği kendi doğrulamalarımızla anlat; rakip iç mimarisi hakkında üstünlük iddiası kullanma |
| Teklif ve stok sayımı rakiplerde bulunmuyor | Bizim Hesap resmî paket tablosunda teklif, yardımında stok sayımı yayımlıyor | Özellik matrisindeki kesin yok işaretlerini kaldır |
| Çek/senedi esnafın %60+'ı kullanıyor | Bu oran için doğrulanmış kaynak bulunmuyor | Pilot işletmelerin kullanımına göre önceliklendir |
| E-belge 12 günde, KVKK 2 günde biter | Sağlayıcı, belge türleri ve operasyon kapsamı netleşmeden takvim güvenilir değil | Küçük teslimatlar ve kabul kapıları kullan |
| 500–700 TL ve sınırsız kontörle rakiplerin yarı fiyatı | Fiyatlar, KDV, yıllık ödeme, belge limiti ve destek kapsamı eşitlenmeden kıyaslanamaz | Önce birim maliyet ve ödeme isteğini doğrula |

Rakip düzeltmelerinin dayanağı: [Bizim Hesap paket kapsamı](https://bizimhesap.com/fiyatlar), [stok sayımı yardım belgesi](https://destek.bizimhesap.com/portal/tr/kb/articles/toplu-olarak-stok-nas%C4%B1l-g%C3%BCncellenir). Bunlar özelliklerin ilan edildiğini gösterir; kalite veya kullanım hızı kıyaslaması değildir.

**Mevzuat ayrımı:** e-Fatura ile e-Arşiv aynı zorunluluk değildir; tek ciro eşiğinden bütün esnaflar için sonuç çıkarılmamalı. GİB'in 589 sayılı Tebliğ açıklamasında bile basit usul/işletme hesabı grupları için farklı geçiş tarihleri bulunuyor. Hedef işletmenin güncel yükümlülüğü, faaliyet ve mükellefiyet bilgileriyle mali müşavir tarafından doğrulanmalıdır. [GİB faaliyet raporu, PDF sayfa 83, 589 sayılı Tebliğ açıklaması](https://cdn.gib.gov.tr/api/gibportal-file/file/getFileResources?objectKey=arsiv%2Ffileadmin%2Ffaaliyetraporlari%2F2025%2F2025_faaliyet_raporu.pdf).

## 3. Tamamlanan temel

- [Blazor ekranları ve ana adrese geçiş](blazor-donusumu.md); ürün/cari kartları, barkod, CSV, başlangıç stoğu, stok sayımı ve uyarılar.
- Peşin/veresiye satış, iskonto, karma ödeme, sepet taslağı/bekletme, son fiyat/tekrar sepet, tahsilat, satış iadesi ve müşteriye para iadesi.
- Mal girişi, tedarikçi ödeme, alış iadesi ve tedarikçiden para iadesi.
- Cari ekstre, devir bakiyesi ve açık satış/devir kalemlerine toplu tahsilat dağıtımı.
- Kasa/banka/POS, transfer, POS komisyonu, kasa sayımı, işletme giderleri, satış raporu ve dönemsel kârlılık.
- Satış vadesi/geçmişi, güncel satış vade listesi, satış özeti bağlantısı, PNG/PDF ve kullanıcı tarafından WhatsApp paylaşımı.
- İşletme üyeliği, kasiyer izinleri, tenant izolasyonu ve mali hareketlerde tekrar önleme.

Yerel yayın paketi ve kontrol aracı hazır. **Kalıcı barındırma ve iş verili yedekten geri yükleme tatbikatı tamamlandı kabul edilmiyor.** Satış özeti resmî fatura değil. Taslak saklama, çevrimdışı kesinleşmiş satış değil.

## 4. Öncelik ve bağımlılık sırası

Boyutlar takvim taahhüdü değildir: **Küçük** mevcut raporu/ekranı genişletme; **Orta** yeni iş modeli ve birkaç ekran; **Büyük** dış sağlayıcı veya karmaşık senkronizasyon. Ayrıntılı tasarımdan sonra efor yeniden değerlendirilir. Tek geliştirici varsayımıyla aynı anda bir ana özellik paketi yürütülür; “paralel” işleri aynı gün bitirme sözü anlamına gelmez.

| Kimlik | İş paketi | Öncelik | Bağımlılık | Boyut |
| --- | --- | --- | --- | --- |
| A0 | Pilot kapsamı ve hazır olma koşulları | P0, ilk gerçek veri öncesi | Hedef işletmeler ve yayın kararı | Büyük, parçalara ayrılacak |
| E0 | E-belge sağlayıcı ve kapsam araştırması | P0, erken araştırma | Hedef mükellef profili | Orta |
| A1 | Günlük işletme özeti | P1, tamamlandı | [327 test ve Chrome akışlarıyla kabul](gunluk-isletme-ozeti.md#87-a1-son-paket-kabulü) | Küçük–orta |
| A2 | Müşteri bazlı güncel alacak yaşlandırma | P1 | Açık satış/devir tutarlarının mutabakatı | Orta |
| A3 | Tahsilat çalışma listesi ve ödeme sözü | P1 | A2 | Orta |
| A4 | Güvenli cari ekstre bağlantısı | P1 | A2; mevcut paylaşım temeli | Orta |
| A5 | Maliyet kontrolü ve toplu fiyat güncelleme | P1 | Mevcut ürün/fiyat geçmişi | Orta |
| E1 | Tek sağlayıcıyla giden e-Fatura/e-Arşiv | İhtiyaç kapısı; genel ticari sürüm için yüksek | E0, vergi profili, güvenilir arka plan işleri | Büyük |
| A6 | Mali müşavire dönem dışa aktarımı | P1, pilot geri bildirimiyle | Hedef dosya biçimi; e-belge varsa E1 eşlemesi | Orta |
| A7 | Tekliften satışa dönüşüm | P2; B2B talebi varsa öne | Mevcut satış hesapları | Orta |
| A8 | Çek/senet | P2; evrakla çalışan pilotta öne | Evrak yaşam döngüsü ve muhasebe kuralları | Büyük |
| A9 | Kurulabilir PWA ve bağlantı durumu | P2 | Yayın/önbellek/güncelleme politikası | Orta |
| A10 | Otomatik WhatsApp bildirimleri | P2, sağlayıcı koşullu | A3, resmî platform, izinler, arka plan işleri | Büyük |
| A11 | Banka mutabakatı ve ödeme bağlantısı | P2, talep koşullu | Dosya/API sağlayıcısı ve doğrulanmış ödeme akışı | Büyük |
| A12 | Sektörel stok geliştirmeleri | P2, pilot koşullu | Set/karantina/uyumluluk ihtiyacının doğrulanması | Orta–büyük |
| A13 | Çevrimdışı satış, pazaryeri, native uygulama, AI/OCR | Sonraki dönem | Kullanım verisi ve ayrı fizibilite | Büyük; her biri ayrı proje |

P0, yayın/araştırma koşuludur; A1'in yerelde geliştirilmesini engellemez. Hedef müşteri iki ayrı sistemde belge düzenleyemiyorsa E1, A3–A5'in önüne geçebilir. Pilot, mevcut yasal belge sürecini sürdürerek sınırlı operasyon testi yapabilir; İşlek e-belge yerine kullanılamaz.

## 5. İş paketlerinin teslim koşulları

### A0 — Pilot hazırlığı

- [ ] Tek sektör seçip 3–5 pilot işletme için gerçek satış, veresiye, belge ve kesinti senaryolarını çıkar. Ücret ödeme isteğini ve çek/senet ihtiyacını görüşmelerle doğrula.
- [ ] Şifre kurtarma, e-posta sahipliği doğrulama ve güvenli hesap kurtarma ekranlarını tamamla. Süreli/tek kullanımlık token, hız sınırı ve mevcut kullanıcıyı ifşa etmeyen yanıt kullan.
- [ ] Domain/HTTPS, kalıcı anahtarlar, sağlık/hata takibi, destek ve güncellemeden dönüş akışını hedef ortamda doğrula. Telefon kamera/WhatsApp/paylaşım kabul senaryolarını uygula.
- [ ] Otomatik DB ve gerekli anahtar/belge yedeklerini şifreli, erişimi sınırlı tut; ayrı DB'ye geri yükle ve stok/cari/hesap toplamlarını karşılaştır. Kabul edilebilir veri kaybı ve toparlanma süresini pilot sahibiyle belirle, ölçülen sonucu kaydet.
- [ ] Veri envanteri, aydınlatma, işleme dayanakları, veri sorumlusu/işleyen rolleri, saklama/imha ve alt sağlayıcı koşullarını belirle. KVKK'yı yalnız onay kutusu eklemek olarak ele alma. [KVKK veri güvenliği yükümlülükleri](https://www.kvkk.gov.tr/Icerik/2040/Veri-Guvenligine-Iliskin-Yukumlulukler).

**Çıkış:** yayın ve geri yükleme sonuçları kayıtlı; pilot işletmenin belge süreci ve destek sorumlusu belli. Bu belge yayın başlatma veya dış hizmet satın alma işlemi yapmaz.

### A1 — Günlük işletme özeti

Mevcut Genel Bakış tasarımı içinde işletme sahibine bugünün satışını, iadeyi, net satışı, müşteri tahsilatını ve para çıkışlarını göster. Mevcut vade/stok kartları aynı ekranda kalır; ayrıntı için ilgili liste açılır.

- [ ] Türkiye günü ve işlem tarihi kullanılır; satış, tahsilat ve kâr farklı başlıklardır. KDV dahil/dahil olmayan tutarın adı açıkça yazılır.
- [ ] Satış anı tahsilatları ve sonradan toplu tahsilatlar bir kez sayılır; dağıtım satırları tekrar toplanmaz. Müşteri para iadesi ve tedarikçiden gelen iade ayrı gösterilir. Hesaplar arası transfer işletme geliri/gideri sayılmaz.
- [ ] Kart toplamları ilk 100 kayıtla sınırlı değildir; tutarlı veri görüntüsünden hesaplanır. Ürün/cari kartı toplamı gösterilecekse tam sunucu sayısı kullanılır.
- [ ] Gün sınırı, boş gün, kısmi tahsilat, satış/iade farklı günlerde, karma ödeme, toplu tahsilat ve tenant/yetki senaryoları doğrulanır. Her kartın rakamı ilgili raporla mutabıktır.

**Çıkış:** işletme sahibi “bugün ne sattım, ne tahsil ettim, hangi para çıktı?” sorularını aynı ekranda cevaplar. Dönem sonucu vergi sonrası net kâr diye sunulmaz.

### A2 ve A3 — Veresiyeyi günlük iş listesine dönüştürme

- [x] A2 ilk teslimi **bugünkü** müşteri bazlı açık tutarları gösterir: vadesi gelmemiş, bugün, 1–30, 31–60, 61–90, 90+ gün gecikmiş ve vadesiz. Gecikme satış tarihinden değil vadeden hesaplanır. Son grup 91 gün ve üzeridir.
- [x] Kısmi ödeme ve iadeler doğru kalan tutarı verir; müşteri devir açık kalemleri kapsanır. Vadesi olmayan devirler yaşlandırılmış gibi gösterilmez. Ters yönlü bakiye/avans ve tedarikçi borcu kendiliğinden mahsup edilmez.
- [x] Müşteri toplamı = açık kalem toplamı = mevcut borç hesabıyla mutabakat. Liste sayfalansa da genel toplam değişmez. İlk sürümde Owner erişimi; kasiyere diğer satışlar ve finansal toplamlar açılmaz.
- [x] A3 görüşme notu, son temas, ödeme sözü tarihi ve tutarı, sonraki takip ve manuel tamamlandı kaydı ekler. Sözün karşılanması gerçek tahsilatlarla hesaplanır.
- [x] A2 listesinden ve açık kalem ayrıntısından mevcut toplu tahsilat ekranına seçili müşteriyle geçilir; aynı para için yeni bir kayıt yöntemi kurulmaz.
- [x] A3 öncelik sırası gecikme, tutar ve verilen sözle açıklanır.
- [x] Hatırlatma güncel bakiyeyle hazırlanır. WhatsApp'ı açma isteği ve kullanıcının gönderim beyanı ayrı kaydedilir. Sağlayıcı teslim verisi A10 kapsamında alınacak.

**Sonraki teslim:** geçmiş bir tarih itibarıyla yaşlandırma. Önce işlem tarihi/kayıt zamanı ayrımı, vade değişiklikleri, geçmiş devir düzeltmeleri ve sonradan girilen işlemler için yeniden kurma kuralları tasarlanır. Bugünkü kalan tutarı eski tarihe göre gruplamak tarihsel rapor değildir; gerekli geçmiş veri yoksa kapsam açıkça sınırlandırılır.

### A4 — Güvenli cari ekstre bağlantısı

**A4 paket kabulü 2 Aralık 2026’da tamamlandı.** 361 .NET/PostgreSQL testi, cari ekstre ve satış paylaşımı Chrome akışları, EF model ve Caddy kontrolleri geçti. [A4 son kabulü](guvenli-cari-ekstre-baglantisi.md#11-a4-paket-kabulü).

Canlı ekstreye erişim, cari ve dönem kapsamı, hareketler ve bakiye hesabı belirlendi. Bugünkü bakiye ile dönem kapanışı ayrı gösterilecek. Son hesaplama zamanı Türkiye saatiyle sunulacak. [A4 ekstre kuralları](guvenli-cari-ekstre-baglantisi.md#3-bugünkü-bakiye-ve-son-hesaplama-zamanı).

Süreli bağlantı oluşturma, durum listeleme, iptal ve token doğrulama hazır. [A4 bağlantı yönetimi](guvenli-cari-ekstre-baglantisi.md#4-bağlantı-oluşturma-son-geçerlilik-ve-iptal).

İstek kotası, erişim geçmişi, token maskeleme ve önbellek koruması doğrulandı. [A4 paylaşım erişimi](guvenli-cari-ekstre-baglantisi.md#5-paylaşım-erişimi-ve-log-koruması).

Alıcının görebileceği alanlar belirlendi. Dönem özeti, bugünkü bakiye ve hareketler ayrı bir alıcı veri modeli kullanacak. [A4 alıcı veri sözleşmesi](guvenli-cari-ekstre-baglantisi.md#6-alıcı-veri-sözleşmesi).

Alıcı API’si 366 gün ve 1.000 hareket sınırını, 50 satırlık sayfaları ve izinli alan listesini uygular. [A4 sayfalama](guvenli-cari-ekstre-baglantisi.md#7-paylaşım-sınırları-ve-sayfalama).

- [x] Satış özetinden bağımsız olarak tek carinin sınırlandırılmış ekstresi paylaşılır. Bugünkü bakiye, son hesaplama zamanı ve dönem kapsamı görünür.
- [x] Süre, iptal, tahmin edilemez token, token özeti, istek sınırı ve erişim kaydı uygulanır. Hassas portal ayrı teslimde doğrulanmış hesap ve çok faktörlü giriş gerektirir. [Erişim kararı](guvenli-cari-ekstre-baglantisi.md#10-hassas-portal-erişimi-kararı)
- [x] Alıcı veri modeli izinli ekstre alanlarını kullanır. Paylaşım yanıtları önbelleksizdir ve loglarda token maskelenir.
- [x] WhatsApp yönlendirmesi kullanıcı kontrollü paylaşım akışını kullanır.

### A5 — Maliyet ve toplu fiyat yönetimi

İlk fiyat önerisi için güncel kayıtlı stok maliyeti, mevcut satış fiyatı ve hedef brüt marjın hesaplama sözleşmesi belirlendi. [A5 fiyat önerisi sözleşmesi](maliyet-ve-toplu-fiyat-yonetimi.md#1-fiyat-önerisi-hesaplama-sözleşmesi).

- [ ] Güncel kayıtlı maliyet, mevcut fiyat, hedef brüt marj ve önerilen fiyat gösterilir. Marj ile maliyet üzerine ekleme yüzdesi karıştırılmaz; KDV esası tutarlıdır.
- [ ] Kategori/marka/ürün seçiminde eski–yeni fiyat önizlenir; onaydan önce kayıt oluşmaz. Eşzamanlı fiyat değişmişse eski önizleme uygulanmaz.
- [ ] Gerekçe, uygulayan ve fiyat geçmişi saklanır; eski satış/iade snapshot'ları değişmez. Geri alma, geçmişi silmek yerine yeni bir fiyat değişikliği oluşturur.
- [ ] Maliyet eksik/sıfırsa güvenilir marj önerisi verilmez. Maliyet altı uyarısı mevcut yetki sınırını korur; kasiyere alış fiyatı sızdırılmaz.

Dövizden otomatik fiyat kararı sonraki kapsamdır; önce ürünün referans para birimi ve kur/maliyet politikası belirlenir.

### E0 ve E1 — E-belge

E0'da 2–3 adayın belge türü izinleri, sandbox, kimlik doğrulama, API sürümü, durum sorgusu, iptal/itiraz, saklama/dışa aktarım, destek ve gerçek maliyetleri karşılaştırılır. Rapordaki şirket eşleştirmeleri ve “hepsi REST” varsayımı doğrulanmış kabul edilmez. [GİB e-Fatura yetkili entegratör listesi](https://ebelge.gib.gov.tr/efaturaozelentegratorlerlistesi.html); e-Arşiv yetkisi ayrıca kontrol edilir. [İzibiz geliştirici portalı](https://dev.izibiz.com.tr/) incelenebilen bir adaydır; sağlayıcı seçilmiş değildir.

- [ ] E0 çıkışı: seçilen sağlayıcı, yazılı ücret/kapsam, test ortamına erişim ve desteklenen ilk belge senaryoları belli. İşletme ve cari vergi profili gereksinimleri çıkarılmış: unvan, VKN/TCKN, vergi dairesi, adres ve gerekli etiketler.
- [ ] E1 önce **tek sağlayıcıyla giden e-Fatura/e-Arşiv** sunar. Standart satış, alıcı türü ve vergiler doğrulanır. Tevkifat/istisna/ihracat gibi desteklenmeyen senaryolar sessizce standart belgeye çevrilmez; açıkça engellenir.
- [ ] Satışın mali/stok kaydıyla e-belge gönderim yaşam döngüsü ayrı tutulur. Gönderim ağ çağrısı satış transaction'ının içinde bekletilmez; güvenilir outbox işleyicisi, tekrar deneme ve mutabakat işi kurulur. Mevcut outbox tabloları tek başına çalışan dağıtıcı değildir.
- [ ] Belge kimliği ve sağlayıcı referansı sabittir. Timeout/yanıt kaybında durum sorgulanır; kör yeniden gönderimle ikinci resmî belge oluşmaz. Sağlayıcının isteği alması, resmî kabul/teslimle aynı durum değildir.
- [ ] Sağlayıcı durumları belge türüne göre eşlenir; webhook doğrulanır, tekrar/sıra dışı bildirimler tutarlı işlenir; sorgulamayla kaçan bildirimler tamamlanır.
- [ ] Resmî XML, imza/doğrulama bilgileri, durum geçmişi ve sağlayıcının resmî görüntüsü korunur. Mevcut Playwright satış özeti resmî belge üretimi diye sunulmaz.
- [ ] Tenant'a ait sağlayıcı sırları şifreli ve erişimi sınırlı saklanır; mali mühür özel anahtarı/PIN'i uygulamanın normal ayar alanı yapılmaz. Saklama süreleri ve tarafların sorumlulukları belge türü/mevzuat/sözleşmeyle belirlenir; “entegratör her şeyi 10 yıl saklıyor” varsayılmaz.
- [ ] İptal/iade orijinal satışı silmez; resmî belge süreciyle stok/cari ters hareketinin ilişkisi tanımlanır. Başarısız gönderim ikinci stok veya tahsilat hareketi üretmez.
- [ ] Kabul: sandbox'ta standart gönderim, yetkisiz erişim, timeout, yeniden başlatma, mükerrer bildirim, ret/iptal ve tutar/KDV/iskonto kuruş farkları denenir. Üretim kullanımından önce entegratör ve mali müşavirle örnek belge akışı doğrulanır.

Gelen faturalar sonraki teslimdir: tedarikçi/ürün eşleştirme ve kullanıcı onayından sonra mevcut mal girişine bağlanır. Faturanın gelmesi kendiliğinden ikinci stok veya borç kaydı oluşturmaz. e-İrsaliye ve e-SMM ayrıca ihtiyaçlandırılır.

### A6–A13 — Koşula bağlı devam işleri

- **Mali müşavir aktarımı:** hedef müşavirle CSV/Excel sütunları ve dönem toplamlarını doğrula; satış, iade, tahsilat, gider, komisyon ve resmî belge referanslarını ayır. Biçim doğrulanmadan Luca/Zirve entegrasyonu adı kullanma. Önceki döneme geriye tarihli yazma ihtiyacı varsa tüm mali uçları kapsayan dönem kilidi/yeniden açma kuralını ayrı paket olarak tasarla.
- **Teklif:** taslak → gönderildi → kabul/ret → satışa dönüşüm. Teklif stok/cari hareketi üretmez; dönüşümde fiyat, stok, yetki yeniden kontrol edilir ve ikinci dönüşüm engellenir.
- **Çek/senet:** portföy, ciro, tahsil, iade/karşılıksız, vade ve kısmi işlemler tanımlanır. Evrak teslim alma ile bankaya para girmesi farklı olaylardır; müşteri/tedarikçi borcunun hangi aşamada kapanacağı önceden kararlaştırılır.
- **PWA:** önce kurulum, yeni sürüm/güncelleme ve bağlantı göstergesi; sonra çevrimdışı taslak. Özel API yanıtlarını ve paylaşım belgelerini service worker önbelleğine koyma. Kullanıcı/işletme değişiminde saklanan verinin kapsamı korunur. Kesin satış kuyruğu ayrı fizibilite ister: iptal edilmiş üyelik, değişen fiyat, yetersiz stok, çakışma, kullanıcıya sonuç ve mutabakat çözülmeden “offline satış tamamlandı” gösterilmez.
- **Otomatik WhatsApp:** önce uygulama içinde hatırlatma kuyruğu; kullanıcı manuel gönderir. Otomatik dış gönderimde resmî Business Platform, alıcı izin/çıkış yönetimi, uygun mesaj şablonu, ücret, gönderim/teslim durumları ve tekrar önleme gerekir. Açık WhatsApp Web oturumu otomatik gönderim altyapısı değildir. Platformun 24 saat dışındaki mesajlarında onaylı şablon kuralları bulunur. [WhatsApp Business politikası](https://business.whatsapp.com/policy).
- **Banka/ödeme:** önce banka hareketi dosyasıyla kullanıcı onaylı eşleştirme; sonra yetkili sağlayıcı API'si. Ödeme bağlantısında tutar/para birimi/imzalı bildirim sağlayıcıdan doğrulanır; tarayıcı dönüş sayfası tahsilat kaydetmez. Kısmi ödeme, ücret, iade ve mükerrer bildirim mutabakatı gerekir.
- **Sektörel stok:** pilot doğrularsa karantina/arızalı stok, set/bileşen, marka-model uyumluluğu ve tedarik önerileri. Öneri için yeterli satış geçmişi yoksa tahmin varmış gibi sunulmaz.
- **Pazaryeri/native/AI:** önce kullanım ihtiyacı ve destek maliyeti. AI fotoğraf/ses girişinde kullanıcı onaylı taslak üretir; mali kayıtlar mevcut deterministik hesaplamadan geçer. Dışarı aktarılacak kişisel/ticari veri ayrıca değerlendirilir.

## 6. Fiyatlandırma ve pilot ölçümü

500–700 TL, sınırsız kontör veya rakibin yarı fiyatı şu aşamada ürün taahhüdü değildir. Fiyat kararından önce işletme başına belge ve mesaj kullanımı, entegratör/altyapı/yedekleme, PDF üretimi, destek ve ödeme maliyetleri çıkarılır. Rakip kıyası aynı KDV, ödeme dönemi, kullanıcı ve belge kotasıyla yapılır. Abonelik ve dahil kullanım limitleri bu hesapla belirlenir. Ücretli sürüm öncesinde plan/abonelik, kullanım ölçümü ve başarısız ödeme/erişim politikasının da ayrı ticari paket olarak tasarlanması gerekir.

Pilot ölçümleri: ilk kurulumdan ilk satışa süre; üç ürünlü satışın adım/süre/hata sayısı; haftalık tekrar kullanım; tahsilat çalışma listesinin kullanımı; hatırlatma sonrası gerçek tahsilat; açıklanamayan kasa farkları; destek ihtiyacı ve ödeme isteği. Önce başlangıç değeri ölçülür, sonra hedef konur. WhatsApp'ın açılması gönderim veya tahsilat ölçümü değildir. Mükerrer mali kayıt ve tenant veri sızıntısında hedef sıfırdır.

## 7. İlk iki teslim

1. **Günlük işletme özeti:** metrik sözleşmesi → sunucu toplamları → mevcut Blazor Genel Bakış kartları → rapor mutabakatı ve yetki testleri. Mevcut tasarım korunur.
2. **Müşteri bazlı güncel yaşlandırma:** açık kalem/devir mutabakatı → müşteri grupları ve toplamlar → filtreli Blazor liste → mevcut toplu tahsilata geçiş. Ödeme sözü ve çalışma listesi bunun ardından gelir.

Bu iki teslim sürerken A0 pilot gereksinimleri ve E0 sağlayıcı karşılaştırması netleştirilir. E-belge gerçek kullanım için engelse ikinci teslimden önce öncelik yeniden değerlendirilir. Bu turdaki çıktı analiz ve yol haritasıdır; yeni özellik, yayın, dış hesap açma veya commit/push yapılmadı.
