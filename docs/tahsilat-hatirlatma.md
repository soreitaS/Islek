# Tahsilat hatırlatması

İşletme sahibi **Satışlar → Vade takibi → Hatırlatma hazırla** yolundan seçili satış için müşteri adı, işletme adı, satış numarası, güncel kalan ödeme tutarı ve son vade tarihiyle mesaj hazırlar. Geciken, bugün/ileride vadesi gelen ve vadesiz açık satışlarda kullanılabilir. Vadesiz satışlarda vade belirtilmediği açıkça yazılır; gecikme tarihi uydurulmaz. Kapanmış satış için yeni hatırlatma hazırlanmaz.

## Kullanım

1. Hatırlatma mesajını okuyun; gerekirse düzenleyin (en fazla 4000 karakter).
2. **Mesajı kopyala** ile kopyalayın veya **WhatsApp’ta aç** düğmesine basın.
3. WhatsApp'ta doğru alıcıyı seçip gönderimi kendiniz tamamlayın. Cari kartında telefon varsa ilgili sohbet açılır; telefon yoksa alıcı seçilir. [Cari iletişim bilgileri](cari-iletisim.md).
4. Ödeme/vade sonradan değişmiş olabilirse **Bilgileri yenile** düğmesini kullanın. Bu işlem metni güncel bilgilerle yeniden hazırlar; elle yaptığınız değişiklikler ve eklenmiş bağlantı taslaktan kaldırılır.

Mesaj ilk açılışta gönderilmez; WhatsApp düğmesi yalnız metni uygulamaya taşır. Gönderim/teslim/okunma durumu doğrulanmaz, "gönderildi" kaydı veya otomatik zamanlama oluşmaz. Hazırlanma zamanı Türkiye saatinde gösterilir; metin gönderileceği ana kadar değişmeden kalan bir taslaktır. Kopyalama izni yoksa metin seçilerek elle kopyalama sağlanır. Boş mesajla WhatsApp açılmaz. Metin kayıtlı numaranın sohbetine veya numara yoksa alıcı seçme ekranına bilgisayarda `https://web.whatsapp.com/send?text=…`, telefonda `https://wa.me/?text=…` üzerinden güvenli URL kodlamasıyla aktarılır.

## Görselle paylaşma

**Görselle paylaş → Görseli hazırla → WhatsApp / paylaş** ile hatırlatma metni ve gerçek PNG dosyası cihazın paylaşım menüsüne aktarılır. WhatsApp'ı ve alıcıyı seçip gönderimi tamamlayın. PDF de hazırlanabilir. Metin fotoğraf açıklamasına hedef uygulamanın desteğine göre eklenir. Dosya paylaşımı desteklenmeyen bilgisayarda dosyayı indirip **WhatsApp’ı aç** ile sohbete elle ekleyin. [Ayrıntılar ve telefon/HTTPS gereksinimi](satis-paylasimi.md#metin-ve-görseli-birlikte-paylaşma).

## İsteğe bağlı güncel satış özeti bağlantısı

İnternetten erişilen HTTPS yayın adresi tanımlıysa 1/7/30 gün seçip **Güncel satış özeti bağlantısı ekle** düğmesini kullanın. Bu açık işlem yeni, sabit içerikli bir müşteri bağlantısı oluşturur; mesaj ve bağlantı aynı satış snapshot'ındaki tutar/vadeyi kullanır. Sadece taslağı açmak bağlantı oluşturmaz. Alacak değişmemişse elle düzenlenmiş metne bağlantı eklenir; bilgiler değişmişse güncel mesaj hazırlanır ve kontrol etmeniz istenir.

Yerel uygulamada yayın adresi tanımlı değilse bağlantı ekleme kapalıdır; bağlantısız mesaj kopyalama/WhatsApp açma kullanılabilir. Localhost bağlantısı müşteri mesajına eklenmez. Bu özellik uygulamayı internete yayınlamaz.

