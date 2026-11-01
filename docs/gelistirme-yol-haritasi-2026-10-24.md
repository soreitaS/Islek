# İşlek — geliştirme sırası, rekabet araştırması ve farklılaşma önerisi

> Güncel geliştirme sırası: [1 Kasım 2026 ürün yol haritası](gelistirme-yol-haritasi-2026-11-01.md). Bu belge 24 Ekim araştırmasını ve sonraki tamamlama notlarını tarihsel olarak korur; aşağıdaki mevcut durum tablosu bugünkü kapsam değildir.

Tarih: **24 Ekim 2026**. Durum: **araştırma ve öneri**; araştırma sonrasında ilk paket [ürün kartı/fiyat yönetimi](urun-karti-fiyat-yonetimi.md) tamamlandı. İkinci paket [Genel Müşteri ve atomik peşin satış](pesin-satis.md) da tamamlandı. Diğer iş paketleri öneri durumundadır. Bölüm 3 araştırma anındaki durumu anlatır.

## 1. Karar özeti

Önerilen ürün yönü: **telefondan hızlı satış yapan, müşterinin geçmiş fiyatını hatırlatan, fiyat kararında güncel maliyeti gösteren ve tahsilat işlerini sıraya koyan küçük dükkân uygulaması**.

İlk müşteri grubu için mevcut rapordaki **telefon aksesuarı / küçük perakende** örneği çalışma varsayımıdır. Hedef sektör henüz müşteri görüşmeleriyle doğrulanmadı. Genel esnaf, toptancı veya teknik servis seçilirse aşağıdaki sıra değişebilir.

İlk geliştirme önerisi: **ürün kartında düzenleme/fiyat yönetimi**, ardından **genel müşteriyle peşin satış ve satış anında tahsilat**. Sonraki fark yaratma paketi **müşterinin son fiyatı + fiyat güncelleme önizlemesi + tahsilat çalışma listesi** olsun. Her yeni modülü aynı anda açmayalım; ilk pilotta en çok tekrarlanan üç işi ölçelim.

## 2. İnceleme yöntemi ve sınırları

İncelenen yerel kaynaklar: ilk analiz raporu (Downloads altındaki özgün Markdown), [proje başlangıcı](proje-baslangici.md), özellik rehberleri ve güncel domain/API kodu. İlk rapor, önceki bir analizin değerlendirmesidir; tam ürün şartnamesi değildir.

Rakip incelemesi resmî ürün siteleri ve yardım belgeleri üzerinden yapıldı. Ücretli hesap açılmadı, demo ortamında süre ölçülmedi, gerçek esnaf görüşmesi yapılmadı. Üreticilerin ilan ettiği özellikler bağımsız performans/kalite doğrulaması sayılmaz. Bir özellik sayfada bulunmadığında "rakipte yok" sonucu çıkarılmadı. Paket/fiyatlar kıyaslanmadı; kampanya ve kullanım kapsamları ayrıca incelenmelidir.

Bu nedenle aşağıdaki farklılaşma maddeleri **ürün hipotezidir**; piyasada tek olduğumuz veya satış başarısının garanti olduğu iddia edilmez.

## 3. Bugün gerçekten ne hazır?

| Alan | Güncel durum | Kalan önemli boşluk |
| --- | --- | --- |
| Veri ve kimlik | PostgreSQL, tenant/RLS, cookie/CSRF, üyelik ve işlem testleri var | Şifre sıfırlama, e-posta doğrulama, ayrıntılı işlem yetkileri |
| Ürün | Stok/hizmet, fiyat/KDV, barkod, başlangıç stoğu, kritik stok, CSV var | Genel ürün/fiyat düzenleme API/UI'si; kategori/marka; arşivleme |
| Cari | Müşteri/tedarikçi, telefon/e-posta, ekstre, satış/alış bakiyeleri var | Cari açılış borcu/alacağı; satıştan bağımsız tahsilat ve dağıtım |
| Satış | Cariye satış, stok/maliyet, iade, sonradan tahsilat var | Genel müşteri, tek işlemde satış+tahsilat, iskonto, karma ödeme |
| Stok | Mal girişi, sayım, maliyet, alış/satış iadesi var | Arızalı/karantina ayrımı; set/varyant; sipariş önerisi |
| Finans | Kasa/banka/POS, açılış bakiyesi, transfer, gider, kârlılık var | Kasa sayımı/mutabakatı; vardiya ve dönem kilidi |
| Tahsilat ve paylaşım | Vade/düzeltme geçmişi, WhatsApp metni, PNG/PDF, sabit süreli satış bağlantısı var | Müşteri bazında yaşlandırma, ödeme sözü, dinamik ekstre bağlantısı |
| Başlangıç | Ürün/cari CSV ve ürün başlangıç stoğu var | Cari devir bakiyesi, toplu açılış stoğu, kurulum sihirbazı |
| Yayın | Release/SQL paketi ve geçici HTTPS denemesi hazır | Kalıcı barındırma; otomatik yedek ve iş verisiyle geri yükleme tatbikatı |

