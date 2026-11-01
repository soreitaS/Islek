# Gün sonu kasa sayımı ve mutabakatı

Blazor’da **Kasa ve banka → nakit kasa satırı → Gün sonu sayımı** kullanılabilir. Günlük özet, kullanıcı faaliyeti, fark/açıklama, hareket/sayım sürümü doğrulaması ve geçmiş taşındı. Sayım bakiyeyi değiştirmez. Yeni migration gerekmez.

**Kasa ve banka → nakit kasanın yanındaki Gün sonu sayımı** düğmesini kullanın. Kasa detayında da aynı düğme bulunur. Bu işlem işletme sahibine açıktır; kasiyerin hesap bakiyelerini görme sınırı korunur. Banka ve POS hesaplarında fiziksel nakit sayımı yapılmaz.

## Günlük kullanım

1. Nakit kasa hesabını açıp **Gün sonu sayımı** seçin.
2. Sayım tarihini seçin ve gerekiyorsa **Günü göster** düğmesine basın. Hesap açılışından önce veya gelecekte sayım yapılamaz; bugün İstanbul saat dilimiyle hesaplanır.
3. Gün başı bakiyesini, günlük nakit giriş/çıkışlarını ve **Beklenen nakit** tutarını inceleyin.
4. Fiziksel sayımı **Sayılan nakit (₺)** alanına girin. Kasa eksiği/fazlası hemen gösterilir. Sıfır nakit de kaydedilebilir.
5. Fark varsa **Sayım açıklaması** zorunludur. Eşleşen sayımda açıklama isteğe bağlıdır.
6. **Sayımı kaydet** ile kaydı kesinleştirin. Yanlış veya tekrar kontrol edilen sayım için **Yeniden sayım kaydet** yeni bir geçmiş kaydı oluşturur; önceki kaydı silmez.

Örnek: gün başında 1.000 TL, gün içinde 100 TL giriş ve 25 TL çıkış varsa beklenen nakit 1.075 TL’dir. 1.070 TL sayılırsa fark **−5 TL** olur ve nedeni kaydedilir. Hesap bakiyesi yine 1.075 TL kalır. Mutabakat farkı otomatik gelir/gider oluşturmaz; eksik veya yanlış işlem araştırılıp ilgili iş akışıyla kaydedilmelidir.

Beklenen tutar seçilen tarihe kadar kaydedilmiş tüm hesap hareketlerinden hesaplanır. Açılış bakiyesi açılış gününde girişe dahildir; sonraki günlerde gün başı bakiyesinin içindedir. Kart/POS, banka ve henüz tahsil edilmemiş veresiye satışlar nakit toplamına girmez. Sonraki tarihli hareketler önceki günün sayımına dahil edilmez.

**Kullanıcı bazında nakit hareketleri**, hareketi kaydeden kullanıcının giriş/çıkış toplamını gösterir. Satışı yapan kişiyle tahsilatı yapan kişi farklıysa tahsilatı kaydeden kişi esas alınır. Açılış, tahsilat, para iadesi, tedarikçi ödemesi/iadesi, transfer ve gider hareketleri dahildir. Bu tablo satış cirosu veya kasiyer vardiya hesabı değildir.

## Sonradan eklenen hareket ve tekrar kontrol

Sayım bir kayıt anı görüntüsüdür; mali dönemi veya yeni işlem girişini kilitlemez. Sonradan seçilen güne veya öncesine hareket eklenirse sayım ekranı **Yeniden sayım ve kontrol gerekiyor** uyarısı verir. Eski beklenen/sayılan tutarlar korunur; güncel beklenen nakit ayrıca gösterilir. Geçmişteki **Bu günü kontrol et** düğmesiyle o tarihin güncel durumu açılabilir.

Önizleme açıkken hareket veya başka sayım eklenirse eski önizlemeyle kayıt reddedilir. Güncel değerler yüklenir ve sayılan tutarın yeniden kontrol edilmesi gerekir. Aynı bakiyeyi bırakan karşılıklı giriş/çıkışlar da bu kontrole dahildir.

Ağ hatasında **Kaydı kontrol et / tekrar dene** düğmesini kullanın. Sayfayı yenileseniz de Kasa ve banka ekranında **Kasa sayımı sonucunu kontrol et** görünür. İstek aynı UUID ile tekrarlanır; ikinci bir sayım oluşturulmaz. Sonuç belirsizken yeni bir komut oluşturulmaz.

## API

Kök yol: `/api/v1/tenants/{tenantId}/financial-accounts/{accountId}/cash-counts`.

| İstek | İşlev |
| --- | --- |
| `GET /preview?date=2026-10-26` | Gün başı/giriş/çıkış/beklenen nakit, kullanıcı özeti, son sayım, değişiklik işareti ve sürümler |
| `GET ?offset=0&limit=25` | Sayım geçmişi; tarih ve sayım sürümü azalan; üst sınır 100 |
| `POST` | Sayım kaydı; cookie, CSRF ve `Idempotency-Key` UUID gerektirir |

```json
{
  "operationDate": "2026-10-26",
  "countedAmount": 1070,
  "reason": "Bozuk para farkı",
  "movementRevision": "0000000000000000000000000000000000000000000000000000000000000000",
  "expectedCountRevision": 0
}
```

Örnekteki sıfırlı `movementRevision` bir yer tutucudur; sürüm alanlarını önizlemeden aynen alın. `expectedCountRevision`, önizlemedeki `countRevision` değeridir. `countedAmount` 0–1.000.000.000 TL arasında ve en fazla iki ondalıklı olabilir; açıklama en fazla 500 karakterdir.

Başarı ilk kayıtta `201`, aynı komut tekrarında `200` döndürür. Değişen önizleme `409 cash_count_changed`, aynı anahtarla farklı istek `409 cash_count_conflict`, geçersiz tutar/tarih/hesap türü `400`, yetki ihlali `403`, başka işletmenin veya olmayan hesabı `404` döndürür.

`cash_counts` ve `cash_count_outbox` aynı PostgreSQL transaction’ında yazılır. Hareketler ve sayımlar ortak işletme kilidiyle sıralanır. Aynı kasa/tarih için artan sayım sürümü tutulur; beklenen tutar sunucuda hesaplanır. Outbox yazımı başarısızsa sayım da geri alınır. Kayıtlar değiştirilemez/silinemez; EF tenant filtresi, FORCE RLS ve yalnız SELECT/INSERT uygulama izinleriyle korunur.

Migration: `AddCashCounts`. Yerel uygulama için `python3 scripts/dev-db.py migrate` çalıştırılıp API yeniden başlatılır. Testler: `python3 scripts/dev-db.py test`; arayüz: `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --blazor-only`.

Bu paketle kasiyer izinleri ve gün sonu mutabakatı tamamlandı. Geliştirme sırasındaki sonraki paket **cari devir bakiyesi**, ardından **tek tahsilatın açık satışlara dağıtılması**dır.
