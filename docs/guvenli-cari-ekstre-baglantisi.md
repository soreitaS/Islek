# A4 — Güvenli cari ekstre bağlantısı

## 1. Paylaşım sözleşmesi

A4 bağlantısı, işletme sahibinin seçtiği tek carinin belirli tarih kapsamındaki ekstresini alıcıya açan, salt okunur ve süreli bir erişim yetkisidir. Bağlantı oluşturulurken cari, işletme ve dönem kapsamı sabitlenir. Hareketler ve bakiyeler bağlantı açıldığında geçerli defter kayıtlarından yeniden hesaplanır. Bağlantıyı elinde bulunduran kişi, geçerlilik süresince bu kapsama erişebilir.

| Görünüm | Kapsam ve veri kaynağı | Erişim |
| --- | --- | --- |
| Satış özeti bağlantısı | Tek satışın bağlantı oluşturulduğunda kaydedilen özeti. Sonraki tahsilatlar o özeti güncellemez. | Mevcut `/s/{token}` adresi ve satış paylaşım kaydı. |
| Güvenli cari ekstre bağlantısı | Seçili carinin kayıtlı tarih kapsamındaki canlı ekstresi. Kapsama giren yeni veya düzeltilmiş hareketler sonraki okumaya yansır. | Cari ekstre paylaşım kaydı ve alıcı sayfası için `/e/{token}` adresi. |
| İşletme içi cari ekstre | İşletme sahibinin seçtiği cari ve filtreler. | Mevcut oturumlu cari ekstre API’si. |

### Yönetim ve görüntüleme