Bağlantı önceki paylaşım altyapısını kullanır; satışın **Paylaşım bağlantıları** ekranından izlenir/iptal edilir. Sonraki tahsilat, iade ve vade değişiklikleri eski sabit bağlantıya yansımaz. Güncel bağlantı için bilgileri yenileyip yeniden oluşturun. Geçerlilik süresi dolmuş/iptal edilmiş bağlantı tekrar yanıtında mesaja eklenmez.

Yanıt kaybında aynı istek UUID'si ve süre, kullanıcı/işletmeye bağlı sessionStorage'da korunur. Yenilemeden sonra **Satışlar → Hatırlatma sonucunu kontrol et** veya aynı satıştaki **Hatırlatma hazırla → Bağlantı sonucunu kontrol et** ile aynı işlem doğrulanır. İkinci bağlantı oluşmaz. Önceki istek doğrulanana kadar başka satış için bağlantı oluşturulmaz. Yenilemede elle düzenlenen mesaj saklanmaz; yeniden kontrol edilebilir. Bekleyen bağlantının ardından alacak/vade değişmişse eski mesaj sunulmaz; yeni bilgilerle taslak açılır.

## API ve güvenilirlik

`GET /api/v1/tenants/{tenantId}/sales/{saleId}/reminder` güncel müşteri özeti üzerinden, Repeatable Read altında hazırlanır. Yanıt `reminder` (saleId, number, customerName, dueDate, remainingAmount, preparedAtUtc, message) ve `publicBaseConfigured` içerir. Maliyet, iç referans, vade değişiklik nedeni, ödeme hesabı veya kullanıcı denetim bilgileri müşteri metnine alınmaz. GET veri yazmaz.

`POST /api/v1/tenants/{tenantId}/sales/{saleId}/reminder/link` gövdesi `{ "days": 7 }`; cookie, CSRF ve UUID `Idempotency-Key` gerekir. Süre 1/7/30 olabilir. Yeni kayıt 201, aynı istek 200; farklı içerik 409. Yanıt ek olarak `link` içerir. Yeni mesaj müşteri bağlantısının snapshot'ından üretilir. Ortak işletme kilidi altında açık alacak kontrol edilir. Güvenli tekrar sırasında güncel tutar/vade de kontrol edilir; değişmiş bilgilerde `reminder_changed`, kapanmış alacakta `receivable_closed`, pasif bağlantıda `reminder_link_inactive` 409 döner. Yayın adresi yoksa POST 400 olur ve bağlantı oluşturmaz.

İşletme sahibi yetkisi gerekir. Girişsiz istek 401, çalışan 403, bulunamayan/yabancı satış 404 alır. EF ve PostgreSQL RLS korunur; yanıtlar no-store'dur. Satış, stok, cari ve hesap hareketleri değişmez. Yeni tablo/migration gerekmez. Rider'da **Stop → Run** ve sayfa yenileme yeterlidir.

## Kontroller

PostgreSQL/API testleri güncel vade, kısmi tahsilat/iade sonrası tutar, gizli alanların hariç tutulması, owner/CSRF/işletme sınırı, salt okunur hazırlama, yerel bağlantı engeli, sabit snapshot, idempotency, farklı süre çakışması, vade değişiminden sonra tekrar, iptal edilmiş bağlantı ve kapanmış alacağı kapsar.

Tarayıcı komutu: `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --reminders-only`. Masaüstü/telefon, metin düzenleme, XSS, Unicode/URL kodlaması, kopyalama, boş metin, kayıp yanıt ve sayfa yenileme sonrası tek bağlantı, yerel paylaşım ve kapanmış alacak kontrol edilir. Testte `window.open` yakalanır; WhatsApp'a gerçek mesaj gönderilmez. Görseller `.local/ui-artifacts/hatirlatma-*` altındadır. Gerçek telefon/WhatsApp ve internet yayını pilotta ayrıca denenir.