Kod kontrolünün önemli ayrıntıları:

- `Product.SetSellingPrice` mevcut, fakat `ProductsController` fiyatı mevcut kart üzerinde değiştiren genel endpoint sunmuyor; barkod ve kritik stok düzenlemesi ayrı ayrı hazır.
- `SaleService.PostAsync` ve `SalePaymentService.PostAsync` ayrı işlem/transaction'lar. Satış ekranındaki tutar önce borç oluşturuyor, tahsilat sonra yapılıyor.
- `Employee` üyeliği salt okunur kalır. 26 Ekim güncellemesiyle ayrı `Cashier` rolü ve sunucuda uygulanan satış izinleri tamamlandı; kendi satışlarına erişir, finansal raporlara erişmez.
- `SaleLineInput` iskonto alanı içermiyor. Satır fiyatını elle düşürmek, gerekçeli/raporlanabilir iskonto modeliyle aynı şey değildir.
- `SalePayment` tek satışa bağlı; müşteri tarafından getirilen tek ödemenin farklı açık satışlara ve devir borcuna dağıtımı mevcut değil.
- Stok durumu toplam hareket miktarından okunuyor; kullanılabilir stok ile arızalı stok ayrı izlenmiyor.
- Outbox kayıtları var; gerçek arka plan dağıtıcısı/bildirim planlayıcısı henüz yok.
- Kasa/banka açılışı ile ürün başlangıç stoğu var. Bunlar **cari devir bakiyesi** özelliği değildir.
- Kalıcı yedek/geri yükleme süreci yok. Release SQL'lerini boş/geçici DB'ye iki kez uygulamak, iş verilerini yedekten geri yükleme testi değildir.

24 Ekim'de kullanıcı geçici HTTPS denemesini olumlu değerlendirdi ve kapatılmasını istedi; tünel kapatıldı. Bu, kalıcı yayın veya farklı telefonlarda kamera/dosya paylaşımı kabul matrisinin tamamlandığı anlamına gelmez. Bu araştırma sırasında tünel yeniden açılmadı.

## 4. Rakipler hangi seviyeyi standartlaştırmış?

