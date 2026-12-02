# Tahsilat çalışma listesi ve ödeme sözü

**28 Kasım 2026 itibarıyla A3 paket kabulü tamamlandı.** İşletme sahibi cari ayrıntısından temas, söz ve takip kaydını yönetebilir. Genel bakıştaki çalışma listesinden seçili müşteriyle toplu tahsilata geçebilir ve güncel borç hatırlatması hazırlayabilir. [Kabul sonuçları](#18-a3-senaryo-doğrulaması-ve-paket-kabulü) · [A3 görev listesi](../Islek.Tests/roadmap/README.md#3-a3--tahsilat-çalışma-listesi-ve-ödeme-sözü).

## 1. Amaç ve kapsam

İşletme sahibi müşteri bazında şu soruları cevaplayabilmelidir: **Son ne zaman temas kuruldu? Ne konuşuldu? Müşteri ne kadarını hangi gün ödeyeceğini söyledi? Sonraki takip ne zaman, hangi iş için yapılacak?**

A3, [A2 güncel alacak yaşlandırma](musteri-alacak-yaslandirma.md) ve mevcut [toplu tahsilat ekranı](../Islek.Web/Components/CollectionDialog.razor) üzerine eklenir. İlk sürüm kayıtlı müşteriler ve Owner içindir. Genel Müşteri ve yalnız tedarikçi kartlarında müşteri tahsilat takibi oluşturulmaz. İkili roldeki carinin yalnız müşteri alacağı esas alınır; tedarikçi borcu veya müşteri lehine tutar otomatik mahsup edilmez.

Görüşme notu/söz/takip kaydetmek hiçbir satış, tahsilat, iade, stok veya cari/hesap hareketi oluşturmaz. Para alındığında mevcut tahsilat akışı açılır. Geçmiş tarih itibarıyla borç raporu A2.1 kapsamındadır; A3'ün ön koşulu değildir.

## 2. Üç ayrı kayıt

| Kayıt | Anlamı | İlişki |
| --- | --- | --- |
| `CustomerContact` | Gerçekleşmiş temas veya temas girişimi; zamanı, kanalı, sonucu, iç notu | Bir müşterinin birden çok temas kaydı olabilir. |
| `CustomerPaymentPromise` | Müşterinin beyan ettiği belirli tutar ve ödeme günü | Bir müşteriye ve sözün alındığı temas kaydına bağlıdır. Bir temas en fazla bir yeni söz oluşturur. |
| `CustomerFollowUp` | Gelecekte yapılacak müşteri takip işi | Bir müşteriye bağlıdır; kaynak temas ve söz bağlantıları isteğe bağlıdır. Temas yapılmadan da takip planlanabilir. |

Tek bir `Party.Note` veya satışın `DueDate` alanına bu bilgiler yazılmaz. Planlanan takip, gerçekleşmiş temas gibi gösterilmez. Müşterinin son temas bilgisi kayıtların en büyük **temas zamanından** türetilir; en son sisteme girilen eski tarihli not son temasın yerini almaz. Aynı zamandaki temaslar kayıt zamanı ve kimlikle kararlı sıralanır.

İlk sürümde müşteri başına **en fazla bir etkin ödeme sözü** ve **en fazla bir açık sonraki takip işi** bulunur. Böylece aynı tahsilat için birden çok eşzamanlı söze gerçekleşme atfetme ve hangi işin sırada olduğu belirsizliği sınırlandırılır. Önceki temaslar, sözler ve tamamlanan takipler geçmişte korunur. İkinci etkin söz veya açık takip talebi eskisini sessizce ezmez; değiştirme/yenileme akışına yönelir. Ödeme sözünün revizyon/gerekçe/geçmiş kuralları bölüm 10'da; takip işi komutları ve concurrency/idempotency uygulaması sonraki A3 görevindedir.

## 3. Ortak kimlik ve kayıt bilgileri

Üç kayıt için önerilen ortak alanlar:

| Alan | Tür / zorunluluk | Kural |
| --- | --- | --- |
| `Id` | UUID, zorunlu | Boş olamaz; kaydın sabit kimliği. |
| `TenantId` | UUID, zorunlu, sunucu | Doğrulanmış işletme bağlamından gelir. İstek gövdesinden işletme yetkisi türetilmez. |
| `CustomerId` | UUID, zorunlu | Aynı işletmeye ait müşteri; bağlantılı temas/söz/takip de aynı müşteriye ait olmalı. |
| `CreatedAtUtc` | UTC anı, zorunlu, sunucu | Sisteme kayıt zamanı; temas zamanının veya söz tarihinin yerine geçmez. |
| `CreatedByUserId`, `CreatedByName` | Kimlik/ad, zorunlu, sunucu | Kaydeden kullanıcı ve o andaki görünen adı. İstemci bu alanları belirleyemez. |
| `Version` | Sürüm belirteci, sunucu | EF `xmin` veritabanı çakışma korumasıdır. API komutları müşteri için `WorkVersion/ExpectedVersion`, söz/takip için ayrıca tamsayı `ExpectedRevision` kullanır; bölüm 11. |

Alan adları önerilen uygulama adlarıdır; çalışan DTO/şema değildir. Yeni kayıtlar mevcut finansal belgelerin kimliklerini veya numaralarını devralmaz. `TenantId/CustomerId` filtreleri ve bağlantı doğrulamaları uygulama ile veritabanı sınırlarında korunmalıdır. Serbest metinler iç kullanım içindir; satış özeti, WhatsApp mesajı veya A4 public ekstreye kendiliğinden eklenmez.

## 4. Görüşme ve temas alanları

| Alan | Tür / zorunluluk | Doğrulama / anlam |
| --- | --- | --- |
| `ContactedAtUtc` | UTC anı, zorunlu | Kullanıcının girdiği gerçekleşmiş temas/girişim zamanı. 2000–2100 aralığı içinde, sunucunun kayıt anından ileride olamaz. |
| `Channel` | Enum, zorunlu | `Phone` (Telefon), `WhatsApp`, `InPerson` (Yüz yüze), `Other` (Diğer). |
| `Outcome` | Enum, zorunlu | `Reached` (Görüşüldü), `NoAnswer` (Yanıt yok), `Busy` (Meşgul), `WrongContact` (İletişim bilgisi hatalı), `Other` (Diğer). |
| `Note` | Metin, zorunlu | Trim sonrası 1–2.000 karakter; boşluk-only kabul edilmez. İç görüşme notu, düz metin; HTML olarak çalıştırılmaz. |

Arayüz temas tarihini ve saatini **Türkiye saati** olarak gösterir/girdirir; tarayıcının yerel saat diliminden bağımsız UTC'ye dönüştürür. API açık saat dilimi/offset taşıyan bir an alır, UTC'ye normalize eder; offsetsiz tarih-saat kabul edilmez. Sunucu zamanı `TimeProvider` üzerinden okunur. Saniye hassasiyeti yeterlidir; kullanıcıya dakika düzeyinde tarih/saat girişi sunulabilir.

Gelecekte yapılacak arama `ContactedAtUtc` olarak kaydedilmez; takip işi açılır. Geçmiş temas sonradan girilebilir: örneğin dün 15:30'daki görüşmenin bugün kaydedilmesi hem gerçek temas zamanını hem bugünkü kayıt zamanını korur.

WhatsApp kanalında not, kullanıcının bildirdiği temas kaydıdır. WhatsApp bağlantısını açmak veya mesaj hazırlamak otomatik olarak `Reached` oluşturmaz; mesaj teslimi/okundu bilgisi çıkarılmaz. Mevcut satış bazlı hatırlatma mesajı ([SaleReminder](../Islek.Infrastructure/Sales/SaleReminder.cs)) bu müşteri temasının yerine geçmez. Gönderim beyanı ve sağlayıcı teslim durumu ileride ayrı A3 görevinde tanımlanacak.

## 5. Ödeme sözü alanları

Ödeme sözü görüşme kaydında **isteğe bağlı bir bölüm**dür; seçilirse tutar ve gün birlikte zorunludur.

| Alan | Tür / zorunluluk | Doğrulama / anlam |
| --- | --- | --- |
| `ContactId` | UUID, zorunlu | Sözün alındığı aynı işletme/müşteriye ait temas. İlk sürüm yeni söz bir temasla birlikte kaydedilir. |
| `Amount` | `decimal`, zorunlu | TRY, pozitif, en fazla 1.000.000.000 TL, en çok iki ondalık. Kısmi ödeme sözü olabilir. |
| `PromisedFor` | `DateOnly`, zorunlu | Türkiye takvim günü, 2000–2100. Kaynak temasın Türkiye gününden önce olamaz. İlk sürüm saatli ödeme sözü yok. |
| `CustomerReceivableAtRecord` | `decimal`, sunucu | Söz kabul edilirken hesaplanan A2 pozitif müşteri alacağı. Açıklayıcı bağlamdır; canlı bakiye veya geçmiş tarih raporu değildir. |

Yeni söz anında `0 < Amount <= güncel pozitif müşteri alacağı` olmalıdır. Bu kontrol aynı komutun tutarlı veri görüntüsünde sunucuda yapılır; tarayıcıdaki eski A2 toplamına güvenilmez. Müşterinin yalnız ters/tedarikçi bakiyesi varsa yeni müşteri ödeme sözü alınmaz. A2 tutarı kesinleşmiş tüm kayıtları içerir; tedarikçi yönleri netleştirilmez.

Söz verildikten sonra tahsilat/iade nedeniyle güncel alacak küçülürse eski `Amount` otomatik değiştirilmez. Kaydedilmiş sözün tutarı ile güncel alacak ayrı gösterilir. `CustomerReceivableAtRecord` sonradan yeniden hesaplanıp geçmiş bağlamı değiştirmez. Bu alan, sisteme bugün girilen eski bir temas için de **bugünkü kayıt anındaki** alacaktır; temas gününün borcu diye sunulmaz.

Bugün veya gelecekteki bir ödeme günü seçilebilir. Gecikmeli veri girişi için geçmişte kalmış söz günü de kabul edilir; kaynak temas gününden önce olmamalıdır. Örneğin 2 Kasım'daki görüşmede 3 Kasım sözü alınmış ve kayıt 4 Kasım'da girilmiş olabilir. Günün geçmiş olması tek başına “ödenmedi” veya “tamamlandı” hükmü üretmez; gerçek ödeme değerlendirmesi sonraki A3 görevindedir.

`Amount` veya `PromisedFor` tek başına gönderilemez. `Outcome != Reached` olan temasla yeni ödeme sözü oluşturulamaz. Söz metninin sadece not içinde yazılması, yapılandırılmış ödeme sözü kaydı yerine geçmez; nottan tutar/tarih otomatik çıkarılmaz.

İlk sözün banka hesabı, ödeme yöntemi, satış kimliği veya devir dağıtımı zorunlu alanı yoktur. İlk sürüm söz **müşteri bazındadır**, tek bir satışın vadesi değildir. Satış/devir payları, ödeme gerçekten alındığında mevcut toplu tahsilatta belirlenir.

## 6. Sonraki takip alanları

| Alan | Tür / zorunluluk | Doğrulama / anlam |
| --- | --- | --- |
| `FollowUpOn` | `DateOnly`, zorunlu | Türkiye takvim günü, 2000–2100. İlk sürüm saat/randevu alarmı yok. |
| `Action` | Enum, zorunlu | `Call` (Ara), `WhatsApp` (WhatsApp ile takip et), `Visit` (Yüz yüze görüş), `Other` (Diğer). Bir plan; işlem kendiliğinden başlatılmaz. |
| `Instruction` | Metin, zorunlu | Trim sonrası 1–500 karakter; örneğin “Kısmi ödeme için tekrar ara”. |
| `ContactId` | UUID, isteğe bağlı | Takibi doğuran aynı müşteri teması. |
| `PromiseId` | UUID, isteğe bağlı | Takip edilen aynı müşteri sözü; bağlı temas varsa sözün kaynak temasıyla uyumlu olmalı. |
| `CompletedAtUtc` | UTC anı, koşullu | İş manuel tamamlandığında sunucu tarafından atanır. Açık işte null. |
| `CompletedByUserId` | UUID, koşullu | Tamamlayan kullanıcı; tamamlanma anıyla birlikte bulunur. |
| `CompletionOutcome` | Enum, koşullu | Tamamlamada zorunlu: `Contacted`, `NoAnswer`, `NoFurtherAction`, `Other`. |
| `CompletionNote` | Metin, koşullu | Tamamlamada zorunlu, trim sonrası 1–500 karakter. |

Temasla birlikte açılan takip, temasın Türkiye gününden önce planlanamaz. Eski bir temasın gecikmeli girişinde takip günü bugün geride kalmış olabilir; tarih gizlice bugüne çekilmez. Temas bağlantısı olmadan açılan yeni takip bugüne veya geleceğe planlanır. Bir sözle bağlantılı takip ödeme gününden önce de planlanabilir: sözün teyidi için bir gün önce arama geçerlidir. Ödeme sözü gününü takip tarihine zorla kopyalamayız.

İlk sürüm müşteri bazında tek açık takip işi kullanır. Yeni temas veya ödeme sözü girmek açık takip tarihini kendiliğinden değiştirmez. Kullanıcı **mevcut işi koru**, **güncelle** veya mevcut iş tamamlandıysa **yeni takip planla** anlamını açıkça seçer; bunun komut/versiyon ayrıntıları sonraki adımda tasarlanacak.

Takibi tamamlamak ödeme sözünü gerçekleştirmez ve borcu kapatmaz. “Müşteriyle görüşüldü” bir iş sonucudur; “ödeme alındı” için gerçek tahsilat belgesi gerekir. Tamamlama ayrıca yeni bir gerçekleşmiş temas kaydı uydurmaz; gerçek görüşme varsa kendi temas zamanı/kanalı/notuyla kaydedilir.

## 7. Ekran ve özet sözleşmesi

Müşteri ayrıntısında önerilen düzen:

1. A2'den güncel müşteri alacağı, geciken tutar ve ayrı bakiye yönleri.
2. **Son temas:** gerçek temas zamanı, kanal, sonuç ve iç not; kayıt zamanı gerekiyorsa ayrı etiket.
3. **Ödeme sözü:** tutar, Türkiye günü ve kaynağı olan temas. Karşılanan ve kalan tutar gerçek tahsilatlardan hesaplanır. Bkz. bölüm 14.
4. **Sonraki takip:** tarih, yapılacak iş ve talimat. Açık iş yoksa “Takip planlanmadı”.
5. Sayfalı temas/söz/takip geçmişi ve mevcut **Toplu tahsilat** geçişi.

Tek formda **Görüşme kaydet**, isteğe bağlı **Ödeme sözü ekle** ve isteğe bağlı **Sonraki takip planla** bölümleri kullanılabilir. Birlikte gönderilen bölümler tamamen doğrulanıp birlikte kaydedilmeli; söz geçersizken temasın sessizce kaydedilmesi kullanıcıya başarılı işlem gibi sunulmamalı. Yalnız temas veya yalnız takip de kaydedilebilir. Söz, ilk sürümde kaynak temas olmadan oluşturulmaz.

Eksik bilgi durumları açık olmalıdır: “Henüz temas yok”, “Ödeme sözü yok”, “Takip planlanmadı”. Sıfır tutar boş söz yerine kullanılmaz. Kaydedilmemiş form değerleri iş listesi özetine yansımaz. Tarih ve sıralama kuralları sunucu kaynaklı Türkiye günüyle çalışır; bugün aranacaklar/geciken sözler filtreleri ayrı A3 geliştirme görevidir.

Pasif müşterinin mevcut kayıtları okunabilir; ilk sürümde pasif müşteri için yeni temas/söz/takip oluşturulmaz. Borcu olmayan aktif müşteriye temas veya takip kaydı eklenebilir; yeni ödeme sözü alınamaz. Alacak sonradan sıfıra düşerse temas geçmişi silinmez; takip işi sessizce tamamlanmış sayılmaz. Sözün karşılanma durumu bölüm 14’teki tahsilat kuralıyla değerlendirilir.

## 8. Tasarım örnekleri ve kabul koşulları

| Örnek | Beklenen sonuç |
| --- | --- |
| 4 Kasım 10:30'da telefon, Reached, “Cuma kısmi ödeme yapacak”; alacak 1.200 TL, söz 500 TL/6 Kasım, takip 7 Kasım/Call | Temas UTC 07:30 saklanır. 500 TL müşteri sözü ve 7 Kasım takip işi ayrı kayıtlardır; alacak 1.200 TL kalır. |
| Aynı görüşmede 500 TL girilip söz günü boş bırakılır | Söz bölümü geçersiz; birleşik kayıtta temas dahil kısmi başarı yok. |
| NoAnswer sonucuyla ödeme sözü girilir | Reddedilir; cevapsız arama ödeme beyanı oluşturamaz. Not ve takip tek başına kaydedilebilir. |
| Bugün 4 Kasım; 2 Kasım 15:00 temas, 3 Kasım ödeme sözü, 4 Kasım kayıt | Temas UTC 12:00, söz 3 Kasım, kayıt anı 4 Kasım olarak ayrı korunur. Eski tarihe ait alacak hesaplandığı iddia edilmez. |
| 2 Kasım teması bugün kaydedilirken müşterinin son teması 3 Kasım'dır | Son temas 3 Kasım olarak kalır; kayıt zamanına göre yanlışlıkla 2 Kasım seçilmez. |
| 1.200 TL alacak için 1.500 TL yeni söz | Reddedilir; mevcut müşteri alacağından büyük söz alınmaz. |
| Kaydedilmiş söz 500 TL; sonradan 900 TL tahsilatla alacak 300 TL olur | Söz tutarı 500 TL olarak korunur; güncel alacak 300 TL ayrı gösterilir. Gerçekleşme hesabı burada varsayılmaz. |
| Satış vadesi 1 Kasım, ödeme sözü 6 Kasım | Satış gecikmesi 1 Kasım vadesine göre sürer; söz gününe taşınmaz. |
| Söz 6 Kasım, teyit araması 5 Kasım | Geçerli; takip ve ödeme günü farklı amaçtadır. |
| Açık takip varken yeni görüşme kaydı gelir | Açık takip kendiliğinden silinmez/değişmez; açık güncelleme kararı gerekir. |
| “Görüşüldü” sonucu ve notla takip tamamlanır | Takip kapanır; tahsilat oluşmaz, müşteri borcu değişmez. |
| WhatsApp bağlantısı açılır | Kendiliğinden temas, ödeme sözü, gönderildi veya teslim edildi kaydı oluşmaz. |
| Başka müşterinin/işletmenin temasına söz bağlanır | Reddedilir. |

Bu tablo uygulama kabul sözleşmesidir; henüz otomatik A3 test sonucu değildir. Bu adımda üretim kodu/veritabanı değişmediği için runtime test çalıştırılmadı. Alan/ilişki ve örnek sözleşmeleri incelendi; API, DB ve Blazor testleri ilgili uygulama adımlarında eklenecek.

## 9. Mevcut kod dayanakları ve sıradaki adım

- [Party](../Islek.Domain/Parties/Party.cs): müşteri/tedarikçi rolleri, Genel Müşteri ve aktiflik sınırları.
- [Entity](../Islek.Domain/Common/Entity.cs), [TenantEntity](../Islek.Domain/Common/TenantEntity.cs): mevcut UUID, kayıt anları, sürüm ve işletme kimliği yaklaşımı.
- [CustomerReceivablesQuery](../Islek.Infrastructure/Reports/CustomerReceivablesQuery.cs), [CustomerAgingDetailQuery](../Islek.Infrastructure/Reports/CustomerAgingDetailQuery.cs): güncel pozitif müşteri alacağı, ayrı bakiye yönleri, Türkiye günü ve snapshot yaklaşımı.
- [CustomerCollectionService](../Islek.Infrastructure/Payments/CustomerCollectionService.cs), [CollectionDialog](../Islek.Web/Components/CollectionDialog.razor): gerçek tahsilat, satış/devir dağıtımı ve aynı anahtarla kurtarma; görüşme kaydı için çoğaltılmaz.
- [SaleDueDateService](../Islek.Infrastructure/Sales/SaleDueDateService.cs): satış vadesi ve revizyon geçmişi; müşteri ödeme sözü bu kaydı değiştirmez.

Ödeme sözünün sabit kimliği ve geçmişi bölüm 10'da, veri modeli ve atomik komut bölüm 11'de, filtreli çalışma listesi ve öncelik sırası bölüm 12'de açıklanır. Blazor iş akışları ve paket kabulü 13–18. bölümlerde yer alır.

## 10. Ödeme sözünün ayrı saklanması ve gerekçeli geçmişi

### 10.1 Satış vadesinden bağımsızlık

`Sale.DueDate` ve [SaleDueDateChange](../Islek.Domain/Sales/SaleDueDateChange.cs) tek satışın vadesini belirler. Ödeme sözü ise **müşterinin beyan ettiği tutar ve gün**dür. Yeni A3 kaydı bu tablolara yazılmaz; satış/devir belgesine zorunlu FK taşımaz. Bir müşteri sözünün kapsamı birden fazla satış ve devir alacağı olabilir.

Söz oluşturma, tarih/tutar değiştirme, iptal, kapatma veya yeni sözle değiştirme:

- A2'nin güncel vade seçimini ve gecikme gruplarını değiştirmez.
- `SalePayment`, `CustomerCollection`, `CollectionAllocation`, `PartyMovement`, `AccountMovement` veya stok hareketi oluşturmaz.
- Sonraki takip gününü, temas zamanını ve mevcut temasın notunu kendiliğinden değiştirmez.
- Önceden verilen sözü gerçek bir tahsilat belgesi saymaz.

Örneğin 1 Kasım vadeli 1.200 TL borç için 6 Kasım/500 TL sözü alınırsa A2 hâlâ 1 Kasım vadesine göre gecikme hesaplar. Söz 9 Kasım'a ertelense de satış vadesi 1 Kasım kalır. Satışın vadesi ayrıca değiştirilirse mevcut söz günü yine otomatik taşınmaz.

### 10.2 Saklama modeli

İlk adımda tanımlanan `CustomerPaymentPromise`, **sabit kök kimlik** olarak korunur. Önerilen model iki tablodur:

| Kayıt | Saklanan bilgi |
| --- | --- |
| `CustomerPaymentPromise` | Sabit `Id`, `TenantId`, `CustomerId`, ilk `ContactId`, ilk `CustomerReceivableAtRecord`, kaydeden ve kayıt zamanı. Ayrıca güncel revizyon numarası/durum için transaction içinde güncellenen bir başlık izdüşümü (`CurrentRevision`, `CurrentStatus`, `Version`). |
| `CustomerPaymentPromiseRevision` | Aynı söz için sadece eklenen revizyonlar: işlem türü, önceki/sonraki değerler, gerekçe, aktör ve kayıt anı. Tutar, söz günü ve etkin kaynak temasın asıl geçmişi burada. |

İlk kayıt da `Revision = 1`, `Action = Created` olarak geçmişe eklenir; ilk durum ve tutar/gün ayrıca kaybolabilen bir form verisinde bırakılmaz. Güncel tutar/gün **en yüksek revizyon numarasından** okunur. En büyük tarih, en yeni UUID veya en son temas zamanı revizyon seçimi değildir. `CurrentStatus/CurrentRevision` geçmişin hızlı okuma ve tek etkin söz kuralı için izdüşümüdür; ayrı bir kullanıcı düzenleme yüzeyi değildir.

Revizyon geçmişinde `UPDATE/DELETE` yapılmaz. Kökün ilk müşteri/temas/borç bağlamı değiştirilmez; başlık izdüşümü revizyon eklenmesiyle aynı transaction'da ilerler. İlk `CustomerReceivableAtRecord`, bugün girilen eski temasın geçmiş tarihteki borcu gibi yeniden yorumlanmaz.

Önerilen bütünlük koşulları:

- `(TenantId, PromiseId, Revision)` benzersiz ve artan pozitif tamsayı; araya kullanıcı tarafından revizyon numarası yazılamaz.
- Etkin kökler için `(TenantId, CustomerId)` üzerinde tekillik (`CurrentStatus = Active`). Yeni temasla ikinci etkin söz sessizce yaratılamaz.
- Kök, revizyon, kaynak temas ve yerine geçen söz bağlantıları aynı işletme/müşteriye aittir; çapraz müşteri/tenant bağlantısı reddedilir.
- Kök başlığı ve son revizyonun durumu/numarası uyumlu olmalı. Yeni revizyon eklenip başlık güncellenemiyorsa işlem tümüyle geri alınır.

Bu koşullar henüz çalışan migration değildir. Kilit/sürüm/unique violation/HTTP hata davranışı ve tekrar istek anahtarının fiziksel saklanması sonraki uygulama adımında kesinleştirilip test edilecek.

### 10.3 Revizyon alanları

| Alan | Kural |
| --- | --- |
| `Id`, `TenantId`, `CustomerId`, `PromiseId` | UUID'ler; sunucu ve doğrulanmış kaynaklardan. Sözün kök kimliği revizyonlar arasında sabit. |
| `Revision` | 1'den başlar; her kabul edilmiş değişiklikte bir artar. Kayıt zamanları eşit olsa da sıra belirgindir. |
| `Action` | `Created`, `Corrected`, `Rescheduled`, `Cancelled`, `Superseded`, `Closed`. |
| `PreviousAmount`, `Amount` | TRY decimal tutar. İlk revizyonda önceki null; sonraki revizyonlarda önceki değer bir önceki revizyonun son değerine eşit. |
| `PreviousPromisedFor`, `PromisedFor` | Türkiye `DateOnly` günleri; aynı önceki/sonraki kuralı. İptalde tarih null yapılarak bilgi silinmez. |
| `PreviousStatus`, `Status` | İlk önceki durum null; güncel yaşam döngüsü durumu aşağıdaki tablodan. |
| `PreviousContactId`, `ContactId` | O revizyonun etkin kaynak teması. Kök ilk teması korur; yeni müzakere yeni Reached temasıyla izlenir. |
| `ReplacedByPromiseId` | Yalnız `Superseded` işleminde zorunlu; aynı müşterinin yeni kök kimliği. Yeni kökte `ReplacesPromiseId` ters bağlantısı korunur. |
| `CustomerReceivableAtChange` | Tutar/gün doğrulaması yapılan işlemlerde sunucunun o komut için okuduğu güncel pozitif müşteri alacağı. İptal/kapatma gibi borç gerektirmeyen işlemlerde null olabilir; ilk kayıt bağlamını ezmez. |
| `Reason` | Bütün revizyonlarda trim sonrası **1–500 karakter**, zorunlu. İlk kayıt için de kısa oluşturma gerekçesi; boşluk-only veya sessiz varsayılan gerekçe yok. |
| `CreatedAtUtc`, `CreatedByUserId`, `CreatedByName` | Değişikliğin sunucuda kabul anı ve aktörü. Kullanıcının girdiği temas zamanı bu alanların yerine geçmez. |

İptal/kapatma revizyonunda tutar, söz günü ve etkin temas önceki değerleriyle korunur; değişen şey durum ve gerekçedir. Sadece aynı tutar/gün/durum/temasla yeniden “kaydet” geçmişe yeni satır eklemez; kullanıcıya değişiklik olmadığı bildirilir. Aynı komutun ağ nedeniyle tekrar gönderimi de yeni revizyon üretmemeli; ayrıntısı sonraki uygulama adımındadır.

### 10.4 İşlemler ve durum geçişleri

| İşlem | Ön koşul | Kimlik / yeni durum | Anlamı |
| --- | --- | --- | --- |
| Oluştur (`Created`) | Etkin söz yok; aynı müşteriye yeni Reached teması; geçerli borç/tutar/gün | Yeni kök, revizyon 1, `Active` | İlk müşteri taahhüdü. |
| Düzelt (`Corrected`) | `Active`; gerçek bir veri giriş hatası | Aynı kök, sonraki revizyon, `Active` | Hatalı tutar veya gün düzeltilir. Gerekçe hatayı açıklar; eski değer geçmişte görünür. |
| Yeniden planla (`Rescheduled`) | `Active`; yeni Reached teması | Aynı kök, sonraki revizyon, `Active` | Aynı taahhüt yeni görüşmeyle ertelenir veya tutarı yeniden kararlaştırılır. Kaynak temas yeni görüşmeye taşınır; kök ilk teması korur. |
| İptal et (`Cancelled`) | `Active` | Aynı kök, sonraki revizyon, `Cancelled` | Yanlış alınmış/geri çekilmiş söz izlenmez; iptal tahsilat değildir. |
| Yeni sözle değiştir (`Superseded`) | `Active`; yeni Reached teması; geçerli yeni söz | Eski kök `Superseded`, yeni kök `Active` | Farklı taahhüt yeni kimlikle açılır; eski/yeni kökler karşılıklı bağlanır. |
| Takipten çıkar (`Closed`) | `Active` | Aynı kök, sonraki revizyon, `Closed` | Kullanıcı bu sözün idari takibini gerekçeyle sonlandırır; “ödendi” anlamına gelmez. |

`Cancelled`, `Superseded` ve `Closed` ilk sürümde terminal durumlardır. Eski kök yeniden etkinleştirilmez; yeniden söz alınırsa yeni temas ve yeni kökle geçmişe eklenir. Tek bir temasın birden fazla yeni kök oluşturmasına izin verilmez. İptal/yenileme yeni bir gerçek temas yaratmaz; varsa kullanıcının gerçekten kaydettiği temas bağlanır.

Yeni sözle değiştirme, **eskiyi sonlandırma + yeniyi oluşturma + iki yönlü bağlantı** olarak tek atomik işlemdir. Herhangi bir doğrulama başarısızsa eski söz etkin kalır; yeni kök/revizyon veya yarım bağlantı oluşmaz. Tek etkin söz tekilliği nedeniyle transaction içinde önce eski kökün etkinliği sonlandırılıp yeni kök eklenebilir; commit öncesindeki ara durum kullanıcıya başarılı işlem olarak sunulmaz.

`Active` burada **idari olarak izlenen söz** demektir; ödenmedi demek değildir. Vadesi geçmiş veya tahsilatla karşılanmış görünmesi tek başına bu geçmişe `Closed` yazmaz. `Cancelled/Closed` durumuna geçirmek de ödeme gerçekleşmesini değiştirmez. Tahsilatla karşılanma ve gecikme göstergeleri bölüm 14’teki okuma sırasında hesaplanır. Sözün kayıtlı durumu bu hesapla değişmez.

### 10.5 Tutar, tarih ve temas doğrulaması

- Oluşturma ve yeni kökle değiştirme: bölüm 5'teki `0 < Amount <= güncel müşteri alacağı`, para hassasiyeti ve 2000–2100 tarih sınırları geçerlidir. Yeni müşteri rolü/aktiflik kontrolleri de uygulanır.
- Aynı kökte **tutar gerçekten değişiyorsa**, yeni tutar o komuttaki pozitif alacağı aşamaz. Örneğin eski söz 500 TL, güncel alacak 300 TL iken 400 TL'ye değişiklik kabul edilmez; 300 TL veya altı yeni tutar girilmelidir.
- Yalnız gün değişiyorsa ve alacak hâlâ pozitifse eski tutar korunabilir: aynı örnekte 500 TL/6 Kasım sözü 500 TL/9 Kasım olabilir. Güncel alacak 300 TL ayrıca gösterilir; tarih değişikliği tutarı gizlice 300 TL yapmaz. Bu istisna yeni söz/tutar artışı olarak kullanılamaz.
- Alacak sıfırsa yeni söz, tutar değişikliği veya yeniden planlama yapılmaz; eski söz geçmişi korunur. Yetkili kullanıcı gerekçeyle iptal/takipten çıkarma yapabilir. Bu işlemler pozitif borç şartına bağlı değildir ve yeni tahsilat oluşturmaz.
- `Corrected` işleminde etkin kaynak temas değişmez; yeni gün bu temasın Türkiye gününden önce olamaz. Yanlış temasın kendisi değiştirilecekse geçmişi silen düzeltme yerine yeni doğru temasla yeni sözle değiştirme kullanılır.
- `Rescheduled` ve `Superseded` işlemlerinde yeni kaynak temas `Reached`, aynı müşteri/tenant ve önceki etkin temas zamanından daha erken olmayan gerçek bir görüşme olmalıdır. Yeni söz günü yeni temasın Türkiye gününden önce olamaz. Böylece geç girilmiş eski temas, yeni müzakere gibi geçmişi geriye taşımaz. Eşit zaman tek başına revizyon sırasını belirlemez.
- Geçmiş bir görüşmenin sonradan girilmesi hâlâ mümkündür: söz günü bugün geçmişte kalabilir. Revizyonun `CreatedAtUtc` anı geriye alınmaz ve eski revizyonun arasına yeni satır sokulmaz.
- Pasif müşterinin geçmişi okunabilir. Yeni/düzeltilmiş/yeniden planlanan söz aktif müşteri gerektirir; mevcut sözü gerekçeyle iptal/takipten çıkarma yeni söz yaratmadığından pasif müşteride de izinli olabilir. Bu dar istisna, sonraki yetki uygulamasında açıkça test edilmelidir.

Yeni görüşme sırasında mevcut açık takip işi korunur. Söz gününü ertelemek takip gününü veya onun tamamlanma durumunu sessizce değiştirmez. Yeni sözle değiştirmede eski söze bağlı açık takip de eski kimliğini korur; arayüz “Önceki söze bağlı takip” diye göstermeli ve kullanıcıya açık bir takip güncelleme kararı sunmalıdır. Yeni söz ve takip birlikte değiştirilecekse birlikte doğrulanıp tek transaction'da kaydedilmelidir.

### 10.6 Geçmişin gösterimi ve kabul örnekleri

Geçmiş müşteri/söz bazında sayfalı ve revizyon sırasıyla okunur. Her satır işlem adı, önceki → sonraki tutar/gün/durum, gerekçe, kaydeden, kayıt anı ve kaynak temas bağlantısını gösterir. İptal edilen veya yerine yeni söz gelen kayıtlar gizlenmez. Görünen sayfanın son satırı güncel söz diye seçilmez; güncel başlık/son revizyon ayrıca okunur. Not ve gerekçe public satış/ekstre/WhatsApp metnine kendiliğinden dahil edilmez.

| Örnek | Kabul koşulu |
| --- | --- |
| 500 TL/6 Kasım ilk söz oluşturulur | Yeni kimlik, `Created`, revizyon 1, önceki alanlar null; gerekçe/kullanıcı/kayıt anı var. |
| Operatör ilk söz gününü yanlış girmiştir; 6 → 7 Kasım düzeltir | Aynı kimlik, revizyon 2, `Corrected`; eski gün ve düzeltme gerekçesi korunur. Satış vadesi değişmez. |
| Müşteri yeni görüşmede 9 Kasım'a erteler | Aynı kimlik, `Rescheduled`, yeni Reached temas; eski temas ve bütün ara günler geçmişte. |
| Aynı söz için aynı değerlerle farklı anahtarla kaydetme istenir | Anlamsız revizyon oluşmaz. Aynı anahtarla tekrar istek ayrı idempotency kuralına tabidir. |
| Söz iptal edilir | Son revizyonda `Cancelled`; tutar/gün kaybolmaz, mali hareket oluşmaz. |
| Eski 500 TL sözü yeni 300 TL taahhütle değiştirilir | Eski kök `Superseded`, yeni kimlik revizyon 1 `Active`; karşılıklı bağlantı ve gerekçe var, tek etkin söz kalır. |
| Yeni söz tutarı güncel alacaktan büyük olduğu için değiştirme reddedilir | Eski sözün durumu/revizyonu değişmez; yarım yeni kök yok. |
| Sözün tutarı 500 TL, alacak sonradan 300 TL olmuştur; yalnız gün ertelenir | Eski 500 TL tutar korunur, güncel 300 TL ayrıca görünür; 500 TL borç veya tahsilat üretilmez. |
| Aynı durumda tutar 400 TL'ye değiştirilmek istenir | Yeni tutar güncel 300 TL alacağı aştığı için reddedilir. |
| Alacak sıfırlanmışken söz takipten çıkarılır | Gerekçeli `Closed` revizyonu; gerçek ödeme değerlendirmesi ayrı kalır. |
| Takip tamamlandı diye söz “ödendi” yapılmak istenir | Takip tamamlamak söz durumu veya tahsilat belgesi üretmez. |
| Söz 9 Kasım'a ertelenir; eski takip 7 Kasım'dadır | Takip 7 Kasım kalır; birlikte açıkça güncellenmedikçe otomatik taşınmaz. |
| Terminal eski söze yeniden erteleme istenir | Reddedilir; yeni gerçek temasla yeni söz oluşturulmalıdır. |

Bu bölüm **saklama ve geçmiş tasarım sözleşmesidir**. Fiziksel tablolar/DB yetkileri ve komut davranışları sonraki uygulama adımında bölüm 11'de eklendi. Buradaki örnekler tek başına otomatik test sonucu değildir; gerçek test kapsamı bölüm 11'de belirtilir. Henüz çalışan A3 Blazor ekranı teslim edilmedi.

## 11. Veri modeli, API, yetki, sürüm ve tekrar istek uygulaması

### 11.1 Saklama ve bütünlük

Kaynaklar: [CustomerWork domain modeli](../Islek.Domain/Parties/CustomerWork.cs), [EF mapping](../Islek.Infrastructure/Persistence/CustomerWorkConfiguration.cs), [migration](../Islek.Infrastructure/Migrations/20261104164959_AddCustomerCollectionWork.cs), [CustomerWorkService](../Islek.Infrastructure/Parties/CustomerWorkService.cs), [API](../İşlek.Api/Modules/Parties/CustomerWorkController.cs).

Altı tablo eklendi:

| Tablo | Sorumluluk |
| --- | --- |
| `customer_work_states` | Müşteri başına çalışma sürümü. Başarılı her birleşik komutta `Revision` bir artar; boş müşteri ilk okumada sürüm 0. |
| `customer_contacts` | Sadece eklenen gerçek temas/girişim ve iç not. Not düzeltmek için önceki satırı değiştiren endpoint yoktur; yeni not/temas eklenir. |
| `customer_payment_promises` | Sabit kök, ilk temas/borç bağlamı ve güncel revizyon/durum başlığı. |
| `customer_promise_revisions` | Oluşturma/düzeltme/erteleme/iptal/kapatma/yeni sözle değiştirme geçmişi; önceki ve sonraki değerler. |
| `customer_follow_ups` | Güncel plan, revizyon ve varsa manuel tamamlanma bilgisi. |
| `customer_work_commands` | İşlem anahtarı, aktör/müşteriyi içeren normalize istek hash'i, istek/sonuç JSON'u, çalışma sürümü ve varsa takip işinin değişmeden önceki JSON'u. Başarılı komutun kalıcı tekrar kontrol kaydı ve takip değişikliği izi. |

Tüm tablolar EF tenant filtresi ve PostgreSQL **FORCE RLS** kullanır. İlişkiler işletme/müşteri bileşik FK'larıyla korunur. Kısmi benzersiz indeksler müşteri başına tek etkin söz ve tek açık takip işini sağlar. Temas, söz revizyonu ve komut kayıtları için UPDATE/DELETE hem uygulamada hem DB trigger'ında engellenir; runtime rolünde yalnız SELECT/INSERT vardır. Kök başlığı ve takip planında yalnız gerekli sütunlara UPDATE izni verilir; kimlik/müşteri/ilk aktör alanları runtime rolüyle değiştirilemez.

Commit anındaki ertelenmiş constraint trigger, söz başlığının son revizyonla uyumunu, kesintisiz revizyon sayısını ve önceki alanların bir önceki satırla eşleşmesini denetler. Böylece transaction içinde eski etkin başlık sonlandırılıp yeni kök oluşturulabilir; dışarıya tutarsız geçmişle commit edilemez. Gerekçe, durum/tarih/tutar, tamamlanma alanları ve enum değerleri için DB check constraint'leri de vardır.

### 11.2 Yetki ve eşzamanlılık

Tüm endpoint'ler `TenantOwner` + `TenantAccess` korumalıdır. Anonymous **401**; Employee, bütün satış izinleri açık Cashier ve yabancı işletme **403** alır. Servis de her okuma/yazmada etkin Owner üyeliğini yeniden doğrular. Mevcut Owner çerezi rol değişikliği sonrasında eski komutu replay ederek erişimi koruyamaz. Endpoint yanıtları tenant middleware'iyle `no-store, no-cache` taşır. Route'taki müşteri aynı tenant'a ait kayıtlı müşteri olmalıdır; başka müşteri/işletmeye ait temas/söz/takip bağlantıları reddedilir.

Yazmalar mevcut finansal işlemlerle **aynı işletme transaction kilidini** kullanır. Böylece güncel A2 alacağını doğrulama ile söz yazımı arasına başka tahsilat/iade giremez. `ExpectedVersion`, müşterinin son okunan `WorkVersion` değeriyle aynı olmalıdır. Söz/takip değişikliklerinde ayrıca o kaydın `ExpectedRevision` değeri kontrol edilir. İki farklı komut aynı müşteri sürümüne dayanıyorsa biri kabul edilir; diğeri **409 `customer_work_changed`** alır. EF `xmin` çakışmaları da 409'a çevrilir. Kullanıcı güncel kaydı okumadan sessizce son yazanı kazandırma yapılmaz.

Yeni not, söz revizyonu, takip planı, müşteri sürümü ve başarılı komut kaydı aynı transaction'dadır. Birleşik komutun bir bölümü geçersizse tamamı geri alınır. Yeni sözle değiştirme sırasında yeni takip geçersiz çıkarsa eski sözün etkinliği, eski sürüm, temas sayısı ve geçmiş aynen korunur. Yanlış/eski sürüm veya geçersiz komut işlem anahtarını tüketmez.

### 11.3 Endpoint'ler

Temel yol:

```text
/api/v1/tenants/{tenantId}/parties/{customerId}/collection-work
```

| İstek | Yanıt / kullanım |
| --- | --- |
| `GET /collection-work?offset=0&limit=25` | `customerId`, `workVersion`, `today`, `balance`, `activePromise`, `openFollowUp`, sayfalı `contacts`, `contactCount`, `hasMore`. Temaslar gerçek temas zamanı, kayıt anı ve UUID ile kararlı sıralanır. |
| `GET /collection-work/promises?offset=0&limit=25` | Etkin ve terminal söz kökleri, her birinin güncel revizyonuyla; toplam/sayfalama. Eski sözler kaybolmaz. |
| `GET /collection-work/promises/{promiseId}/history?offset=0&limit=25` | Seçilen sözün revizyonları, en yüksek revizyondan başlayarak; toplam/sayfalama. |
| `GET /collection-work/follow-ups?offset=0&limit=25` | Açık ve tamamlanmış takip kayıtları; toplam/sayfalama. Bu müşteri geçmişidir; işletme genelindeki filtreli liste için bölüm 12'deki ayrı route kullanılır. |
| `POST /collection-work/commands` | Zorunlu UUID `Idempotency-Key` başlığı ve `expectedVersion`; isteğe bağlı `contact`, `promise`, `followUp` bölümlerinden en az biri. Yeni komut **201**, aynı komutun kontrolü **200**. |

Okuma sayfa limitleri 1–100, varsayılan 25; offset en az 0. Tanımlı sayfalama parametreleri yinelenemez. Geçersiz girdi/eksik anahtar/saat dilimi bulunmayan zaman **400**, bulunmayan/yabancı müşteri kaynağı **404** döner. Model binding, cookie/CSRF ve mevcut oturum doğrulaması korunur.

Örnek birleşik komut; öncesinde müşterinin pozitif güncel alacağı bulunmalı ve çalışma sürümü okunmalıdır:

```json
{
  "expectedVersion": 0,
  "contact": {
    "contactedAt": "2026-11-04T10:30:00+03:00",
    "channel": "Phone",
    "outcome": "Reached",
    "note": "Cuma kısmi ödeme yapacağını söyledi."
  },
  "promise": {
    "action": "Created",
    "id": null,
    "expectedRevision": 0,
    "reason": "Görüşmede ödeme sözü alındı.",
    "amount": 500,
    "promisedFor": "2026-11-06"
  },
  "followUp": {
    "command": "Plan",
    "id": null,
    "expectedRevision": 0,
    "reason": "Ödemeyi teyit etmek için takip planlandı.",
    "followUpOn": "2026-11-07",
    "action": "Call",
    "instruction": "Kısmi ödemeyi teyit et."
  }
}
```

Temas zamanı ISO 8601 `T` ayıracı, saniye ve `Z`/açık offset içermelidir; UTC ve saniye hassasiyetine normalize edilir. Gelecekteki temas kabul edilmez. Not trim edilir. Yeni söz bu komuttaki yeni Reached temasıyla oluşturulur. Takipte bağlantı verilmezse komuttaki yeni temas ve değişen söz kullanılır; açık takip varsa bu yeni Plan yerine açıkça Change ile güncellenmelidir.

Promise `action`: `Created`, `Corrected`, `Rescheduled`, `Cancelled`, `Superseded`, `Closed`. İlk işlemde id null/revizyon 0; değişikliklerde kök UUID ve mevcut revizyon gerekir. İptal/kapatmada tutar/gün gönderilmez. Corrected kaynak teması korur; yeni temasla değişiklik Rescheduled veya Superseded kullanır. Superseded yanıtı yeni söz kökünü verir; eski kökün geçmişi karşılıklı bağlantıyı korur.

Follow-up `command`: `Plan`, `Change`, `Complete`. Plan'da id null/revizyon 0; Change/Complete'de UUID ve mevcut revizyon gerekir. Plan/Change tarih, yapılacak iş, talimat ve gerekçe alır; gerekirse `contactId`/`promiseId` verilir. Complete sadece gerekçe, `outcome` (`Contacted`, `NoAnswer`, `NoFurtherAction`, `Other`) ve `completionNote` alır; tarihi/planı aynı anda değiştirmez. Tamamlama gerçek tahsilat veya gerçekleşmiş temas uydurmaz.

Komut yanıtı `workVersion`, varsa oluşturulan `contactId`, değişen `promise` ve değişen `followUp` içerir. Değişmeyen bölümler null olabilir; tam güncel müşteri durumu GET ile okunur. Söz görünümünde `id`, ilk temas/borç bağlamı, `replacesPromiseId` ve `current` revizyon bulunur. Geçmişteki önceki/sonraki alanlar, gerekçe, aktör ve kayıt anı okunabilir.

### 11.4 Tekrar istek sözleşmesi

Başarılı istek anahtarı tenant içinde kalıcı saklanır. Hash; müşteri, doğrulanmış aktör, beklenen sürümler ve normalize komut içeriğini kapsar. Metin trim'i, eşdeğer UTC/offset zamanları ve `200`/`200.00` gibi eşdeğer decimal gösterimleri aynı komutu verir.

- Aynı anahtar + aynı komut: yeni not/revizyon/tahsilat üretmeden **ilk başarılı yanıtın alan değerleri** döner; JSON nesne anahtarlarının sırası sözleşme değildir.
- Sonradan müşteri/söz değişmiş olsa bile aynı başarılı komut kontrolü ilk `workVersion` ve ilk sonucu döndürür; güncel durumu görmek için GET kullanılır. Replay'de beklenen sürümün eskimiş olması tek başına hata değildir.
- Aynı anahtar + başka içerik/müşteri/aktör: **409 `customer_work_key_conflict`**. Eski komut sessizce yeni içerikle uygulanmaz.
- Aynı anahtarla eşzamanlı iki istek: bir 201, bir 200; tek komut/geçmiş satırı oluşur.
- Yanıt kaybolduysa istemci aynı payload ve aynı anahtarı korumalıdır. Yeni anahtarla yeni işlem denememelidir. A3 Blazor formu/pending store bu adımda eklenmedi; sonraki ekran geliştirmesinde bu sözleşmeye bağlanacak.

### 11.5 Doğrulama ve teslim sınırı

[CustomerWorkTests](../Islek.Tests/Parties/CustomerWorkTests.cs) içindeki 9 PostgreSQL testi: birleşik temas/söz/takip, gerekçeli revizyon, atomik yeni sözle değiştirme ve geri alma, kalıcı replay, farklı payload anahtar çakışması, iki gerçek bağlantıda eşzamanlı söz oluşturma/erteleme, eski sürüm, kaynak temas/tenant kontrolü, not ve saat dilimi doğrulaması, çok küçük decimal girdi, güncel borç sınırı, sadece gün değişiminde eski tutarı koruma, sıfır borç/pasif müşteri ve gerekçeli kapatma, temasların gerçek zamana göre sıralaması, takip tamamlama, RLS, DB geçmiş değişmezliği, başlık/geçmiş tutarlılığı, API cookie/CSRF/Owner/Cashier/yetki iptali ve cache korumasını kapsar.

4 Kasım 2026 tam paket: `python3 scripts/dev-db.py test` — **345 başarılı, 0 hatalı, 0 atlanan**. Derleme başarılı; `dotnet ef migrations has-pending-model-changes --project Islek.Infrastructure --context IslekDbContext --no-build` bekleyen model farkı bulmadı. `git diff --check` temiz. Bu teslimde Blazor değişmediği için yeni tarayıcı akışı çalıştırılmadı; A3 paket kabulü tamamlanmış sayılmaz.

Yerel şema/izin güncellemesi için mevcut `python3 scripts/dev-db.py migrate` akışı kullanılır. Migration `20261104164959_AddCustomerCollectionWork`, altı tablo/RLS/constraint/trigger'ları ekler; çalışma rolü izinleri [grant-runtime.sql](../scripts/grant-runtime.sql) ile verilir. Eski satış/tahsilat verileri dönüştürülmez, örnek müşteri/temas eklenmez. Yeni API için yeni derlemeyi kullanan uygulama gerekir.

4 Kasım 2026 yerel uygulama: `python3 scripts/dev-db.py migrate` başarılı; yeni A3 migration'ı ve runtime GRANT'ları geliştirme veritabanına uygulandı. Test verileri ayrı geçici veritabanlarında kaldı.

İşletme bazlı sunucu sorgusu/filtreleri bölüm 12'de eklendi. Öncelik sırası bölüm 12.4 altında tanımlandı. Tahsilatla söz değerlendirmesi bölüm 14 altında tanımlandı.

## 12. İşletme bazlı çalışma listesi ve filtreler

Kaynaklar: [CustomerWorkListQuery](../Islek.Infrastructure/Parties/CustomerWorkListQuery.cs), [CustomerWorkListController](../İşlek.Api/Modules/Parties/CustomerWorkListController.cs), [PostgreSQL testleri](../Islek.Tests/Parties/CustomerWorkListTests.cs).

```http
GET /api/v1/tenants/{tenantId}/collection-work?filter=TodayCalls&search=istanbul&offset=0&limit=25
```

Bu route müşteri bazlı `/parties/{customerId}/collection-work` komut/geçmiş route'undan ayrıdır. Yalnız Owner okuyabilir; servis de etkin Owner üyeliğini doğrular. Employee/Cashier, yabancı tenant ve yetkisi sonradan kaldırılmış Owner 403; anonim kullanıcı 401 alır. Tüm yanıtlar mevcut tenant cache korumasını kullanır.

### 12.1 Satır birimi ve filtre koşulları

**Bir satır bir takip işi veya bir etkin ödeme sözüdür.** `kind = FollowUp` satırında `id` takip kimliği, `kind = Promise` satırında `id` sözün kök kimliğidir. Aynı müşterinin hem açık takip işi hem etkin sözü varsa iki ayrı iş satırı görülebilir. Anahtar `(kind, id)`; müşteri sayısı ve iş sayısı farklıdır. Tamamlanan takipler müşteri başına son kayıtla sınırlandırılmaz; tüm tamamlanmış takip işleri sayfalı olarak okunur.

| `filter` | Koşul |
| --- | --- |
| `AllOpen` (varsayılan) | Tamamlanmamış takip işleri + etkin ödeme sözleri. İptal/kapatma/yeni sözle değiştirme nedeniyle terminal olan sözler dahil değil. |
| `TodayCalls` | Tamamlanmamış takip, `Action = Call`, `FollowUpOn = today`. Bugünkü WhatsApp/ziyaret işleri ve önceki günün tamamlanmamış araması bu filtrenin içinde değil. |
| `OverdueFollowUps` | Tamamlanmamış takip, `FollowUpOn < today`; bütün takip eylemleri dahil. Önceki günlerden kalan işleri ayrıca görünür tutar. |
| `OverduePromises` | Etkin sözün güncel revizyonunda `PromisedFor < today` ve tahsilatla karşılanmamış tutar bulunur. |
| `CompletedFollowUps` | `CompletedAtUtc != null`; plan günü değil manuel tamamlanma kaydı belirleyici. Erken tamamlanan gelecek plan da burada görünür. Yeni açık işinin bulunması önceki tamamlanan işi gizlemez. |

`OverduePromises` günü geçmiş ve kalan tutarı pozitif olan etkin sözleri getirir. Tam karşılanan etkin sözler `AllOpen` kapsamındaki etkin kayıtlar arasında en sonda görünür. Tahsilat hesabı ve sözün idari durumu için bölüm 14’e bakın.

Pasif müşterinin mevcut işleri/geçmişi görünür ve `isActive = false` taşır. Genel Müşteri ve yalnız tedarikçi kartları kapsam dışıdır. Manuel takip tamamlamak etkin sözün durumunu değiştirmez. Bir sözü ertelemek açık takip gününü otomatik değiştirmez. FollowUp satırının `relatedPromiseId` alanı kaynak bağlantıdır; bağlandığı söz sonradan terminal olmuş olabilir. Bu alan müşterinin mutlaka güncel etkin sözü diye yorumlanmaz.

### 12.2 Arama, toplamlar ve sayfalama

`search`: trim sonrası en fazla 200 karakter; güncel müşteri kodu/adında düz metin araması. `%`, `_` ve ters eğik çizgi joker sayılmaz. Türkçe `I/İ/ı/i` ve `Ç/Ğ/Ö/Ş/Ü` büyük/küçük harf eşlemesi A2 yaklaşımıyla aynıdır. Diğer aksanlar kaldırılmaz. Boş arama bütün kapsamı alır.

`offset`: en az 0; `limit`: 1–100, varsayılan 25. Sayfa dışındaki offset boş satır listesi verir; toplamlar korunur. Tanımlı parametrelerin tekrarı, bilinmeyen filtre, çok uzun arama veya geçersiz sayfalama **400 ProblemDetails** döndürür.

Yanıt alanları:

- `today`, `timeZone = Europe/Istanbul`, `requestedAtUtc`: saat bir kez okunur; bütün gün karşılaştırmaları aynı Türkiye gününü kullanır. Tarih seçimi veya tarayıcı yerel saatine göre filtre yok.
- `filter`, `search`, `promisePaymentEvaluation`: uygulanan kapsam ve ödeme değerlendirme sınırı.
- `counts`: aramaya uyan bütün kayıtlarda `openItems`, `todayCalls`, `overdueFollowUps`, `overduePromises`, `completedFollowUps`. Seçilen filtre/sayfa bu üst kategori sayaçlarını değiştirmez. Gruplar örtüşebilir; sayaçlar toplanarak yeni toplam üretilmez.
- `totalCount`: seçilen filtredeki bütün iş satırları; `customerCount`: aynı kapsamdaki farklı müşteri sayısı. `offset`, `limit`, `hasMore`, `entries`: satır sayfalaması.

Her satırda müşteri kimliği/kodu/adı/aktifliği, `workVersion`, işin/sözün `revision` değeri, `dueOn`, türüne göre eylem veya söz tutarı, kaynak temas/söz bağlantısı, açıklama, varsa tamamlayan/sonuç/not ve müşterinin gerçek son temas zamanı bulunur. Promise satırındaki `promiseAmount` kayıtlı söz tutarıdır. FollowUp satırında null'dır; bu satırın tutarı yoktur. Son temas zamanı, en büyük gerçek temas zamanıdır; bugün girilen eski not yanlışlıkla son temas olmaz.

Müşterinin A2 güncel `receivable`, `customerCredit`, `supplierPayable`, `supplierReceivable` tutarları aynı snapshot'tan ayrı yönlerde gelir. Mali kaydı olmayan müşteri için bu tutarlar sıfır, teması olmayan müşteri için son temas null'dır. **Müşteri birden çok iş satırında bulunabileceği için satırlardaki müşteri bakiyeleri toplanmaz.** Bu API iş sayaçlarını verir; yeni bir finansal genel toplam üretmez. A2 güncel kayıt kapsamı geçerlidir: ileri işlem tarihli kesinleşmiş mali kayıtlar tutarlara dahildir.

Sorgu arama, filtre, sayım, sıralama ve sayfalamayı SQL'de yapar; tüm işleri/mali kayıtları belleğe almaz ve satır başına ayrı istek göndermez. Özetler, seçili satır/müşteri sayısı ve sayfa tek `RepeatableRead` transaction kullanır. Açık işler bölüm 12.4’teki kurallarla sıralanır. Tamamlanan işler en son tamamlanandan başlayarak gösterilir.

### 12.3 Doğrulama kapsamı

PostgreSQL senaryoları: aynı müşteride açık iş ve söz, birden fazla tamamlanmış takip, erken tamamlanan iş, bugün araması/WhatsApp ayrımı, geciken takip, sadece en son söz revizyonunun etkisi, iptal/kapatma/yeni sözle değiştirmede terminal sözlerin hariç tutulması, tahsilatla borcu sıfırlanan etkin sözün değerlendirilmediğinin korunması, pasif müşteri, sıfır mali kayıt/temas, Türkçe ve joker içeren arama, 101 işte sayfa dışı offset ve tam sayaçlar, Türkiye gece yarısı, sayaç okuması ile sayfa okuması arasına giren takip tamamlamasında snapshot tutarlılığı, havuz bağlantılarında dolu tenant listelerinin ayrılması, Owner/rol/üyelik iptali ve cache kontrolleri.

4 Kasım 2026: `python3 scripts/dev-db.py test --filter 'FullyQualifiedName~CustomerWork|FullyQualifiedName~CustomerReceivablesTests'` — **23 başarılı, 0 hatalı, 0 atlanan**; 5 çalışma listesi, 9 A3 komut ve 9 A2 borç testi. Derleme başarılı; `git diff --check` temiz. Bu API adımında Blazor değişmediği için tarayıcı testi çalıştırılmadı.

Çalışma listesi sorgusu mevcut A3/A2 kayıtlarını okur. Blazor çalışma listesi bölüm 15’te açıklanır.

### 12.4 Açık işlerin öncelik sırası

Açık işlerde ilk ölçüt işin türü ve Türkiye gününe göre tarihidir. Uygulanan `priorityReason` API'de her satırla birlikte döner.

| Sıra | `priorityReason` | Görüntülenebilecek açıklama |
| --- | --- | --- |
| 1 | `OverduePromise` | Ödeme sözü günü geçmiş |
| 2 | `OverdueFollowUp` | Takip günü geçmiş |
| 3 | `PromiseDueToday` | Ödeme sözü bugün |
| 4 | `FollowUpDueToday` | Takip bugün |
| 5 | `Upcoming` | İleri tarihli iş |

Aynı grupta aşağıdaki ölçütler sırayla uygulanır.

1. Daha erken iş veya söz günü (`dueOn`).
2. Daha yüksek gecikmiş müşteri alacağı (`overdueReceivable`). Bu tutar A2'nin dört gecikme diliminin toplamıdır.
3. Daha yüksek toplam açık müşteri alacağı (`receivable`).
4. Daha yüksek kayıtlı söz tutarı (`promiseAmount`). Takip satırındaki boş söz tutarı sıralamada sıfır olarak değerlendirilir.
5. Müşteri kodu, müşteri kimliği, iş türü ve iş kimliği. Bu alanlar eşit öncelikli satırlara kararlı sıra verir.

Örneğin aynı gün sözü geçmiş iki müşteriden gecikmiş alacağı 1.500 TL olan müşteri, gecikmiş alacağı 900 TL olan müşterinin önüne gelir. İki müşterinin tarihi ve alacak tutarları aynıysa daha yüksek söz tutarı öne çıkar. Gecikme tutarına bugün vadeli ve vadesiz borç eklenmez. Müşteri lehine tutarlar ve tedarikçi bakiyeleri ayrı alanlarında gösterilir.

Söz satırında geçerli revizyonun tarihi ve tutarı kullanılır. Takip satırı kendi plan gününü kullanır. Tam karşılanan etkin sözler `PromiseFulfilled` grubunda beş açık iş grubunun ardından gelir. Tamamlanan takiplerde `priorityReason` null olur ve sıralama tamamlanma zamanına göre yapılır. Sıralama PostgreSQL'de sayfa kesilmeden önce uygulanır.

28 Kasım 2026 doğrulamasında 24 A2/A3 PostgreSQL testi geçti. Öncelik testi farklı tür, tarih ve tutarlardaki işleri iki sayfada karşılaştırdı. Tamamlanmış kayıtların öncelik nedeni taşımadığı da doğrulandı.

## 13. Cari ayrıntısında tahsilat takibi

İşletme sahibi **Cariler → Detay → Tahsilat takibi** yoluyla müşteri bilgilerini aynı pencerede görür. Görünüm kayıtlı müşteri ve hem müşteri hem tedarikçi rolü bulunan cariler için açılır.

- Açık ve gecikmiş müşteri alacağı A2 hesabından gelir. Müşteri lehine ve tedarikçi bakiyeleri tutar varsa ayrı gösterilir.
- Etkin sözün tutarı ve tarihi ile varsa açık takip işinin günü, eylemi ve talimatı gösterilir. Söz bölümünde karşılanan tutar, kalan tutar ve tahsilat durumu görünür. Son manuel takip sonucu takip bölümünde gösterilir.
- Temaslar gerçekleşme zamanına göre en yeniden eskiye, 25 kayıtlık sayfalarda gösterilir. Tarih ve saat Türkiye saatindedir. Notlar düz metin olarak görüntülenir.
- **Yenile** aynı sayfada borcu, sözü, takibi ve temasları yeniden okur. Eksik söz, takip veya temas için ayrı boş durumlar gösterilir.

Mevcut müşteri çalışma ayrıntısı endpoint'i `today` ve A2 biçimindeki `balance` alanlarını da döndürür. Mali hareketi olmayan müşteri için bakiye alanları sıfırdır. Owner kontrolü, bakiye, söz, takip ve temas sayfası aynı veritabanı görünümünden okunur.

28 Kasım 2026 doğrulamasında 24 A2/A3 PostgreSQL testi geçti. `scripts/browser/smoke-ui.py --blazor-customer-work-details-only` akışı gerçek API ve geçici PostgreSQL ile boş durumları, 26 temasın sayfalanmasını, Türkiye saatini, tahsilat sonrası açık ve gecikmiş alacağın yenilenmesini ve 1440/390/320 pikselde pencere genişliğini doğruladı.

## 14. Ödeme sözünün tahsilatla karşılanması

Etkin söz müşteri bazında değerlendirilir. İlk sözün kaynak temas anı başlangıçtır. Bir mali kayıt, Türkiye işlem tarihi ilk temas gününe eşit veya daha sonraysa, en geç bugün tarihliyse ve sisteme ilk temas anında veya sonrasında kaydedildiyse döneme girer. Mali belgelerde işlem saati tutulmadığı için aynı günün sıralamasında sistem kayıt anı esas alınır. Geçmiş tarihli temas sonradan kaydedilse de başlangıç gerçek temas anıdır.

| İşlem | Hesaba etkisi |
| --- | --- |
| Borçlu satışa bağımsız tahsilat | Tahsilat tutarı eklenir. |
| Toplu müşteri tahsilatı | Ana belge tutarı bir kez eklenir. Satış ve devir dağıtım satırları ikinci kez sayılmaz. |
| Borçlu satış için müşteriye para iadesi | İade tutarı net tahsilattan düşülür. Ürün iadesi tek başına para hareketi sayılmaz. |
| Peşin satış ödemesi veya peşin satış para iadesi | Yeni peşin alışveriş kapsamında kalır. |
| Takip tamamlama, satış vadesi, devir düzeltmesi | Sözün mali değerlendirmesinde kullanılmaz. |

Tahsilatlar tek tek söze bağlanmadığından bu hesap aynı müşterinin dönem içindeki net borç tahsilatını gösterir. Karşılanan tutar, net tutarın sıfır ile söz tutarı arasına sınırlandırılmış değeridir. Kalan tutar söz tutarından karşılanan tutarın çıkarılmasıyla bulunur. Bir para iadesi kalan tutarı yeniden artırabilir.

Örneğin 300 TL sözden sonra 75 TL tahsilat kaydedilirse 75 TL karşılanmış, 225 TL kalmış görünür. Sonradan 25 TL para iadesi işlenirse karşılanan tutar 50 TL, kalan tutar 250 TL olur. Aynı söz düzeltilir veya ertelenirse ilk temas başlangıcı korunur ve geçerli revizyonun tutarı/tarihi kullanılır. Yeni sözle değiştirmede yeni sözün ilk teması başlangıç olur.

Cari ayrıntısı ve çalışma listesi Promise satırları `paymentProgress` alanında `netCollectedAmount`, `coveredAmount`, `remainingAmount`, `status` ve `isOverdue` döndürür. Durumlar `Unpaid`, `PartiallyPaid`, `Fulfilled` değerleridir. Gecikme, gün geçmişse ve kalan tutar pozitifse görülür. Sayaç ve filtre sunucuda aynı koşulu uygular. Değerlendirme etkin söze aittir. Söz revizyon geçmişi ve kayıtlı idari durum saklanır.

Son tamamlanan takip cari ayrıntısında `lastCompletedFollowUp` üzerinden ayrıca gösterilir. Bir manuel takip sonucu ile sözün mali durumu birbirinden bağımsızdır. Hesap mevcut model üzerinden çalışır ve yeni migration gerektirmez.

25 PostgreSQL testi ve cari ayrıntısı Chrome akışı geçti. Testlerde kısmi ve tam karşılanma, toplu tahsilatın tek sayılması, Türkiye gün sınırı, ileri tarihli işlemler, para iadesi, aynı sözü erteleme, yeni sözle değiştirme ve manuel takip sonucunun tutarlara etkisi kontrol edildi.

## 15. Çalışma listesinden toplu tahsilat

İşletme sahibi **Genel bakış → Tahsilat çalışma listesi** yoluyla listeyi açar. Müşteri adı veya koduyla arama, takip kategorileri ve sayfalama mevcut çalışma listesi API’sini kullanır. Satırlar sunucunun öncelik sırasına göre gösterilir.

Aktif müşterinin açık alacağı pozitifse satırdaki **Toplu tahsilat** düğmesi mevcut tahsilat penceresini müşteri kimliğiyle açar. Açık kalemler ve uygun hesaplar bu pencerede yeniden yüklenir. Tutara ve dağıtıma kullanıcı karar verir.

Pencere kapanınca çalışma listesi aynı arama, kategori ve sayfayla yenilenir. Tahsilat, seçili kategorideki son sayfayı boşalttıysa geçerli son sayfa açılır. Söz tam karşılandığında geciken sözler sayacı ve liste güncellenir.

Derleme ve `scripts/browser/smoke-ui.py --blazor-work-list-collections-only` Chrome akışı geçti. İki farklı müşteriden doğru pencerenin açılması, vazgeçme, borcu olmayan satırda işlem düğmesinin görünmemesi, filtreyi koruyarak kısmi ve tam söz karşılanması ve 390/320 piksel telefon görünümü doğrulandı.

## 16. Güncel borç hatırlatması

**Genel bakış → Tahsilat çalışma listesi → Hatırlatma hazırla** adımı aktif ve açık alacağı bulunan müşterilerde kullanılabilir. Pencere, müşteri telefonunu ve A2 açık alacağını yeniden okur. Mesaj müşteri adı, işletme adı, Türkiye günü, açık borç ve varsa gecikmiş borç tutarıyla hazırlanır.

- **Mesajı kopyala**, düzenlenmiş metni panoya alır. Pano erişimi engellenirse metin seçilir.
- **WhatsApp’ta aç**, düzenlenmiş metinle bilgisayarda WhatsApp Web’e, telefonda WhatsApp bağlantısına yönlendirir. Kayıtlı telefon varsa müşteri sohbeti hedeflenir. Telefon yoksa kullanıcı alıcıyı seçer ve gönderimi WhatsApp’ta tamamlar.
- **Güncel borçla yeniden hazırla**, bakiyeyi tekrar okuyup taslağı yeniler. Açık borç sıfırsa pencere boş borç durumunu gösterir ve paylaşım seçenekleri kapanır. Listeye dönüşte arama, kategori ve geçerli sayfa korunur.

`GET /api/v1/tenants/{tenantId}/parties/{customerId}/collection-work/reminder` mevcut Owner ve işletme erişim kurallarını kullanır. Yanıt önbelleğe alınmaz. **WhatsApp’ta aç** işlemi bölüm 17’deki yönlendirme isteğini kaydeder.

25 A2/A3 PostgreSQL testi ve çalışma listesi Chrome akışı geçti. Liste açıkken yapılan tahsilat, düzenlenen metnin kopyalanması, kayıtlı telefonla masaüstü ve mobil bağlantılar, telefon yokken alıcı seçimi ve borç kapanınca paylaşımın kaldırılması doğrulandı.

## 17. WhatsApp hatırlatma geçmişi

Geçmiş, çalışma listesindeki hatırlatma penceresinde ve **Cariler → Detay → Hatırlatma geçmişi** yolunda açılır. Borç kapandıktan sonra da cari kartından okunabilir.

| Alan | Kaynak ve anlamı |
| --- | --- |
| WhatsApp açma isteği | Kullanıcının WhatsApp bağlantısını açma eylemi, aktörü ve sunucunun kayıt zamanı. Tarayıcı yeni sekmeyi engellese de açma isteği gerçekleşmiş olabilir. |
| Kullanıcı gönderim beyanı | Kullanıcı kendi açma kaydında açıkça **Gönderdim** seçtiğinde kaydedilir. Mesajı kopyalayıp başka yoldan gönderdiyse **Ayrı gönderim beyanı ekle** ile açma zamanı boş bir kayıt oluşturabilir. |
| Sağlayıcı teslim durumu | Şu an API'nin döndürdüğü `Unavailable` değeri ekranda **Teslim bilgisi yok** olarak görünür. Doğrulanmış teslim olaylarının alınması, gönderilen mesajla eşleştirilmesi ve görünümü A10 sağlayıcı entegrasyonu kapsamında. |

Geçmiş, müşteri kimliği, aktör ve zamanlardan oluşur. Mesaj gövdesi ve alıcı telefonu geçmiş kaydına alınmaz. Hatırlatma geçmişi ayrı tutulur ve cari temas/söz/borç durumunu değiştirmez. Aktör kendi gönderim beyanını kaydedebilir. Aynı deneme kimliğiyle tekrar gönderilen kayıt isteği ikinci satır oluşturmaz veya ilk zamanları değiştirmez.

Owner ve işletme erişim kontrolleri geçerlidir. `GET /api/v1/tenants/{tenantId}/parties/{customerId}/collection-work/reminder-attempts` sayfalı geçmişi okur. `PUT` ile altındaki `{attemptId}` yoluna `WhatsAppOpenRequested` veya `UserReportedSent` eylemi yazılır. Kullanıcı isteğiyle sağlayıcı teslim alanına yazılamaz.

26 PostgreSQL testi ve çalışma listesi Chrome akışı geçti. İki ayrı açma isteği, tek denemede açık kullanıcı beyanı, beyan sonrasında teslim bilgisinin bilinmemesi, açma isteği olmadan beyan, yetkisiz istekler ve borç kapandıktan sonra cari kartından geçmişe erişim doğrulandı. `AddCustomerReminderAttempts` göçü ve rol izinleri yerel geliştirme veritabanına uygulandı.

## 18. A3 senaryo doğrulaması ve paket kabulü

İşletme sahibi **Cariler → Detay → Tahsilat takibi** üzerinden temas kaydedebilir, ödeme sözü oluşturup gerekçesiyle düzenleyebilir ve takip işini planlayıp tamamlayabilir. Ödeme sözünün karşılama durumu gerçek tahsilatlardan hesaplanır. Manuel takip sonucu kendi alanında gösterilir.

| Senaryo | Kabul ölçütü |
| --- | --- |
| Söz değişikliği | Yeni geçerli tutar ve tarih gösterilir. Gerekçe, önceki revizyon ve aktör saklanır. Aynı söz ertelendiğinde daha önce sayılan tahsilat değerlendirmeye dahil kalır ve satış vadesi korunur. |
| Kısmi ödeme | 300 TL sözden sonra 75 TL tahsilatta 225 TL kalır. Söz tutarı 280 TL olarak düzeltilirse aynı tahsilatla 205 TL kalır. Manuel takibin tamamlanması bu tutarları değiştirmez. |
| Borcun kapanması | Tam tahsilat sonrası açık borç sıfırdır. Yeni söz, toplu tahsilat ve güncel borç hatırlatması kapalıdır. Mevcut söz gerekçe ile takipten çıkarılabilir ve hatırlatma geçmişi cari kartından okunabilir. |
| Eşzamanlı düzenleme | Ayrı bağlantılardaki iki yetkili kullanıcı aynı söz revizyonunu düzenlerse ilk kesinleşen işlem kazanır. İkinci işlem çakışma alır. Ekranda **Güncel kaydı yükle** ile son sürüm görülür. Aynı istek anahtarı ve içerikle yeniden deneme tek değişiklik üretir. |

- `python3 scripts/dev-db.py test` ile .NET/PostgreSQL paketinde **353 test başarılı**, 0 hatalı ve 0 atlanan. Eşzamanlı test, iki farklı Owner üyeliğiyle kazanan revizyonun tutarını ve aktörünü doğrular. [PostgreSQL senaryoları](../Islek.Tests/Parties/CustomerWorkTests.cs)
- `scripts/browser/smoke-ui.py --blazor-customer-work-details-only` ile temas, söz, takip oluşturma ve düzenleme, manuel sonuç, kısmi ve tam tahsilat, eski sürüm uyarısı ve güncel kaydı yükleme doğrulandı. 1440, 390 ve 320 pikselde görünüm, 320 pikselde gerekçeli söz kapatma kontrol edildi. [Cari ayrıntısı senaryosu](../scripts/browser/blazor_customer_work_details.py)
- `scripts/browser/smoke-ui.py --blazor-work-list-collections-only` ile seçili müşteriyle toplu tahsilat, filtreyi koruyarak dönüş, borç kapanınca hatırlatma seçeneklerinin kapanması ve geçmişin okunabilmesi doğrulandı. [Çalışma listesi senaryosu](../scripts/browser/blazor_work_list_collections.py)