- **İşletme sahibi** kendi işletmesindeki seçili cari için bağlantı oluşturur, durumunu görür ve iptal eder. Yönetim uçları `api/v1/tenants/{tenantId}/parties/{partyId}/statement-shares` altındadır. İşletme üyeliği ve Owner yetkisi yönetim işlemlerinde sunucuda doğrulanır.
- **Alıcı** HTTPS üzerinde `/e/{token}` ile oturumsuz, salt okunur ekstre sayfasını açar. Sunucu işletme, cari ve tarih kapsamını doğruladığı paylaşım kaydından alır. Ekstre sorgusu o işletmenin veritabanı erişim sınırı içinde çalışır. Alıcı sayfalar arasında ilerleyebilir. Başka bir cari veya farklı bir dönem seçimi için işletme sahibi yeni bağlantı oluşturur.
- **Paylaşım kaydı** işletmeyi, cariyi, tarih kapsamını, oluşturulma zamanını ve aktörü, sona erme ve iptal zamanlarını ve token özetini taşır. Ekstre hareketlerinin kopyası tutulmaz. Satış bağlantısıyla ekstre bağlantısının kayıtları ve token doğrulama kapsamları ayrıdır. Geçersiz, süresi dolmuş veya iptal edilmiş bağlantı, içerik döndürmeden aynı kullanılamıyor görünümünü verir.
- **Alıcıya açık veri** bölüm 6’daki alan listesinden üretilir. Hesaplama mantığı mevcut cari hareketleriyle mutabık olmalıdır. [Alıcı veri sözleşmesi](#6-alıcı-veri-sözleşmesi)
- **Canlı veri** ekranı dönem kapsamını, dönem kapanışını, bugünkü net bakiyeyi ve son hesaplama zamanını gösterir. Dönem dışında bugüne kadar olan hareketler sadece net bakiye hesabına girer. Bağlantıyı açmak mali hareket üretmez. [Gösterim kuralları](#3-bugünkü-bakiye-ve-son-hesaplama-zamanı).

### Uygulamada doğrulanacak örnekler

1. İşletme sahibi Kasım dönemi için bağlantı oluşturur. Daha sonra Kasım işlem tarihli bir tahsilat kaydedildiğinde yeniden açılan bağlantıda tahsilat ve düzeltilmiş dönem kapanışı görünür. Aynı satış için daha önce oluşturulmuş satış özeti ilk değerleriyle görüntülenir.
2. Geçerli ekstre bağlantısına farklı cari veya dönem parametreleri eklemek kayıtlı kapsamı genişletemez. Satış token’ı ekstre adresinde, ekstre token’ı satış adresinde erişim vermez.
3. Bağlantı iptal edildiğinde veya süresi dolduğunda sonraki açılışta ekstre içeriği gösterilmez. Cari ve dönem ayrıntıları da döndürülmez.

Bu bölüm ürün ve erişim sözleşmesini belirler. Uygulama ve doğrulama ayrıntıları sonraki bölümlerde yer alır.

[Satış paylaşımı](satis-paylasimi.md) · [İşletme içi cari ekstre](cari-ekstre.md) · [A4 görev listesi](../Islek.Tests/roadmap/README.md#4-a4--güvenli-cari-ekstre-bağlantısı)

## 2. Cari kapsamı, dönem, bakiye ve hareketler

### Cari ve tarih aralığı

- Bir bağlantı tek işletmede **tek adlandırılmış cari karta** bağlıdır. Müşteri ve tedarikçi kartları paylaşılabilir. Ortak peşin satış kartı **Genel Müşteri** paylaşım kapsamı dışındadır. Hem müşteri hem tedarikçi olan kartta aynı carinin iki taraftaki hareketleri mevcut iç ekstre gibi birlikte gösterilir. Birleşik bakiye net ekstre sonucudur ve mali mahsup kaydı oluşturmaz.
- **Başlangıç ve bitiş zorunlu ve dahil.** Aynı gün seçilebilir. Tarihler Türkiye takvim günü olarak alınır. Hareketin döneme aidiyetini belgenin **işlem tarihi** belirler. Başlangıç bitişten sonra, bitiş de bağlantının oluşturulduğu Türkiye gününden sonra olamaz. Dönem en fazla 366 takvim günü içerebilir. [Paylaşım ve sayfalama sınırları](#7-paylaşım-sınırları-ve-sayfalama)
- Tarih aralığı bağlantıya kaydedilir ve alıcının isteğiyle değişmez. Sonradan kaydedilen bir hareket işlem tarihi kapsam içindeyse dönem listesine, başlangıçtan önceyse açılışa yansır. Bitişten sonraki işlem dönem satırlarına veya kapanışına girmez.

### Bakiye hesabı

- **Açılış bakiyesi**, başlangıç gününden önceki tüm geçerli cari hareketlerinin işaretli toplamıdır. Önceki hareketlerin yalnızca toplamı açıklanır.
- **Kapanış bakiyesi** = açılış bakiyesi + dönem borç toplamı − dönem alacak toplamı. Borç ve alacak sütunları işletmenin ekstre bakış açısıyla, tutarlar TRY olarak gösterilir. Pozitif net tutar işletmenin cariden alacağı, negatif tutar işletmenin cariye borcu, sıfır ise net bakiyenin kapalı olduğu anlamına gelir. Belgeye dayalı tutarlar kayıtlı, varsa KDV dahil toplamları kullanır.
- Hareket olmayan dönemde açılış kapanışa devreder ve dönem toplamları sıfırdır. Hareketler sayfalansa da açılış, kapanış ve toplamlar bütün döneme aittir. Satır bakiyesi, önceki sayfaların hareketleri dahil, açılıştan itibaren birikir. Mevcut sıraya uyulur: işlem tarihi, aynı gün devirlerin önceliği, kayıt zamanı ve kararlı hareket sırası.
- Özet ve gösterilen satırlar tek okumada aynı veritabanı görünümünden hesaplanır. Geçmiş bir dönemin kapanışı dönem sonuna aittir.

### Gösterilecek hareketler

| Hareket | İşletme açısından dönem etkisi |
| --- | --- |
| Satış | Borç (+) |
| Satışa bağlı müşteri tahsilatı | Alacak (−) |
| Toplu müşteri tahsilatı | Alacak (−). Tahsilat belgesi bir kez sayılır. Kalemlere dağıtım ayrı hareket oluşturmaz. |
| Satış iadesi | Alacak (−) |
| Müşteriye para iadesi | Borç (+) |
| Tedarikçiden mal girişi | Alacak (−) |
| Tedarikçiye ödeme | Borç (+) |
| Alış iadesi | Borç (+) |
| Tedarikçiden para iadesi | Alacak (−) |
| Cari devir ve devir düzeltmesi | Kayıtlı cari hareketin işaretine göre borç veya alacak. Düzeltmede yeni toplam yerine yalnız fark işlenir. |

Satır, işlem türü, işlem tarihi, belge numarası, borç veya alacak tutarı ve satır bakiyesiyle gösterilir. Görüşme notu, ödeme sözü, hatırlatma, satış vadesi değişikliği ve cariye bağlanmamış kasa, stok veya gider kayıtları ekstre hareketi oluşturmaz.

### Kabul örnekleri

| Durum | Beklenen |
| --- | --- |
| Dönemden önce 240 TL satış, dönemin ilk ve tek gününde 100 TL tahsilat | Açılış 240 TL, dönem borcu 0 TL, dönem alacağı 100 TL, kapanış 140 TL. |
| Kapanışı 140 TL olan döneme sonradan, dönem işlem tarihli 20 TL tahsilat girilir | Yeniden okumada dönem alacağı 120 TL ve kapanış 120 TL. Aynı tahsilat bitişten sonraki bir işlem tarihine ait olsaydı kapanış 140 TL kalırdı. |
| Dönemden önce müşteri devri +500 TL, dönemde devir düzeltmesi −50 TL ve toplu tahsilat −150 TL | Açılış 500 TL, dönem alacağı 200 TL ve kapanış 300 TL. Dağıtım payları ayrıca sayılmaz. |
| Aynı cari için dönemde 240 TL satış, 100 TL tahsilat ve 1.200 TL mal girişi, açılış 0 TL | Dönem borcu 240 TL, dönem alacağı 1.300 TL ve kapanış −1.060 TL. |
| Açılış 140 TL ve dönemde hareket yok | Liste boş, dönem toplamları sıfır ve kapanış 140 TL. |

[Cari ekstre sorgusu](../Islek.Infrastructure/Parties/PartyStatementQuery.cs) · [Mevcut ekstre testleri](../Islek.Tests/Parties/PartyStatementTests.cs)

## 3. Bugünkü bakiye ve son hesaplama zamanı

| Gösterim | Hesap | Konum |
| --- | --- | --- |
| **Bugünkü bakiye** | Seçili carinin işlem tarihi Türkiye gününe kadar olan kesinleşmiş cari hareketlerinin işaretli toplamı. Bugünün hareketleri dahil, ileri işlem tarihli kayıtlar kapsam dışı. | Sayfanın üstünde, bakiyenin esas alındığı takvim günüyle ayrı kart. |
| **Dönem kapanış bakiyesi** | Sabit dönemin açılışı + dönem borcu − dönem alacağı. Bitiş günü dahil. | Başlangıç ve bitiş tarihleriyle birlikte dönem özetinde. |
| **Son hesaplama** | Başarılı ekstre okumasında hesaplamanın başlangıcında sunucudan alınan UTC anı. | Bugünkü bakiye kartının altında, Türkiye saatiyle `dd.MM.yyyy HH:mm` ve saat dilimi etiketi. Örnek gösterim **Son hesaplama 28.11.2026 15:42 (Türkiye saati)**. |

Her iki bakiye için bölüm 2’deki net cari hareketleri ve işaret kuralları geçerlidir. Dönem bitişi bugünden önceyse, bitiş sonrası hareketler bugünkü bakiyeye yalnız net toplam olarak yansır. Bu hareketlerin tarihleri, belge numaraları ve satırları paylaşılmaz. İşletme sahibi bağlantı oluşturmadan önce, seçili dönemin satırlarıyla birlikte aynı carinin bugünkü net bakiyesinin alıcıya açılacağını görür. Dönem bugün bitiyorsa iki tutar eşittir ve iki etiket de görünür.

Her başarılı açılış, yenileme veya sayfa geçişinde sunucu bir kez UTC saati alır. Bu andan `Europe/Istanbul` ile Türkiye günü hesaplanır. Bugünkü bakiye, dönem toplamları ve sayfa satırları aynı `RepeatableRead` işlemi içinde okunur. Son hesaplama zamanı canlı okumanın başlangıcını ifade eder. Sayfa açık kaldığı sürece son okunan tutarlar görünür. Yeni başarılı okumada tutarlar ve zaman birlikte değişir. Geçersiz bağlantıda veya başarısız okumada bakiye ve son hesaplama zamanı gösterilmez.

### Kabul örnekleri

| Durum | Beklenen |
| --- | --- |
| Geçmiş dönem 140 TL ile kapanmıştır. Bitişten sonra 60 TL tahsilat, yarının işlem tarihiyle de 30 TL tahsilat kaydedilmiştir. | Bugünkü bakiye 80 TL, dönem kapanışı 140 TL. İki işlem de dönem satırları dışında kalır. |
| Yukarıdaki örnekte dönem içine sonradan 20 TL tahsilat kaydedilir. | Yeni okumada bugünkü bakiye 60 TL, dönem kapanışı 120 TL. |
| UTC anı `2026-11-28T21:05:00Z`. | Hesap 29 Kasım Türkiye gününü esas alır. Son hesaplama `29.11.2026 00:05 (Türkiye saati)` görünür. |
| Yeni ödeme, aynı okumanın dönem ve bugünkü bakiye sorguları arasında kesinleşir. | Mevcut yanıt tek veritabanı görünümünü kullanır. Bir sonraki başarılı okuma ödemeyi işlem tarihine uygun özet ve satırlara yansıtır. |

Alıcı sayfası bugünkü bakiye kartını, dönem kapanışını ve Türkiye saatiyle son hesaplama zamanını ayrı gösterir. [Alıcı ekranı](#8-işletme-ve-alıcı-ekranları)

## 4. Bağlantı oluşturma, son geçerlilik ve iptal

Yönetim uçları aktif Owner oturumu ve ilgili işletmeye erişim ister. Oluşturma ile iptal CSRF koruması kullanır. `/e/{token}` doğrulama ucu bölüm 5’te, alıcı ekranı bölüm 8’de açıklanır.

| İşlem | Sonuç |
| --- | --- |
| `POST /api/v1/tenants/{tenantId}/parties/{partyId}/statement-shares` | `Idempotency-Key` ile `{ "from": "2026-11-01", "to": "2026-11-28", "days": 7 }` gönderilir. İlk yanıtta `201`, `link`, `/e/{token}` biçiminde `path` ve HTTPS yayın adresi yapılandırılmışsa `url` döner. Bitiş tarihi oluşturma gününü aşamaz. Geçerlilik 1, 7 veya 30 gündür ve UTC anı üzerinden işler. |
| Aynı oluşturma isteği | Aynı aktör, cari, dönem, süre ve anahtar için `200` ile kayıt durumu, `path: null` ve `url: null` döner. Geçerli bir farklı istek aynı anahtarı kullanırsa `409` döner. |
| Aynı adrese `GET` | `offset` ve `limit` ile bağlantı kimliği, dönem, aktör, zamanlar ve `Active`, `Expired` veya `Revoked` durumu listelenir. `publicBaseConfigured` yayın adresinin durumunu belirtir. |
| Aynı adresin `{id}` altına `DELETE` | İptalde ve aynı iptal tekrarlanırsa `204` döner. İlk iptal zamanı korunur. İlgili cariye ait olmayan kayıt `404` döner. |

Ham token yalnız ilk oluşturma yanıtında, `path` ve varsa `url` içinde verilir. Oluşturma yanıtı kaybolursa aynı anahtarla kaydı doğrulayıp iptal edin ve yeni anahtarla yeni bir bağlantı oluşturun. Liste, tekrar yanıtı ve veritabanı erişilebilir URL üretmek için kullanılabilecek bir token kopyası tutmaz.

Token 32 bayt kriptografik rastgele veri içerir. Ekstreye özel Data Protection kapsamı işletme ve bağlantı kimliğini doğrular. Veritabanında token’ın yalnız SHA-256 özeti yer alır. Doğrulayıcı bu özeti sabit zamanlı karşılaştırır. Süre sonu anına ulaşmış, iptal edilmiş veya doğrulanamayan bağlantı kapsam döndürmez. Kapsam, istemcinin gönderdiği cari veya dönemden bağımsız olarak RLS korumalı kayıttan alınır.

`AddPartyStatementShareLinks` migration’ı ekstre bağlantı tablosunu ve işletme satır sınırını ekler. Uygulama rolü kayıtları okuyabilir, ekleyebilir ve iptal zamanını yazabilir. [Bağlantı doğrulama testleri](../Islek.Tests/Parties/PartyStatementShareTests.cs)

Yerel geliştirme veritabanına migration ve çalışma rolü izinleri uygulandı. EF model kontrolü bekleyen şema farkı bulmadı. Odaklı cari ekstre ve satış paylaşımı testleri 8/8, tam .NET/PostgreSQL paketi 356/356 geçti.

## 5. Paylaşım erişimi ve log koruması

- **İstek sınırı.** `/e` ve alt yolları, geçersiz adresler de dahil, uygulama örneği başına IP başına dakikada 40 istek alır. Eşik aşılınca `429` ve `Retry-After` döner. Satış bağlantılarının ayrı bir kotası vardır. İstemci IP’si bağlantıdan veya yapılandırılmış güvenilir vekilden alınır.
- **Erişim kaydı.** `AddPartyStatementShareAccessLogs`, RLS korumalı ve uygulama rolü için yalnız okunabilen veya eklenebilen `party_statement_share_access_logs` tablosunu ekler. Tanınan bağlantıda deneme zamanı (UTC), bağlantı kimliği, istemci IP’si ve `Granted`, `Expired`, `Revoked` veya `Rejected` sonucu kaydedilir. Çözümlenemeyen token denemeleri ve `429` olayları uygulama logunda maskeli yer alır. İşletme sahibi kendi carisinin bağlantı geçmişini `GET /api/v1/tenants/{tenantId}/parties/{partyId}/statement-shares/{id}/access-logs` üzerinden sayfalı okuyabilir.
- **Token maskeleme.** Uygulamanın paylaşım loglarında yalnız `/e/[redacted]` veya `/s/[redacted]` görülür. ASP.NET’in istek yolu içeren hosting logları ve kapsamları kapatılır. Paylaşım yolları statik dosya ara katmanından geçmez. Caddy şablonu paylaşım erişim logunu atlar ve ters vekilin hata ve debug loglarındaki paylaşım adreslerini maskeler. [ASP.NET hosting kaynağı](https://github.com/dotnet/aspnetcore/blob/v10.0.0/src/Hosting/Hosting/src/Internal/HostingApplicationDiagnostics.cs) · [Caddy log filtreleri](https://caddyserver.com/docs/caddyfile/directives/log#filter) · [Caddy log_skip](https://caddyserver.com/docs/caddyfile/directives/log_skip)
- **Önbellek koruması.** Paylaşım yollarında `200`, `404` ve `429` dahil yanıtlar `Cache-Control: no-store, no-cache`, `Pragma: no-cache`, `Referrer-Policy: no-referrer` ve `X-Robots-Tag: noindex, nofollow, noarchive` taşır. Caddy de bu başlıkları paylaşım yollarında ve kendi ürettiği arka uç hata yanıtlarında uygular.

`/e/{token}` geçerli bağlantı için alıcı ekstresini döndürür. Geçersiz, iptal edilmiş veya süresi dolmuş bağlantılar aynı `404` görünümüyle karşılanır. [Paylaşım testleri](../Islek.Tests/Parties/PartyStatementShareTests.cs)

Tam .NET/PostgreSQL paketi 358/358 geçti. Testler ayrıntılı ASP.NET logları ve log kapsamları açıkken ham token ve sorgu dizisinin yazılmadığını, 41. isteğin `429` aldığını ve kayıtların Owner erişimiyle sınırlandığını doğruladı. Chrome ana adres ve uyumluluk akışı geçti. Geçici Caddy 2.10.2 örneğinde başarılı ve arka uç kapalıyken üretilen `502` yanıtları için önbellek başlıkları ve log maskelemesi doğrulandı. Yerel şema güncel ve EF model kontrolü temiz.

## 6. Alıcı veri sözleşmesi

Alıcı ekstresi ayrı, açıkça tanımlanmış bir veri modeli kullanır. İşletme içi `PartyStatement` alanları ve veritabanı nesneleri yanıta doğrudan aktarılmaz. Sunucu yalnız aşağıdaki alanları alıcıya aktarır. Aynı kural JSON yanıtı ve alıcı sayfasının HTML’i için geçerlidir.

| Bölüm | İzinli alanlar | Gösterim |
| --- | --- | --- |
| Ekstre başlığı | `businessName`, `partyName`, `currencyCode` | Paylaşan işletmenin ve bağlı carinin görünen adı, para birimi `TRY`. |
| Dönem ve geçerlilik | `from`, `to`, `expiresAtUtc` | Başlangıç ve bitiş dahil. Bağlantının son geçerlilik zamanı Türkiye saatiyle gösterilir. |
| Dönem özeti | `openingBalance`, `debitTotal`, `creditTotal`, `closingBalance` | Açılış, dönemin borç ve alacak toplamları ve kapanış. Tutarlar bütün döneme aittir. |
| Bugünkü bakiye | `today`, `currentBalance`, `calculatedAtUtc` | Türkiye günü, bugünkü net bakiye ve son hesaplama zamanı. Zaman sunucudan UTC gelir, ekranda Türkiye saatine çevrilir. |
| Hareketler | `entries` | Yalnız bağlantıda kayıtlı carinin seçili dönem hareketleri. |
| Hareket satırı | `operationDate`, `type`, `documentNumber`, `debit`, `credit`, `balance` | İşlem tarihi, bölüm 2’deki türlerden biri, İşlek’in ürettiği belge numarası, borç/alacak tutarı ve satır bakiyesi. Belge numarası düz metindir. |
| Sayfalama | `pageOpeningBalance`, `hasMore` | Sayfa başı devri ve devam bilgisi. Sayfada en fazla 50 hareket bulunur. |

### Alıcı yanıtının dışında kalan veriler

- **Ticari ayrıntılar.** Birim ve toplam maliyet, alış maliyeti, kâr, marj, stok miktarı ve ürün satırı ayrıntıları. Cari borcunu etkileyen mal girişinin belge toplamı dönem hareketi olarak kalır.
- **İç notlar ve referanslar.** Belge açıklaması, serbest referans, iade ve devir gerekçesi, görüşme notu, ödeme sözü ve takip geçmişi. Bağlı satış veya mal girişi numarası ve ödeme yöntemi de alıcı modeline girmez.
- **İletişim ve banka verileri.** Telefon, e-posta, adres, vergi numarası, IBAN, banka/kasa/POS hesabı, kart ve dekont ayrıntıları.
- **Sistem ve erişim bilgileri.** Cari kodu, işletme/cari/belge/hareket kimlikleri, hareket kayıt zamanı, aktör, erişim geçmişi ve IP, token özeti ve ham token. Ham token yalnız erişim adresinin parçası olarak kullanılır.
- **Kapsam dışı hareketler ve cariler.** Dönem dışındaki hareketler kurallara göre yalnız açılış veya bugünkü bakiye toplamına girer. Başka carilerin verileri hiçbir özet veya satıra dahil edilmez.

İşletme, cari ve dönem sunucuda doğrulanmış bağlantı kaydından alınır. İstemciden gelen filtre veya kimlik değerleri bu kapsamı genişletemez. Satırlardaki belge numaraları başka bir belgeye erişim yetkisi vermez. Görünen adlar HTML’e metin olarak yazılır.

### Uygulamada doğrulanacak örnekler

1. Kaynak kayıtlarda maliyet ve kâr hesaplanabilecek bir satış oluştur. Ödeme referansı ve devir gerekçesine ayırt edilebilir iç metinler ekle. Alıcı JSON’unda yalnız izinli alanların, HTML’inde de yalnız bu alanlara ait değerlerin bulunduğunu doğrula.
2. Aynı işletmede ikinci bir cari ve başka bir işletmede aynı görünen ada sahip bir cari oluştur. Bağlantıyı bu carilerin kimliklerini veya farklı tarihleri içeren sorgu parametreleriyle aç. Bağlantının kapsamının ve bakiye toplamlarının değişmediğini doğrula.
3. Paylaşılan dönemden önce ve sonra hareket ekle. Önceki hareket açılışa, dönem sonrası ve bugüne kadar olan hareket bugünkü bakiyeye girer. İki hareketin de belge numarası ve satırı alıcıya açılmaz.

İzinli alan listesi sayfalı JSON yanıtı ve alıcı HTML sayfasında uygulanır. [İşletme içi ekstre modeli](../Islek.Infrastructure/Parties/PartyStatementQuery.cs) · [Alıcı uç noktası](../İşlek.Api/Modules/Parties/PublicPartyStatementSharesController.cs)

## 7. Paylaşım sınırları ve sayfalama

| Sınır | Kural |
| --- | --- |
| Tarih | Başlangıç ve bitiş dahil en fazla **366 takvim günü**. |
| Hareket | Seçili dönem içinde en fazla **1.000 cari hareketi**. Açılışa veya bugünkü bakiyeye yalnız toplam olarak giren dönem dışı hareketler bu kotaya dahil edilmez. |
| Sayfa | `GET /e/{token}?page=2` biçiminde `page` kullanılır. Varsayılan **1**, geçerli aralık **1–20**. Sayfada en fazla **50 satır**. İstemciden gelen `limit`, `offset`, `from`, `to`, `partyId` ve benzeri alanlar sunucunun kapsamını değiştirmez. |

- Sınır, yeni bağlantı oluştururken ve her ekstre okumasında kontrol edilir. Dönem sonradan 1.000 hareketi aşarsa mevcut bağlantı `422` döner. Daha eski, 366 günden uzun bir bağlantı için de aynı kural geçerlidir. `422` yanıtı kısmi ekstre, özet veya bakiye içermez. İşletme sahibi daha kısa dönemle yeni bağlantı oluşturabilir.
- Geçersiz veya tekrarlı `page` değeri `400` döner. Geçerli aralıkta olduğu halde kayıt bulunmayan ikinci ve sonraki sayfalar `404` döner. Hareketsiz dönemin ilk sayfası açılış ve kapanış toplamlarıyla birlikte boş liste döndürür.
- Bakiye ve toplamlar tüm seçili dönemi kapsar. `pageOpeningBalance`, dönem açılışıyla önceki sayfalardaki hareketlerin net toplamıdır. Her yanıt kendi içinde aynı veritabanı görünümünden hesaplanır. Yeni okumada geçmiş tarihli bir hareket eklenmişse satırların sayfalardaki dağılımı güncellenebilir.
- Yanıt bölüm 6’daki alanları kullanır. İşletme içi ekstre kendi erişim ve sayfalama kurallarını kullanır. Alıcı sayfasındaki ileri ve geri kontrolleri aynı HTTP sözleşmesine bağlıdır.

PostgreSQL kabul senaryosu 366 ve 367 gün sınırını, 1.000 hareketlik ekstrenin 20. sayfada tamamlanmasını, aynı tarih ve kayıt zamanına sahip hareketlerin sayfa sınırında tekrar etmemesini, sayfa başı bakiyesini ve 1.001’inci hareket sonrası oluşturma ve okuma yanıtlarını doğrular. Odaklı ekstre testleri 12/12, tam .NET/PostgreSQL paketi 359/359 geçti. [Sınır ve sayfalama testleri](../Islek.Tests/Parties/PartyStatementShareTests.cs)

## 8. İşletme ve alıcı ekranları

İşletme sahibi **Cariler → Detay → Cari ekstre → Paylaşım bağlantıları** yolundan ekranı açar. Ekstrede uygulanmış tarih filtresi forma aktarılır. Tarih seçilmemişse Türkiye gününe göre ay başı ile bugün kullanılır. Geçerlilik 1, 7 veya 30 gün olarak seçilir. Genel Müşteri kartında paylaşım işlemi kapalıdır.

- **Ekstre bağlantısı oluştur** seçilen döneme bir bağlantı açar. Ham bağlantı ilk yanıttan sonra bu ekranda gösterilir. Eski bağlantıların dönem, durum ve sona erme bilgileri listede kalır.
- **Bağlantıyı kopyala** panoya yazar. Pano izni yoksa metni seçer. **Önizle** alıcı sayfasını yeni sekmede açar.
- **WhatsApp’ta aç** masaüstünde WhatsApp Web’i, telefonda WhatsApp bağlantısını açar. Kayıtlı telefon varsa ilgili sohbet hedeflenir. Alıcıyı seçme ve gönderimi tamamlama kullanıcıya aittir. Dış paylaşım için `Sharing__PublicBaseUrl` HTTPS yayın adresi gerekir. Yerel kurulumda önizleme ve yerel bağlantıyı kopyalama kullanılabilir.
- **Bağlantıyı iptal et** onay aldıktan sonra bağlantıyı kapatır. Yeniden açılan alıcı sayfası `404` döner.
- Sunucu yanıtı kaybolursa **Önceki bağlantıyı doğrula** aynı işlem anahtarıyla kaydı kontrol eder. Bekleyen anahtar, tarih ve süre sekme oturumunda tutulur. Ham token bu depoya yazılmaz. Sunucuda kayıt bulunursa listede görünür. Paylaşılabilir adresi yeniden almak için kayıt iptal edilip yeni bağlantı oluşturulabilir.

Tarayıcı HTML istediğinde `/e/{token}`, oturum istemeden alıcı ekranını açar. JSON istemcileri sayfalı JSON sözleşmesini kullanmaya devam eder. Alıcı sayfasında **Bugünkü bakiye**, **Dönem kapanış bakiyesi**, **Son hesaplama** ve **Sayfa başı bakiyesi** ayrı gösterilir. **Önceki sayfa** ve **Sonraki sayfa** yalnız mevcut yönler için görünür. Geçersiz sayfa numarasında ilk sayfaya dönülebilir. Gezinti bağlantıları sadece `?page=` taşır.

Tam .NET/PostgreSQL paketi 359/359 geçti. Chrome akışında 51 dönem hareketiyle iki sayfa, 320 piksel alıcı görünümü, 390 piksel işletme görünümü, kopyalama, masaüstü ve mobil WhatsApp yönlendirmesi, iptal sonrası `404` ve kayıp yanıtın ikinci kayıt oluşturmadan doğrulanması geçti. [Chrome senaryosu](../scripts/browser/blazor_statement_shares.py)

## 9. Süre, iptal ve veri güvenliği doğrulaması

| Senaryo | Beklenen davranış |
| --- | --- |
| Tam süre sonu | Alıcı HTTP isteği bitişten bir mikrosaniye önce ekstreyi açar. Bitiş anında `404` alır. Tanınan deneme `Expired` olarak kaydedilir. |
| İptal ve yeniden açma | İşletme sahibi iptal ettiğinde alıcı hemen `404` alır. Sayfa parametresi ve `If-Modified-Since` başlığı erişimi geri açmaz. Yanıt önbelleksizdir. Geçersiz token, süresi dolan token ve iptal edilen token aynı genel hata görünümünü verir. Tanınan iptal denemesi `Revoked` olarak kaydedilir. |
| İşletme sınırı | İkinci işletme sahibi, birinci işletmenin erişim kayıtlarına erişemez. Kendi işletme yolu altında yabancı bağlantı kimliğiyle okuma ve iptal `404` döner. EF sorgu filtresi kaldırıldığında PostgreSQL RLS yabancı bağlantı ve erişim kayıtlarını ayırır. |
| Cari ve dönem kapsamı | Farklı işletme ve cari kimlikleriyle tarih sınırları sorguya eklendiğinde token’a kayıtlı cari ve dönem kullanılır. Aynı işletmedeki ikinci carinin hareketleri ve başka işletmedeki aynı adlı carinin hareketleri özetlere katılmaz. |
| JSON ve HTML alanları | Gerçek maliyetli stok satışı, ödeme referansı, devir notu, iletişim ve sistem kimlikleri paylaşım dışında kalır. HTML, cari adındaki işaretlemeyi metin olarak gösterir. Dönem dışı hareketlerin etkisi yalnız ilgili bakiye toplamında görünür. |

Tam .NET/PostgreSQL paketi 361/361 geçti. Chrome alıcı akışı iki sayfalı gösterimi, iptal sonrası yeniden açmada `404` yanıtını ve iç devir referansının HTML dışında kaldığını doğruladı. [PostgreSQL ve HTTP senaryoları](../Islek.Tests/Parties/PartyStatementShareTests.cs) · [Chrome alıcı senaryosu](../scripts/browser/blazor_statement_shares.py)

## 10. Hassas portal erişimi kararı

**Karar tarihi** 2 Aralık 2026. **Durum** kabul edildi.

| Kullanım | Erişim kararı |
| --- | --- |
| İşletme sahibinin belirli bir cari ve dönem için oluşturduğu A4 ekstresi | Ek doğrulama gerekmiyor. Süreli, iptal edilebilir bağlantı, izinli ekstre alanları ve bölüm 9’da doğrulanan erişim sınırlarıyla kullanılabilir. |
| Müşterinin kendi hesabından dönem seçmesi, geçmiş ekstre ve belge arşivine erişmesi veya daha hassas verileri görmesi | Doğrulanmış alıcı hesabı ve çok faktörlü kimlik doğrulama zorunlu. Her istekte alıcının işletme, cari ve belge yetkisi sunucuda kontrol edilir. |
| Portal üzerinden ödeme başlatma, banka bilgisi veya iletişim kanalı değiştirme | Yetkili oturuma ek olarak işlem öncesi yeniden doğrulama gerekir. Kullanıcı onayı işlemdeki tutar, hedef veya değişecek bilgiye bağlanır. [OWASP işlem yetkilendirme rehberi](https://cheatsheetseries.owasp.org/cheatsheets/Transaction_Authorization_Cheat_Sheet.html#11-transaction-authorization-method-has-to-allow-a-user-to-identify-and-acknowledge-significant-transaction-data) |

A4 token’ı bağlantıya sahip olan kişiye erişim verir. Bağlantı yanlış kişiye gider veya iletilirse bu kişi kalan sürede kapsam içindeki ekstreyi açabilir. İptal sonraki erişimleri durdurur. Daha önce kaydedilen kopyalar alıcı tarafında kalabilir. Belirli bir kişinin kimliğinin doğrulanması şart olan bir gönderim, hassas portal kapsamına girer.

Hassas portal açılmadan önce alıcı hesabı doğrulanır ve işletme sahibi tarafından yetkili cariyle eşleştirilir. Oturum açmada geçiş anahtarı (passkey) gibi kimlik avına dayanıklı yöntem tercih edilir. WhatsApp veya e-postayla iletilen bir davet, hesap kurulumunu başlatabilir. Portal verisine erişim için davetten sonra hesap ve yetki kontrolleri tamamlanır. Yetki kaldırıldığında sonraki istekler ve belge indirmeleri reddedilir. [NIST kimlik avına dayanıklılık rehberi](https://pages.nist.gov/800-63-4/sp800-63b.html#phishing-resistance) · [OWASP istek başına yetki kontrolü](https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html#validate-the-permissions-on-every-request) · [OWASP hassas işlemlerde yeniden doğrulama](https://cheatsheetseries.owasp.org/cheatsheets/Authentication_Cheat_Sheet.html#require-re-authentication-for-sensitive-features)

Portal geliştirmesi ayrı bir teslimdir. Veri kapsamı büyürse veya pilotta yanlış alıcıya iletim nedeniyle erişim yaşanırsa A4 kararı yeniden değerlendirilir. Portal kabulünde iletilen davetle yetkisiz erişim, oturumu açık farklı bir alıcının belge isteği, yetkisi kaldırılmış hesabın sonraki isteği ve yeniden doğrulanmamış hassas işlem sınanır.

## 11. A4 paket kabulü

**2 Aralık 2026’da A4 paket kabulü tamamlandı.** Kabul yerel PostgreSQL, Chrome ve geçici Caddy örneğinde yapıldı.

| Kabul ölçütü | Doğrulama |
| --- | --- |
| Bağlantı tek cari ve dönem kapsamıyla açılır. | Owner oluşturma, listeleme ve iptal uçları, aynı istek anahtarıyla kayıp yanıt kontrolü ve istemci filtrelerinin token kapsamını değiştirememesi. |
| Canlı veri, dönem ve sayfa bakiyeleriyle mutabık kalır. | 366 gün ve 1.000 hareket sınırları, 50 satırlık sayfalar, devir bakiyesi, bugünkü bakiye ve dönem kapanışı. |
| Erişim süresi ve veri sınırları uygulanır. | Tam bitiş anı ve iptal sonrası `404`, işletme ve cari izolasyonu, JSON ve HTML alan sınırları, erişim kayıtları, istek kotası ve önbellek başlıkları. |
| İşletme ve alıcı ekranları masaüstünde ve mobil görünümde kullanılabilir. | Bağlantı oluşturma, kopyalama, WhatsApp açma, iptal sonrası yeniden erişim ve önceki/sonraki sayfa. Mevcut satış paylaşımı ayrı bir akışla kontrol edilir. |
| Yayın şablonu token ve önbellek korumasını sürdürür. | Geçici Caddy ile normal ve arka uç hatası yanıtlarında başlıklar ve log maskelemesi. |

- `python3 scripts/dev-db.py test` ile **361 test geçti**, başarısız ve atlanan test yok. EF `IslekDbContext` model kontrolü bekleyen şema farkı bulmadı. [Ekstre paylaşımı testleri](../Islek.Tests/Parties/PartyStatementShareTests.cs)
- Chrome’da `--blazor-statement-shares-only` ve `--blazor-sharing-only` geçti. Alıcı ekstresi 320 piksel, işletme ekranı 390 piksel görünümde doğrulandı. WhatsApp için tarayıcının açtığı masaüstü ve mobil hedefler kontrol edildi. [Ekstre paylaşımı senaryosu](../scripts/browser/blazor_statement_shares.py) · [Satış paylaşımı senaryosu](../scripts/browser/blazor_sharing.py)
- Geçici Caddy 2.10.2 ile `200` ve `502` yanıtlarında önbellek başlıkları ile erişim, debug ve hata loglarında token maskelemesi doğrulandı. [Caddy şablonu](../deploy/Caddyfile)

Canlı dış paylaşım, erişilebilir HTTPS yayın adresinin `Sharing__PublicBaseUrl` ile yapılandırılmasına bağlıdır. Bağlantı sahibi erişimi ve daha hassas portalın kimlik doğrulama koşulları bölüm 10’da tanımlıdır. [Yayın yapılandırması](https-yayin.md) · [Hassas portal kararı](#10-hassas-portal-erişimi-kararı)