| Ürün | Resmî kaynakta görülen örnekler | İşlek için sonuç |
| --- | --- | --- |
| Paraşüt | Satış/cari/nakit/stok yönetimi; mobil kamera ile barkod çağırma | Mobil olmak ve temel stok raporu tek başına konumlandırma için yeterli değil. [Özellikler](https://www.parasut.com/kullanim-kilavuzu/parasut-on-muhasebe-programi-ozellikleri), [mobil](https://www.parasut.com/mobil-uygulamalar) |
| Bizim Hesap | Cari ekstre paylaşımı, ödeme bağlantısı; varyant, toplu fiyat güncelleme, stok analizi | Tahsilat ve fiyat yönetimi gerçek ticari akışa bağlanmalı. [Cari](https://bizimhesap.com/ozellikler/cari-hesap-takibi), [stok](https://bizimhesap.com/ozellikler/stok-ve-depo-takibi) |
| Logo İşbaşı | Mobil kullanım, sesli fatura, akıllı fiş okuma, WhatsApp ile belge paylaşımı | "Sesli komut" veya "WhatsApp var" ifadesi tek başına ayrıştırıcı değil. [Ürün sayfası](https://www.logo.com.tr/urun/logo-isbasi) |
| KolayBi | Sipariş/stok/cari/banka bağlantıları, sanal POS ile uzaktan tahsilat | Entegrasyon kapsamı geniş; bu kapsamı kısa vadede baştan kopyalamak yerine seçili akışı tamamlamak daha uygulanabilir. [Özellikler](https://www.kolaybi.com/), [sanal POS](https://www.kolaybi.com/sanal-pos-entegrasyonu) |
| BarkodSis | Paketine göre hızlı satış tuşları, sepet bekletme, fiyat güncelleme, etiket, kullanıcı yetkileri | Tezgâh satışındaki kısa yollar temel beklentidir. [Paket karşılaştırması](https://www.barkodsis.com/paketler) |
| Motus Bulut | Hızlı satış, karma ödeme, set/varyant, çevrimdışı satış; ayrıca fiyat radarı ve AI başlıkları | Bu alanlarda rakipsiz olduğumuz varsayılamaz; hedef sektörde ölçülen hız ve anlaşılabilir karar desteğiyle fark aranmalı. [Perakende iş akışı](https://www.motusbulut.com/perakende-barkodlu-satis-programi-hizli-satis-programi) |

AI/OCR de tek başına boş bir alan değil: Paraşüt'ün resmî yardımında kamera ile fiş okuma akışı açıklanıyor. [AI OCR rehberi](https://www.parasut.com/kullanim-kilavuzu/parasut-ai-ocr-fis-okutma-nasil-yapilir).

Sonuç, tüm bu ürünlerin aynı kalitede olduğu değil; **özellik sayısının kolayca kalabalıklaştığı**. İşlek'in farkı satıcının bir işi daha az adımla, doğru tutarla tamamlamasında aranmalı. Bu çıkarım yukarıdaki masa başı araştırmaya dayanır; saha doğrulaması gerekir.

## 5. Belgelere göre tamamlanması gereken temel işler

### A. Günlük kullanım için ilk paket

1. **Ürün kartı düzenleme ve fiyat yönetimi.** Ad, satış fiyatı ve KDV düzenleme; kategori/marka temeli; kullanılan kartı silmek yerine arşivleme. Hareket görmüş kartın birimini/türünü değiştirme kuralları ayrıca tanımlanır. Eski satış snapshot'ları korunur. Toplu fiyat işi bunun üzerine gelir.
2. **Hızlı peşin satış.** Genel müşteri, ürün kısayolları, satış sırasında müşteri ekleme, Nakit/Kart seçimi ve aynı işlemde tahsilat. Genel müşteride açık borç bırakılmaz; kısmi ödeme için isimli cari gerekir.
3. **İskonto ve karma ödeme.** Satır indirimi, toplam indirimin satırlara dağıtımı, nakit+kart gibi bölünmüş tahsilat. İndirim sonrası KDV, maliyet, rapor ve iade aynı snapshot'a dayanır; kasiyer limiti sonradan UI'de gizleme ile değil sunucuda uygulanır.
4. **Kaydedilmemiş sepet taslağı ve sepet bekletme.** Mevcut kayıp yanıt koruması devam eder; buna ek olarak henüz gönderilmemiş sepet korunur. Yenilemede stok/fiyat tekrar doğrulanır. Kullanıcı/işletme değişiminde başka kişinin sepeti görünmez. Bu aşama çevrimdışı kesin satış değildir.
5. **Kasiyer yetkileri.** Satış kaydetme, tahsilat, iade/iptal, fiyat değiştirme, iskonto sınırı ve maliyet görme ayrı izinler olarak ele alınır. Maliyet kasiyer sözleşmesine eklenmez. Çalışanlı pilot başlamadan tamamlanır.

### B. Gerçek müşteri verisiyle pilot için paralel işler

- Şifre sıfırlama ve uygun hesap doğrulama akışı; yalnız kayıt/giriş yeterli kabul edilmez.
- Otomatik veritabanı/kalıcı anahtar yedeği, ayrı DB'ye geri yükleme ve tutar/stok mutabakatı. RPO/RTO hedefleri mevcut dokümandaki tartışma hedefleridir; ölçülmüş garanti değildir.
- Cari devir borcu/alacağı ve bu açık kalemlere tahsilat/ödeme yapabilme. Gerçek olmayan satış/gider oluşturarak devir yapılmaz.
- Satış listesinin sunucu tarafı arama/tarih filtresi ve sayfalaması; kartların hepsini yüklemek büyük katalog için kalıcı çözüm sayılmaz.
- Gün sonu kasa mutabakatı; fiziksel nakit ile kayıttaki nakit karşılaştırması. Kart/POS bakiyesi fiziksel kasa gibi sayılmaz.
- Kalıcı HTTPS barındırma, log/sağlık takibi, kullanıcıya veri dışa aktarma ve destek akışı.
- Resmî belge/ÖKC, verinin saklanması ve sözleşme sınırları hedef işletmeye göre ayrıca doğrulanır. Mevcut satış özeti, e-Fatura/e-Arşiv entegrasyonu olarak sunulmaz. Elektronik belge süreci ayrı teknik kapsamdır. [GİB e-Arşiv teknik kılavuzu](https://ebelge.gib.gov.tr/dosyalar/kilavuzlar/e-Arsiv_Teknik_Kilavuzu_V.1.18.pdf).

**Çek/senet kararı:** İlk rapor bunu ilk sürüme almıştı. Bizim önerimiz hedefe bağlı önceliklendirme: pilot toptan/vadeli evrakla çalışıyorsa öne çekilir; ağırlık peşin küçük perakendeyse hızlı satışın önüne konmaz. Portföye alma, ciro, tahsil, iade/karşılıksız durumları gerçek para tahsilatından ayrı modellenir.

## 6. Öne çıkma potansiyeli olan geliştirmeler

Aşağıdaki puanlama ölçülmüş pazar verisi değildir. "Yüksek" kullanıcı değeri, başlangıç persona varsayımımıza dayalı öncelik değerlendirmesidir.

| Öneri | Kullanıcıya somut fayda | Göreli efor | Öncelik |
| --- | --- | --- | --- |
| Müşterinin son fiyatını ve sık aldığı ürünleri gösterme | "Buna geçen sefer kaça vermiştim?" sorusunu satış ekranında çözer | Orta | İlk satış paketi sonrası |
| Güncel maliyetle fiyat kontrolü ve toplu fiyat önizlemesi | Fiyat değişirken hangi ürünün hedef marjdan uzaklaştığını gösterir | Orta–yüksek | İlk farklılaşma paketi |
| Müşteri bazlı tahsilat çalışma listesi | Hangi müşteriye dönüleceğini, söz verilen tarihi ve toplam açık borcu toplar | Orta | İlk farklılaşma paketi |
| Uyumluluk/marka/model ve akıllı arama | Telefon aksesuarı gibi geniş katalogda yanlış ürünü seçmeyi azaltmayı hedefler | Orta | Sektör doğrulanırsa |
| Set + hizmet satışı | Kılıf/cam/takma hizmetini hazır paketle, bileşen stoğundan düşerek satar | Orta–yüksek | İskonto/fiyat sonrası |
| Arızalı/karantina ve tedarikçiye geri gönderim | Bozuk ürünün yeniden satılabilir stok gibi görünmesini önler | Yüksek | İade ağırlıklı pilotta öne |
| Stok tüketim hızı ve önerilen tedarik listesi | Sabit kritik stok yerine sipariş ihtiyacını veriyle gösterir | Orta–yüksek | Yeterli geçmiş veri sonrası |
| Belge fotoğrafı veya sesten işlem taslağı | Ürün/miktar/gider girişini hızlandırmayı hedefler | Yüksek | Temel ekranlar ve veri kalitesi sonrası |

### 6.1 Müşterinin fiyat hafızası

Müşteri ve ürün seçildiğinde son satış tarihi/fiyatı, son miktar, ilgili belgenin bağlantısı ve toplam açık borç görünür. "Son fiyatı kullan" ve "Önceki sepetten taslak oluştur" kullanıcı onayı ister; eski tahsilat/vade yeniden kopyalanmaz. Stok ve güncel vergi kontrolü yeniden yapılır. İade edilmiş satırların fiyat önerisinde nasıl ele alınacağı belirlenir.

Kabul ölçütü: aynı müşteri için geçmiş belgeyi aramak zorunda kalmadan satış taslağı kurulabilmesi; kayıt geçmişinin değişmemesi; farklı işletmenin fiyatının hiç önerilmemesi. Özelliğin rakipte olmadığı iddia edilmez; hedef kitlede zaman kazandırdığı ölçülür.

### 6.2 Fiyat kontrolü: muhasebe maliyeti ile yeniden alış maliyetini ayır

Örnek tutarlar KDV hariçtir: geçmiş ortalama maliyet **100 TL**, satış fiyatı **120 TL**, bugün yeniden alış maliyeti **125 TL** olsun. Kayıtlı satış marjı pozitif görünse de ürün aynı parayla yerine konamıyor olabilir. İşlek, iki maliyeti ayrı gösterip satıcıya fiyat önerisi sunabilir. Geçmiş satışın dondurulmuş maliyeti değiştirilmez.

İlk adım dövizli muhasebenin tamamı yerine kullanıcının doğruladığı güncel alış/maliyet ve hedef marjla TL satış fiyatı önerisidir. Sonrasında dövizli alış, kullanılan kur, kur kaynağı/zamanı ve fiyat listeleri eklenir. TCMB kuru kullanılacaksa gösterge niteliği, kaynak tarihi ve kullanıcının tercih ettiği alış kuru ayrılır; tedarikçinin gerçek satış fiyatı gibi varsayılmaz. [TCMB açıklaması](https://www.tcmb.gov.tr/wps/wcm/connect/TR/TCMB%2BTR/Main%2BMenu/Temel%2BFaaliyetler/Doviz%2BEfektif/Doviz%2Bve%2BEfektif%2BPiyasalari/Gosterge%2BNiteligindeki%2BKurlar).

Toplu değişiklikte ürünler, eski/yeni fiyat ve marj önizlenir; kategori/marka/fiyat listesine göre seçim yapılır. Uygulayan kullanıcı, gerekçe ve zaman saklanır. Eski fiyat geri yüklemesi önceki işlemi silmez; yeni bir fiyat değişikliği olur. "Marj" ile "maliyet üzerine yüzde ekleme" aynı alan olarak kullanılmaz.

### 6.3 Tahsilat çalışma listesi

Vade ekranı bugün satış bazlı. Öneri, müşteri bazlı açık kalemleri birleştirerek şu akışı sunmak:

**Toplam açık borç → gecikme grubu → önceki görüşme → ödeme sözü → hatırlatma → tahsilatın açık kalemlere dağılımı.**

Vadesi gelmemiş, 1–30 / 31–60 / 61–90 / 90+ gün gecikmiş ve vadesiz gruplar ayrı gösterilir. "Söz verilen ödeme tarihi" fatura/satış vadesini sessizce değiştirmez; ayrı görüşme olayıdır. Öncelik sıralaması gecikme, tutar ve söz verilen tarihle açıklanır. WhatsApp'ın açılması mesajın gerçekten gönderildiği veya tahsilat yapıldığı anlamına gelmez.

Müşteri tek seferde 2.000 TL getirdiğinde farklı satışlar ve devir kalemleri için dağılım önizlemesi yapılır; aynı para iki kere işlenmez. En eski vadeden dağıtma bir öneridir; kullanıcı görebilir/değiştirebilir. Fazla ödeme ilk sürümde açıkça reddedilebilir; avans modeli eklendiğinde ayrı kredi olarak tutulur. Müşteri ve tedarikçi açık kalemleri aynı cari kartında olsa bile kendiliğinden mahsup edilmez.

Dinamik, süreli/iptal edilebilir müşteri ekstre bağlantısı bu pakete yakışır; mevcut sabit satış bağlantısından ayrı veri sözleşmesi ister. Maliyet, iç not, başka müşteriler veya sınırsız kayıt yayımlanmaz. Ödeme bağlantısı ise sağlayıcı ve gerçek ödeme doğrulaması gerektiren sonraki kapsamdır; tıklama tahsilat olarak kaydedilmez.

### 6.4 Telefon aksesuarına özgü işler

Sektör görüşmelerinde doğrulanırsa marka/model/uyumluluk etiketleri, renk varyantları ve takma adlarla arama eklenebilir. Uyumluluk bilgisi satıcının ürün tanımından gelir; model adından kesin uyumluluk uydurulmaz.

Set örneği: kılıf + ekran koruyucu + takma hizmeti. Stok bileşenlerden düşer; satışta set fiyatının satırlara dağılımı ve kısmi iadede o satıra düşen tutar sabitlenir. Hizmet desteği bugün var; eksik olan hazır set, fiyat dağılımı ve bileşen ilişkisidir.

Arızalı iade: mevcut stok iadesi ile tedarikçiye iade hazır, fakat satılabilir/arızalı ayrımı yok. Karantina miktarı satışa açık miktardan ayrılmalı; tedarikçiye gönderme/sağlam stoğa dönme/hurda işlemleri gerekçeli hareketler olmalıdır.

### 6.5 Stok önerileri ve AI

Stok önerisinde önce son dönem net satış, eldeki satılabilir stok ve tedarik süresi gösterilir. Geçmiş veri azsa güvenilir tahmin varmış gibi davranılmaz. Stokta yokken satılamayan talep görülemediği için salt geçmiş satış hızı kesin talep değildir. Sipariş takibi eklenince yoldaki siparişler de hesaba katılır; öneri kullanıcı onayı olmadan siparişe dönüşmez.

AI için ilk kullanım bir "işlem taslağı" olabilir: alış belgesi fotoğrafından tarih/tedarikçi/satır önerisi veya sesten ürün/miktar taslağı. Ürün eşleşmesi ve tutarlar kullanıcı tarafından kontrol edilir. Belirsiz alanlar işaretlenir; mali sonuçlar mevcut deterministik hesaplayıcıdan geçer. Genel sohbet botu, açıklanamayan tahsilat/risk puanı veya otomatik finansal kayıt ilk farklılaşma paketi yapılmaz. Dış sağlayıcıya veri gönderimi ayrı ürün/altyapı kararıdır.

## 7. Önerilen geliştirme sırası ve kabul ölçütleri

Takvim değil bağımlılık sırası verilmiştir; efor, kullanıcı sayısı ve kapsam netleşmeden hafta taahhüdü değildir.

| Sıra | İş paketi | Çıkış/kabul ölçütü |
| --- | --- | --- |
| 1 (tamamlandı) | Ürün düzenleme + kategori/marka + fiyat geçmişi + arşiv | Mevcut kart fiyatı güncellenir; çakışma reddedilir; eski satış/iade değişmez |
| 2 (tamamlandı) | Genel müşteri + satış anında tahsilat | Peşin satış tek ekranda biter; stok/cari/hesap kayıtları tek transaction; genel müşteride açık borç yok |
| 3 (tamamlandı) | İskonto + karma ödeme + taslak/bekletme | Nakit/kart toplamı doğru; iade indirimi doğru geri alır; yenilemede taslak korunur |
| 4 (tamamlandı) | Kasiyer izinleri + gün sonu kasa mutabakatı | Satış yapabilir, maliyeti göremez; sayım farkı gerekçelidir; rapor yapan kullanıcıya göre ayrılır |
| 5 (tamamlandı) | Cari devir + toplu tahsilat/dağıtım | Eski borç sahte ciro üretmez; tek ödeme açık kalemlere atomik dağılır; devir kalemi de tahsil edilebilir |
| 6 (son fiyat/tekrar sepet tamamlandı) | Son fiyat + tekrar sepet + fiyat kontrolü | Geçmiş fiyat bulunur; güncel maliyet önerisi önizlenir; kullanıcı onayı ve değişiklik geçmişi var |
| 7 | Yaşlandırma + ödeme sözü + müşteri çalışma listesi | Satış bazlı ve müşteri bazlı toplam mutabık; söz kaydı ayrı; WhatsApp eylemi gönderim sayılmaz |
| 8 | Set/uyumluluk + karantina | Hedef sektör doğrularsa alınır; bileşen stok/iade tutarları ve arızalı miktar doğru |
| 9 | Stok önerileri + kontrollü otomasyon | Yeterli veriyle açıklanabilir öneriler; işlem onayı ve tekrar önleme |

**Paralel pilot koşulları:** gerçek barındırma, şifre kurtarma, yedek/geri yükleme, hatalı kayıt düzeltme/iptal kuralları ve ölçümleme 1–7'nin bitmesi beklenmeden ilerler. Dönem kilidi tüm tarihli yazma uç noktalarında aynı kuralı uygulayacak şekilde tasarlanır; yalnız bir ekrana eklemek yeterli değildir. Çek/senet veya e-belge hedef işletmenin kullanımında kritikse sıraya ihtiyaç kapısı olarak girer.

Teknik kritik nokta: hızlı satışta mevcut satış POST'u ardından tahsilat POST'u göndermek atomik peşin satış sağlamaz. Ortak posting transaction'ı kullanılmalı; satış kaydı, tahsilat(lar), hesap hareketleri ve outbox birlikte kesinleşmeli, ağ hatasında aynı komut aynı sonucu dönmelidir. Diğer temel ilkeler (RLS, maliyet snapshot'ı, değiştirilemeyen belge ve gerekçeli ters hareket) korunur.

## 8. Şimdilik ayrı tutulacak kapsamlar

- Pazaryeri, kargo, çoklu depo/şube ve kapsamlı ERP: pilotta gerçek gereksinim yoksa ertelenir.
- Resmî e-belge: entegratör/teknik gereksinim ve hedef mükellef akışıyla ayrı proje paketi; mali müşavir görüşüyle sıraya alınır.
- Tam çevrimdışı satış: önce taslak, sonra IndexedDB/senkronizasyon ve stok çatışması politikası; internet yokken kesinleşmiş satış varmış gibi gösterilmez.
- Otomatik WhatsApp: manuel paylaşımın yerine tarayıcı oturumunu otomatik kullanma kabul edilmez; resmî servis, gönderim durumları ve arka plan güvenilirliği ayrıca planlanır.
- Banka/online ödeme: sağlayıcı entegrasyonu, doğrulanmış bildirim ve mutabakat olmadan otomatik tahsilat yok.
- Büyük kampanya/sadakat/teknik servis modülü: müşteri görüşmesi desteklerse; ilk perakende akışını geciktirmez.

## 9. Rakip denemesi ve 5–10 esnaf görüşmesi

Masa başı incelemeyi izleyen somut araştırma:

1. Üç rakipte aynı örnek veriyle 3 ürünlü peşin satış, kısmi veresiye, fiyat değişikliği, aynı müşteriye tekrar satış ve kısmi iade senaryolarını deneyin. Başlangıç/bitiş noktalarını aynı tanımlayıp süre, dokunma sayısı ve hatayı kaydedin. Kaynak sayfalarındaki hız vaatleri ölçüm yerine geçmez.
2. Esnafa mevcut defter/Excel/programını gösterdirin. "En son bu işi nasıl yaptın?" sorusuyla gerçek iş akışını kaydedin; önerimizi beğenip beğenmediğiyle yetinmeyin.
3. Özellikle sorun: günlük satışların ne kadarı isimsiz; nakit/kart birlikte ödeme ne sıklıkta; müşteri fiyatı nasıl hatırlanıyor; fiyatlar neye göre güncelleniyor; tek tahsilat farklı satışlara nasıl yazılıyor; arızalı iade nereye konuyor; çek/senet gerçekten kullanılıyor mu; bağlantı kesintisi ne sıklıkta işi durduruyor?
4. İki alternatif akışı prototipleyin: genel cari zorunluluğu olmadan peşin kasa ve müşteri bazlı tahsilat çalışma ekranı. Aynı katılımcıyla mevcut akışa göre karşılaştırın.
5. 3–5 pilot işletmede kontrollü veriyle başlayın; hata/geri bildirim takibi ve destek erişimi olsun. Ücret ödemeye istek ve terk etme nedenini davranışla doğrulayın. Bu görüşmeler bu araştırmada yapılmış değildir.

Başlangıç hedefleri, başarı iddiası değil ölçüm önerisidir: ilk kurulumdan satışa 10 dakika altı; 3 kalemli satışın yüzde 90'ının 60 saniye içinde bitmesi; ikinci hafta pilotların en az %70'inin satış kaydetmesi. Bunlar mevcut ilk dokümandaki hedeflerle uyumlu, küçük örneklemde yeniden değerlendirilecek ürün hedefleridir. Ayrıca fiyat önerisinin kabul/red gerekçesi, geçmiş fiyatı bulma süresi ve tahsilat takibindeki tamamlanmamış işler ölçülür. Mükerrer finansal kayıt ve işletmeler arası veri sızıntısı için hedef sıfırdır.

## 10. İlk somut geliştirme görevi

**Ürün kartı düzenleme ve fiyat yönetimi** ile başlayalım: mevcut ürünün adını/fiyatını güncelleme, kategori/marka temelini kurma, fiyat değişikliği geçmişi ve kullanımdaki kartı arşivleme. Ardından aynı temel üzerinde **genel müşteriyle peşin hızlı satış** geliştirilsin.

Bu turda uygulama iş kuralları değiştirilmedi, sunucu/tünel başlatılmadı ve müşteri verisi işlenmedi. Çıktı bu araştırma raporu ve başlangıç yol haritasındaki güncellemedir.

Uygulama güncellemesi: ilk iki paket tamamlandı. Ürün kartı yönetimi ve Genel Müşteri ile atomik peşin satış kullanılabilir. Sıradaki satış paketi iskonto, karma ödeme ve taslaktır; bu araştırmanın ilk öneri metni yukarıda tarihsel bağlamıyla korunmuştur.

[Satır iskontosu](satir-iskontosu.md) üçüncü paketin ilk adımı olarak tamamlandı. Yüzde/tutar, gerekçe, indirimli KDV/tahsilat, kısmi iade ve rapor desteği hazır; karma ödeme ve taslak/bekletme bekliyor.

[Karma ödeme](karma-odeme.md) tamamlandı: nakit/kart/banka satırlarının tam tutarla ve tek işlemde kaydı. Üçüncü pakette kalan adım sepet taslağı/bekletmedir.

26 Ekim 2026 güncellemesi: [sepet taslağı ve bekletme](sepet-taslagi.md) tarayıcıda kullanıcı/işletme kapsamında tamamlandı. Üçüncü paket hazır; sıradaki paket kasiyer izinleri ve gün sonu kasa mutabakatıdır. Cihazlar arası taslak eşitleme ayrıca değerlendirilir.

26 Ekim 2026: [Kasiyer yetkileri](kasiyer-yetkileri.md) tamamlandı. Tahsilat/veresiye/ürün iadesi/para iadesi/fiyat değiştirme ve iskonto sınırı sunucuda uygulanır; kasiyer kendi satışlarını görür, maliyet ve hesap bakiyelerini göremez. Yetkiler gerekçeli ve sürümlü geçmişe yazılır. Dördüncü paketin kalan adımı gün sonu kasa sayımı ve mutabakatıdır.

26 Ekim 2026: [Gün sonu kasa sayımı ve mutabakatı](gun-sonu-kasa-sayimi.md) tamamlandı. Nakit kasa/tarih bazında beklenen ve fiziksel sayım, gerekçeli fark, yeniden sayım geçmişi, kullanıcı bazında nakit hareket özeti ve sonradan hareket eklenmesine karşı güncellik kontrolü hazır. Sayım otomatik gelir/gider oluşturmaz ve işlem girişini kilitlemez. Sonraki paket cari devir bakiyesi, ardından tek tahsilatın açık kalemlere atomik dağıtımıdır.

26 Ekim 2026: [Cari devir bakiyesi](cari-devir-bakiyesi.md) tamamlandı. Müşteri/tedarikçi devri ve ters yönlü bakiyeler ayrı taşınır; düzeltme geçmişi ve fark hareketi ekstreye yansır. Ciro, KDV, stok ve kasa etkilenmez. Beşinci pakette sıradaki adım tek tahsilatın açık satış/devir kalemlerine dağıtımıdır.

26 Ekim 2026: [Toplu tahsilat](toplu-tahsilat.md) tamamlandı. Bir müşterinin açık satış ve devir kalemlerine tek tutar atomik dağıtılır; hesap ve cari hareketi bir kez yazılır. Satış payları ödeme/iade/özet akışlarıyla uyumludur; devir düzeltmesi tahsil edilmiş tutarın altına inemez. Beşinci paket tamam; sıradaki adım müşteriye son satış fiyatı ve geçmiş satıştan yeni sepet oluşturmadır.

26 Ekim 2026: [Müşteriye son fiyat ve tekrar sepet](son-fiyat-ve-tekrar-sepet.md) tamamlandı. Son tutulan satış satırı tarih/KDV/iskonto bilgisiyle gösterilir; fiyat uygulama yetkiye bağlıdır. Tekrar sepeti yeni UUID, güncel kart/fiyat/stok ve temiz ödeme/vade/iskonto bilgileriyle açılır; önceki taslak korunur. Kasiyer yalnız kendi geçmişine erişir. Altıncı pakette kalan adım güncel alış maliyeti ve hedef marja göre fiyat kontrolü/önerisidir.
