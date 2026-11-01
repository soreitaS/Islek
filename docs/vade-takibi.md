# Satış vadesi ve müşteri alacakları

Blazor genel bakışında geciken/bugün/önümüzdeki yedi gün/vadesiz kartları ilgili liste filtresini açar. **Vade takibi** düğmesi tüm açık satışları gösterir.

Blazor’da `/sales` → **Detay → Vade düzenle** ve **Hatırlatma hazırla** kullanılabilir. Vade gerekçesi/geçmişi, sürüm çakışmasında güncel bilgiyi yükleme ve sonucu belirsiz komutu aynı anahtarla kontrol etme korunur. Peşin satışta vade düzenleme sunulmaz. **Satışlar → Vade takibi** filtreli alacak listesi de Blazor’dadır. Genel bakıştaki vade kartları mevcut arayüzde kalır. Bu taşıma yeni migration gerektirmez.

İşletme sahibi **Satışlar → Yeni satış → Vade tarihi (isteğe bağlı)** alanında ödeme vadesini seçer. Vade satış tarihinden önce veya 31.12.2100 tarihinden sonra olamaz. Boş bırakılırsa satış vadesiz izlenir. Satış başına tek vade kullanılır; kısmi tahsilatlarda kalan tutar aynı vadede kalır.

Vade satışla birlikte kesinleşir; satış detayı ve müşteri özeti/yazdırma görünümünde gösterilir. PNG/PDF ve yeni paylaşım bağlantıları da bu bilgiyi taşır. Önceden oluşturulmuş sabit paylaşım bağlantıları değişmez; vade alanı bulunmayan eski özetler okunmaya devam eder. Sonucu belirsiz satış tekrar gönderilirken vade de aynı işlem anahtarıyla korunur.

Mevcut satışlara tarih tahmin edilmez; bu kayıtlar **Vadesiz / Belirtilmedi** olarak görünür. İşletme sahibi **Satışlar → Detay → Vade düzenle** yolundan sonradan vade atayabilir, tarihi değiştirebilir veya alanı boşaltarak vadeyi kaldırabilir. Son 100 kaydın dışındaki açık satışlar **Vade takibi → Satışı aç** yolundan açılabilir. Taksit planı bulunmaz.

## Vade düzenleme ve geçmiş

Yeni vade satış tarihinden önce veya 31.12.2100 sonrasında olamaz. **Vade değişiklik nedeni** zorunludur (en fazla 500 karakter). Aynı vadeyi tekrar kaydetmek kabul edilmez. Tarihi boş bırakmak satışı vadesiz yapar. Kapanmış satışların vadesi de gerekçeyle düzeltilebilir; kalan borcu sıfır olanlar alacak listesine geri girmez.

**Vade düzenle** ekranının altında ilk vade ve önceki tarih → yeni tarih bilgilerini taşıyan tüm değişiklikler en yeniden eskiye gösterilir. Her kayıtta eski/yeni vade, neden, kaydeden kullanıcı ve Türkiye saatinde zaman görünür. Liste, satış detayı, genel bakış ve güncel müşteri özeti son vadeyi kullanır. Yeni hazırlanan PNG/PDF ve paylaşım bağlantıları güncel vadeyi taşır. Önceki sabit bağlantılar eski içeriklerini korur; müşteriye güncel bilgi için yeni bağlantı oluşturulmalıdır. Değişiklik nedeni ve iç kullanıcı bilgisi müşteri çıktısına aktarılmaz.

İki oturum aynı sürümü düzenlerse yalnız ilk kayıt kabul edilir; ikinci ekrana güncel bilgi getirilir ve yeni bir karar istenir. Bağlantı/yanıt kaybında istek anahtarı ve gövdesi kullanıcı/işletmeye bağlı sessionStorage'da korunur. Yenilemeden sonra **Satışlar → Vade sonucunu kontrol et** aynı isteği kontrol eder; ikinci değişiklik oluşmaz. Bekleyen istek çözümlenmeden yeni vade değişikliği başlatılmaz.

## Liste ve genel bakış

