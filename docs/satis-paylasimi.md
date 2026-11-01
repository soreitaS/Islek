# Satış dosyası ve müşteri bağlantısı paylaşımı

Blazor’da `/sales` → **Detay → Paylaşım bağlantıları**, **Görsel / PDF paylaş** ve açık borçta **Hatırlatma hazırla** kullanılabilir. Süreli bağlantı oluşturma/iptal, sayfalı geçmiş, WhatsApp yönlendirmesi, kopyalama ve dosya indirme/paylaşımı mevcut API’lere bağlıdır. Vade/bağlantı/hatırlatma yönetimi işletme sahibine; dosya paylaşımı kasiyerde kendi satışına açıktır. Yeni migration, tünel veya yayın sunucusu gerekmez; müşteriye açık bağlantı için mevcut HTTPS yayın adresi ayarı gerekir.

## 1. PNG / PDF dosyası

İşletme sahibi **Satışlar → Detay → Görsel / PDF paylaş** ekranında **Görseli hazırla** veya **PDF hazırla** düğmesine basar. Önceki **Yazdır / PDF olarak kaydet** sayfasındaki dosya hazırlama araçları da kullanılabilir. Hazırlama tamamlanınca dosya indirme bağlantısı görünür. Çıktı ürünleri, tahsilat/iade geçmişini ve kalan borcu kapsar; maliyet, kâr ve iç hesap bilgilerini içermez. Resmî fatura değildir.

PDF çok sayfalı A4 olarak oluşturulur. PNG tüm özeti tek görselde toplar. Belge yüksekliği 20.000 pikseli aşarsa PNG isteği 422 döner ve PDF kullanılması istenir; içerik kesilmez. Dosya sunucuda kalıcı olarak saklanmaz. Tarayıcıdan **Yazdır / PDF olarak kaydet** seçeneği de kullanılabilir.

## 2. Telefonda dosya paylaşımı

Dosyayı hazırladıktan sonra desteklenen cihazlarda **WhatsApp / paylaş** düğmesi görünür (ayrı yazdırma sayfasında **WhatsApp / diğer uygulamalar**). Bu düğme cihazın paylaşım menüsünü açar; kullanıcı WhatsApp’ı ve alıcıyı kendisi seçer. Uygulama hangi paylaşım hedeflerinin kurulu olduğunu öğrenemez veya WhatsApp seçimini zorlayamaz. Uygulama otomatik mesaj göndermez. Dosya paylaşımı desteklenmiyorsa indirme bağlantısı ve yönlendirme gösterilir; indirilen dosya WhatsApp’a eklenebilir. Paylaşım menüsünü kapatmak satış kaydını etkilemez.