**Satışlar → Vade takibi** veya **Genel bakış → Vade takibi** listesini açın. Genel bakıştaki Geciken/Bugün/Önümüzdeki 7 gün/Vadesiz kartlarına tıklamak ilgili filtreyi açar. Özetlerde satış sayısı ve kalan tutar gösterilir; aynı müşterinin farklı satışları ayrı sayılır.

| Durum | Kural |
| --- | --- |
| Geciken | Vade bugünden önce. |
| Bugün | Vade bugüne eşit. |
| Önümüzdeki 7 gün | Yarından başlayarak bugün + 7 tarihine kadar, son gün dahil. |
| Daha ileri | Vade bugün + 7 tarihinden sonra. |
| Vadesiz | Vade belirtilmemiş. Gecikmiş sayılmaz. |

Gün sınırı sunucuda **Europe/Istanbul** saat dilimine göre hesaplanır; tarayıcı saatinin değiştirilmesi sınıflandırmayı etkilemez. Ekranda kullanılan gün ve yaklaşan dönemin son tarihi gösterilir. Genel bakış son yüklemenin görüntüsüdür; sayfayı/verileri yenileyerek güncellenir. Vade listesi her açıldığında tekrar okunur.

Listede satış numarası, satış anındaki müşteri bilgileri, vade, gecikme/kalan gün ve kalan borç bulunur. **Satışı aç → Tahsilat al** ile mevcut tahsilat akışına geçilir. Vade ekranı kendi başına ödeme kaydetmez veya mesaj göndermez.

## Kalan borç

Kalan borç = `max(0, satış toplamı − ürün/hizmet iadeleri − tahsilatlar + müşteriye para iadeleri)`.

Tutarlar satışın mevcut mutabakat hesabıyla aynı şekilde, sisteme kaydedilmiş tüm hareketlerden türetilir. Bu görünüm geçmiş bir tarihin bakiyesini hesaplayan ekstre değildir. Müşterinin başka satışındaki borç veya tedarikçi ilişkisi bu satışa taşınmaz. Hesaplamada KDV dahil belge tutarları kullanılır.

Kalan borcu sıfır olan, tamamen tahsil edilmiş, iadeyle kapanmış veya müşteriye geri ödeme bekleyen satışlar listelenmez. Kısmi tahsilat/iade kalan tutarı azaltır. Müşteriye para iadesi, iade sonrası net tahsilat üzerinden dikkate alınır; geri ödeme bekleyen tutar müşteriden alacak gibi gösterilmez.

Liste 50’şer satır sayfalanır. Özetler ve seçili filtrenin toplam tutarı bütün açık satışları kapsar; satış ekranının son 100 kaydıyla sınırlanmaz. Kayıtlar önce tarihi olanlar, en eski vade, satış numarası ve kimlikle sıralanır. Filtre yüklenirken seçim ve Göster düğmesi bekler; hata durumunda Yeniden dene kullanılır.

## API ve veri güvenilirliği

`POST /api/v1/tenants/{tenantId}/sales` isteğine isteğe bağlı `dueDate: "2026-11-01"` eklenir. Alan eksik veya null ise vadesiz satış oluşur. Satış yanıtları ve müşteri özeti `dueDate` içerir. Vadesiz isteklerin eski işlem özeti korunur; önceki sürümde bekleyen satışlar aynı anahtarla tekrar doğrulanabilir. Aynı anahtarla farklı vade 409 döndürür.

`GET /api/v1/tenants/{tenantId}/sales/receivables?filter=All&offset=0&limit=50`

Filtreler: `All`, `Overdue`, `DueToday`, `Upcoming`, `Future`, `Unscheduled`. `limit` 1–100, `offset` sıfır veya pozitiftir. Yanıt `today`, `upcomingThrough`, `filter`, tüm durumları kapsayan `summary`, seçili filtrenin `totalCount`/`selectedAmount`, sayfalama ve `entries` içerir. Satırlarda `saleId`, `number`, müşteri bilgileri, `operationDate`, `dueDate`, `remainingAmount`, `status`, `daysUntilDue` bulunur. Son alan gecikmede negatif, bugün sıfır, ileride pozitif, vadesizde null olur.