Web Share desteği cihaz/tarayıcıya göre değişir; güvenli bağlam ve kullanıcının düğmeye basması gerekir. Dosya desteği `navigator.canShare` ile kontrol edilir. [Web Share API](https://developer.mozilla.org/en-US/docs/Web/API/Web_Share_API).

### Metin ve görseli birlikte paylaşma

**Satışlar → Vade takibi → Hatırlatma hazırla → Görselle paylaş** düzenlenmiş hatırlatma metnini dosya paylaşım ekranına taşır. **Görseli hazırla → WhatsApp / paylaş** seçimi PNG dosyasını ve metni cihazın paylaşım menüsüne birlikte aktarır. Metnin fotoğraf açıklamasına eklenmesi hedef uygulamanın desteğine bağlıdır; gönderim önizlemesinde kontrol edilir. PDF de seçilebilir. Dosya hazırlama ağ isteği ile kullanıcı paylaşım tıklaması ayrıdır; otomatik paylaşım başlatılmaz. İptal/hata durumunda hazırlanmış dosya indirilebilir veya paylaşım yeniden denenebilir.

Bilgisayarda metin düğmeleri `https://web.whatsapp.com/send?text=…` ile WhatsApp Web'i açar. Telefonlarda `https://wa.me/?text=…` WhatsApp uygulamasına yönlendirir (uygulamanın kurulu olması ve işletim sistemi ilişkilendirmesi gerekir). iPad dahil mobil ayrımı tarayıcı cihaz bilgisiyle yapılır; cari numarası varsa ilgili sohbet açılır, yoksa alıcı kullanıcı tarafından seçilir. Web Share destekleyen bilgisayarlar da cihaz paylaşım menüsünü kullanabilir.

WhatsApp Web'e URL ile bir yerel dosya eklenemez. Dosya paylaşımı desteklenmiyorsa **Görseli indir / PDF indir → WhatsApp’ı aç → alıcıyı seç → dosyayı ekle → gönder** akışı gösterilir. WhatsApp oturumunu uygulama okumaz; var olan WhatsApp Web/telefon oturumu kullanılır. Dosya veya mesaj otomatik gönderilmez; gönderim tamamlandı iddiası kaydedilmez.

Telefonda uygulama telefonun erişebildiği güvenilir bir HTTPS adresinden açılmalıdır. Geliştirme bilgisayarındaki `localhost` telefonun adresi değildir. Yerel dosya oluşturma/indirme, müşteri için yayın adresi tanımlanmasa da çalışır; dosyayı WhatsApp'a eklemek herkese açık bir müşteri bağlantısı gerektirmez. Yeni ekran için ek migration yoktur; Rider'da **Stop → Run** ve tarayıcı yenileme yeterlidir.

Tarayıcı kontrolü `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --blazor-only`: gerçek PNG/PDF baytları, masaüstü ve mobil metin rotaları, alıcı seçimi öncesi açılacak URL, dosya+metin, kullanıcı tıklamasının korunması, paylaşım iptali, dosya üretim hatası ve yeniden deneme, indirme alternatifi ve telefon görünümü. İşletim sistemi paylaşımı taklit edilir; testte gerçek WhatsApp açılmaz veya mesaj gönderilmez. Görseller `.local/ui-artifacts/wp-dosya-*` altında. Gerçek telefon/WhatsApp denemesi yayın sonrasında ayrıca yapılır.

Kaynaklar: [WhatsApp bağlantı biçimi](https://faq.whatsapp.com/5913398998672934), [Web Share: dosya/metin, kullanıcı tıklaması ve HTTPS](https://developer.mozilla.org/en-US/docs/Web/API/Navigator/share), [paylaşım hedeflerinin uygulama tarafından öğrenilememesi](https://www.w3.org/TR/web-share/).

## 3. Süreli müşteri bağlantısı

**Satışlar → Detay → Paylaşım bağlantıları** bölümünde 1, 7 veya 30 gün seçip bağlantı oluşturun. Oluşan bağlantı kopyalanabilir ve önizlenebilir. Yayın adresi yapılandırıldıysa **WhatsApp’ta aç** ile hazır metin WhatsApp’a aktarılır; gönderme işlemini kullanıcı tamamlar.

Bağlantı giriş gerektirmez; bağlantıyı elinde bulunduran kişi özeti görebilir. İşletmenin diğer ekranlarını açamaz. Bağlantı oluşturulduğu andaki sabit müşteri özetini gösterir. Sonradan yapılan tahsilat/iade eski bağlantıyı değiştirmez; güncel görünüm için yeni bağlantı oluşturun. **İptal et** bağlantıyı kapatır. Süresi dolan, iptal edilmiş veya geçersiz bağlantılar aynı 404 sayfasını gösterir. Önceden indirilmiş dosyalar iptalden etkilenmez.

Liste oluşturma zamanı, oluşturan kullanıcı, son geçerlilik ve iptal durumunu gösterir. Oluşturma sırasında yanıt kaybolursa **Önceki bağlantıyı doğrula** aynı işlem anahtarıyla sonucu getirir; ikinci bağlantı üretmez. Paylaşım oluşturmak stok/cari/ödeme hareketi üretmez.

## Yerel kullanım ve yayın ayarları

Yerelde bağlantılar aynı bilgisayarda test edilebilir. `localhost` adresi müşterinin telefonundan açılmaz. Dışarıdan kullanılabilmesi için uygulamanın internete açık HTTPS adresine yayınlanması ve `Sharing__PublicBaseUrl` ortam değişkeninin gerçek yayın adresine ayarlanması gerekir. Bu değer varsayılan olarak boş bırakılır; o durumda arayüz yerel test uyarısı gösterir ve WhatsApp bağlantı düğmesini sunmaz. İstek Host başlığından yayın adresi türetilmez. Yapılandırma yalnızca HTTPS, loopback olmayan, kullanıcı bilgisi/sorgu/fragment içermeyen adresleri kabul eder.

Sunucudaki ASP.NET Core Data Protection anahtarları `DataProtection__KeyPath` ile kalıcı bir dizinde korunmalıdır. Anahtarların kaybı mevcut paylaşım bağlantılarını geçersiz kılabilir; çoklu uygulama örnekleri aynı anahtarlara erişmelidir. Yerel geliştirmede `.local/data-protection` kullanılır. Token imzalıdır; veritabanında token özeti ve şifreli kopyası tutulur. Oturumsuz okuma da PostgreSQL RLS kapsamındadır; imzadan doğrulanan işletme için yalnızca paylaşım kaydı okunur.

Dosya üretme API projesindeki Microsoft.Playwright paketini kullanır. macOS’ta kurulu Google Chrome otomatik bulunur. Başka sunucuda Chromium kurulmalı veya `Sharing__BrowserExecutable` ile tarayıcı çalıştırılabilir dosyası verilmelidir. Playwright’ın sağladığı tarayıcı için API derlendikten sonra oluşan `playwright.ps1 install --with-deps chromium` betiği kullanılabilir; paket sürümüne uygun tarayıcı kurulmalıdır. [Playwright kurulum rehberi](https://playwright.dev/dotnet/docs/library), [tarayıcı gereksinimleri](https://playwright.dev/dotnet/docs/browsers).

Dosya üretici ayrı tarayıcı bağlamında yalnızca müşteri DTO’sundan oluşturulan HTML ve yerel CSS’i işler; JavaScript, servis worker ve dış ağ istekleri kapalıdır. Aynı anda en fazla iki dosya oluşturulur. Dosya ve oturumsuz bağlantı uç noktaları IP bazında hız sınırına tabidir. Yanıtlar önbelleğe alınmaz; müşteri sayfası indekslenmez ve referrer göndermez.

Yerel güncelleme: `python3 scripts/dev-db.py migrate`. Ardından API’yi yeniden başlatıp sayfayı yenileyin. Migration `20261020183348_AddSaleShareLinks`, RLS korumalı `sale_share_links` tablosunu ekler; uygulama rolüne yalnızca oluşturma/okuma ve iptal alanlarını güncelleme izni verilir.

## API

| İşlem | Uç nokta |
| --- | --- |
| Dosya indir | `GET /api/v1/tenants/{tenantId}/sales/{saleId}/summary/file/{png\|pdf}` |
| Bağlantıları listele | `GET /api/v1/tenants/{tenantId}/sales/{saleId}/shares?offset=0&limit=50` |
| Bağlantı oluştur | `POST /api/v1/tenants/{tenantId}/sales/{saleId}/shares`, gövde: `{"days":7}` |
| Bağlantıyı iptal et | `DELETE /api/v1/tenants/{tenantId}/sales/{saleId}/shares/{id}` |
| Müşteri görünümü | `GET /s/{token}` |

Yönetim uç noktaları aktif işletme sahibi üyeliği ister. POST ve DELETE CSRF başlığı ister; POST ayrıca UUID `Idempotency-Key` ister. Aynı anahtar ve içerik önceki sonucu döndürür; farklı içerik 409 döndürür. Liste ve oluşturma yanıtındaki `publicBaseConfigured` yayın adresinin kullanılabilirliğini belirtir. Aktif kaydın `path` alanı yerel önizleme için kullanılabilir; `url` yalnızca yayın adresi yapılandırıldığında gelir. Süresi dolan/iptal edilmiş kayıtlarda ikisi de boş olur.

## Doğrulama

Tam test paketi: 214 başarılı test. Paylaşım testleri sabit içerik, tam süre sınırı, iptal, token değiştirme, işletme izolasyonu, eşzamanlı güvenli tekrar, yetki/CSRF, gerçek PNG/PDF dosyası ve yayın adresi doğrulamasını kapsar.

Chrome uçtan uca testi masaüstü/telefon, gerçek dosya indirme, dosya paylaşımı API’si taklidi, desteklenmeyen cihaz alternatifi, kullanıcı iptali, kayıp yanıt sonrası tekrar, bağlantıyı kopyalama, ayrı oturumsuz bağlamda açma, sonraki tahsilattan etkilenmeme ve iptal sonrası 404 davranışını doğrular. İşletim sisteminin WhatsApp menüsü otomatik testte açılmaz; gerçek telefonda son cihaz denemesi gerekir. Test yayın adresi yalnızca sahte test alan adıdır, gerçek yayın yapılmaz. Çıktılar `.local/ui-artifacts/satis-dosya.*` ve `satis-paylasim-baglantisi-telefon.png` dosyalarındadır.