Aktif işletme sahibi üyeliği gerekir. Oturumsuz istek 401, çalışan/yetkisiz istek 403, geçersiz filtre/sayfalama 400 döndürür. EF filtreleri ve PostgreSQL RLS korunur; yanıtlar `no-store` ile sunulur. Vade listesi, toplamlar ve satırlar aynı Repeatable Read görüntüsünde okunur. Maliyet/kâr ve iç hesap bilgileri rapora eklenmez. Liste açmak stok/cari/ödeme kaydı oluşturmaz.

Migration **20261021123455_AddSaleDueDates**, `islek.sales.due_date` nullable date alanını, tarih kısıtını ve işletme/vade/kimlik indeksini ekler. Eski satışlar null kalır. Runtime rolüne mevcut tablo izinleri yeterlidir; kesinleşmiş kayıtların güncellenmesi/silinmesi açılmaz. Yerel güncelleme: `python3 scripts/dev-db.py migrate`, ardından API’yi yeniden başlatıp sayfayı yenileyin.

## Doğrulama

Domain/PostgreSQL/API testleri tarih sınırları, eski işlem özetiyle uyumlu tekrar, farklı vadede çakışma, eski müşteri özeti uyumu, İstanbul gece yarısı, bugünün ayrı sınıflandırılması, yedinci gün sınırı, kısmi/tam tahsilat/iade/para iadesi, 100 kaydı aşan sayfalama, işletme izolasyonu ve yetkileri doğrular.

Chrome testi geçersiz tarih, kayıp satış yanıtı sonrası vadenin korunması, filtreler, XSS, müşteri özeti, listeden tahsilata geçiş, kapanan satışın çıkması, 105 açık satışın sayfalaması, hata sonrası tekrar ve telefon görünümünü kapsar. Komut: `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --blazor-only`. Görseller `.local/ui-artifacts/vade-takibi-*` altındadır.

## Vade değişikliği API'si ve saklama

`GET /api/v1/tenants/{tenantId}/sales/{saleId}/due-date` ilk/güncel vade, satış tarihi, `revision` ve tüm geçmişi döndürür.

`POST` aynı adrese cookie, CSRF ve UUID `Idempotency-Key` ile yapılır:

```json
{ "dueDate": "2026-11-01", "expectedRevision": 0, "reason": "Müşteriyle yeni ödeme tarihi kararlaştırıldı" }
```

Vade kaldırmak için `dueDate: null` açıkça gönderilir; alanın eksik olması 400'dür. Sürüm GET yanıtından alınır. Yeni kayıt 201, aynı anahtar/içerik/kullanıcı tekrarı 200, farklı içerik veya eski sürüm 409 (`due_date_changed`), bulunamayan/yabancı satış 404; diğer yetki kontrolleri mevcut owner politikasını izler. Tekrar yanıtı özgün değişikliği döndürür; daha sonraki vadeyi geri almaz.

**20261021181049_AddSaleDueDateChanges** migration'ı `sale_due_date_changes` tablosunu ekler. Kesinleşmiş satıştaki ilk vade ve satış isteğinin özeti değiştirilmez. Güncel vade en büyük `revision` değerli kayıttan okunur; bu kaydın null tarihi açıkça vadesiz anlamına gelir. Tenant/satış/sürüm benzersizliği, işletme bileşik FK'leri, üyelik, tarih/neden kısıtları, EF filtreleri ve zorunlu RLS uygulanır. Runtime yalnız SELECT/INSERT yapabilir. Değişiklikler satış/paylaşım işlemleriyle ortak işletme kilidi altında atomik eklenir; stok, maliyet, borç veya hesap hareketi yazılmaz. Otomatik hatırlatma/gönderim yoktur.

Ek PostgreSQL testleri atama/değiştirme/kaldırma, tüm okuma yüzeyleri ve yeni/eski paylaşım snapshot'ları, eşzamanlı istek, stale/replay/çakışma, geçersiz tarih, CSRF/yetki/RLS, değiştirilemeyen geçmiş ve hata sonrası rollback'i kapsar. Chrome kontrolü: `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --blazor-only`; telefon/geçmiş görselleri `.local/ui-artifacts/vade-duzenle-*` altındadır.
