# Kasa, banka ve POS hesapları

Blazor’da `http://localhost:5289/accounts` → **Kasa ve banka** üzerinden hesap listesi, açılış bakiyesi ve hareket detayları kullanılabilir. Transfer, POS komisyonları ve kasa sayımı da bu ekrandadır. Yeni migration gerekmez; işletme sahibi yetkisi gerekir.

İşletme sahibi **Kasa ve banka → Hesap ekle** ile hesap kodu, adı, türü, açılış tarihi ve bakiyesini girer. Kod işletme içinde benzersizdir ve büyük harfe çevrilir. Para birimi TRY’dir. Sıfır açılış da tarihli bir hareket olarak kaydedilir.

Nakit kasa negatif açılamaz. Banka ve POS için negatif devir bakiyesi girilebilir. Tutar ±1.000.000.000 TL aralığında ve en fazla iki ondalıklıdır. Tarih 2000–2100 aralığındadır. Açıklama isteğe bağlıdır; boşsa “Açılış bakiyesi” olur. Açılış, hesap kartı ve olay kaydı tek veritabanı işleminde kesinleşir. Bu aşamada düzenleme/silme bulunmaz.

Hesap listesi 50’şer kayıtla sayfalanır; kod ve kimliğe göre sıralanır. Detayda bakiye, açılış hareketi, kaydeden kullanıcı ve kayıt zamanı görünür. Bakiye hareketlerin toplamıdır; kart üzerinde değiştirilen bir bakiye alanı yoktur. İşletme dışındaki hesaplar görünmez. Çalışan hesap/bakiye API’sine erişemez ve menüyü göremez.

Yeni tahsilat, tedarikçi ödemesi ve müşteriye para iadesi için hesap seçimi zorunludur. Tahsilat seçilen hesaba artı, tedarikçi ödemesi ve para iadesi eksi hareket yazar. Belge, cari hareket, hesap hareketi ve outbox aynı işlemde kesinleşir. Aynı anahtarla tekrar gönderim ikinci bir hareket oluşturmaz.

| Yöntem | Tahsilat / müşteri para iadesi | Tedarikçi ödemesi |
| --- | --- | --- |
| Nakit | Nakit kasa | Nakit kasa |
| Banka | Banka | Banka |
| Kart | POS | Banka (işletmenin kartla yaptığı ödeme) |

Arayüz hesap seçeneklerini yönteme göre filtreler ve tüm hesap sayfalarını okur. Uygun hesap yoksa Hesap oluştur düğmesi kullanılabilir. İşlem tarihi hesap açılışından önce olamaz.

Nakit kasanın bakiyesi ödeme sonrası eksiye düşemez. Geçmiş tarihli işlemlerde her günün kapanış bakiyesi kontrol edilir; bugünkü bakiye geçmişteki açığı kapatmış sayılmaz. Aynı gün içinde gün sonu bakiye esas alınır. Banka ve POS negatif olabilir. Ortak işlem kilidi, iki farklı belgeden aynı kasa bakiyesinin aynı anda harcanmasını engeller.

Geçiş öncesi hesapsız kayıtlar “Hesaba bağlanmamış eski kayıt” etiketiyle görünür; hesap bakiyesine eklenmez. Otomatik geçmiş eşleştirmesi yapılmaz; açılış tutarı iki kez sayılmaz. Eski tamamlanmış isteğin aynı anahtar ve içerikle tekrarı hesap seçmeden doğrulanabilir. Tamamlanmamış eski istekte `account_required` döner; form yeniden açılıp hesap seçilir.

Açılış devir bakiyesidir, satış veya gelir değildir. Tahsilat ve ödeme cari borç kurallarını korur; satış/brüt kârı değiştirmez. POS bakiyesi bankaya otomatik aktarılmaz; [Transfer yap](hesap-transferi.md) ile aktarım ve isteğe bağlı [POS komisyonu](pos-komisyonu.md) kaydedilebilir. Kayıtlar gerçek banka/POS transferi veya kart çekimi başlatmaz.

## API

- `GET /api/v1/tenants/{tenantId}/financial-accounts?offset=0&limit=50` → `totalCount`, `offset`, `limit`, `hasMore`, `entries`.
- `GET /api/v1/tenants/{tenantId}/financial-accounts/{id}` → `account`, `movements`, `totalCount`, `offset`, `limit`, `hasMore`. Hareketlerde `offset`/`limit` ile sayfalama vardır (varsayılan 0/50, en fazla 100); bakiye bütün hareketlerin toplamıdır.
- `POST /api/v1/tenants/{tenantId}/financial-accounts` → yeni kayıt 201, aynı işlemin güvenli tekrarı 200.

POST gövdesi:

```json
{
  "code": "KASA-01",
  "name": "Mağaza kasası",
  "kind": "Cash",
  "openingDate": "2026-10-19",
  "openingBalance": 1250.50,
  "description": "Önceki dönemden devir"
}
```

Türler `Cash`, `Bank`, `Pos`. CSRF başlığı ve UUID `Idempotency-Key` gereklidir. Aynı anahtar ve normalize edilmiş aynı içerik ikinci bir açılış oluşturmaz. Anahtar farklı içerikle kullanılırsa 409; kod başka hesapta kullanılıyorsa 409 `account_code_exists`. Liste için `offset >= 0`, `limit` 1–100. GET yanıtları `no-store` ile sunulur.

Bağlantı sonucu belirsizse arayüz işlem anahtarını ve içeriği oturum depolamasında kullanıcı/işletme bazında saklar. Sayfayı yenileyip Hesap ekle’yi açınca “Kaydı kontrol et / tekrar dene” ile aynı işlem doğrulanabilir.

## Veri ve doğrulama

`AddFinancialAccounts` migration’ı `financial_accounts`, `account_movements`, `account_outbox` tablolarını ekler. Tümünde işletme filtresi, FORCE RLS, işletme içeren yabancı anahtarlar ve yalnızca SELECT/INSERT çalışma yetkisi vardır. Hesap, açılış hareketi ve outbox uygulama bağlamında değiştirilemez/silinemez. Hesap açılışı işletme bazında işlem kilidiyle eşzamanlı tekrarları korur. Liste/detay aynı Repeatable Read görüntüsünden okunur. `LinkPaymentsToAccounts` eski belgelerde nullable hesap kimliği/kodu/adı alanlarını; hesap hareketlerinde kaynak FK, tekillik ve işaret kısıtlarını ekler. Açılışın tekillik indeksi yalnızca Opening hareketlerine uygulanır. Eski kayıtlara veri yazılmaz.

`python3 scripts/dev-db.py test --filter FinancialAccount`: tutar/tür kuralları, gerçek PostgreSQL’de RLS, idempotency/eşzamanlılık, atomik rollback, yetki/CSRF, 105 hesapla sayfalama ve signed bakiye testleri.

Chrome testinde nakit/banka/POS açılışı, mükerrer kod düzeltmesi, kayıp yanıt sonrası yenileyip tekrar gönderim, kullanıcı izi, çalışan menü kısıtı ve masaüstü/telefon taşma kontrolü bulunur. Testler geçici veritabanında çalışır.

## Tahsilat ve ödeme sözleşmesi

Mevcut `/sales/{saleId}/payments`, `/sales/{saleId}/refunds`, `/goods-receipts/{receiptId}/payments` POST gövdelerine `accountId` eklenir:

```json
{ "amount": 100, "method": "Cash", "operationDate": "2026-10-19", "accountId": "11111111-1111-1111-1111-111111111111", "reference": "Tahsilat" }
```

Yanıtlarda `accountId`, `accountCode`, `accountName` belge anındaki hesap bilgilerini taşır; eski kayıtlarda null’dır. Hesap hash’e dahildir; aynı anahtar farklı hesapla kullanılırsa 409. Eksik hesap 400 `account_required`, bilinmeyen/başka işletmenin hesabı veya yöntem/tarih uyuşmazlığı 400, yetersiz nakit 409 `insufficient_cash`. Reddedilen işlemde kayıt oluşmaz.

`AccountPostingTests`: üç akışın işaret/bakiyeleri, eşzamanlı kasa ödemesi, geçmiş gün kasa açığı, hesap hareketi hatasında atomik rollback, eski isteğin güvenli tekrarı ve 102 hareketle sayfalama. Chrome testi hesap seçerek tahsilat/iade/tedarikçi ödemesi yapar; kayıp yanıtların bakiyelere bir kez yansıdığını kontrol eder.

## Gün sonu sayımı

Nakit kasa satırındaki **Gün sonu sayımı** ile fiziksel nakit, beklenen bakiye ve gerekçeli fark kaydedilir. Hesap bakiyesi değişmez; yeniden sayımlar geçmişte tutulur. Sonradan ilgili güne hareket eklenirse tekrar kontrol uyarısı gösterilir. [Kullanım ve API](gun-sonu-kasa-sayimi.md).

## Toplu tahsilat

[Toplu tahsilat](toplu-tahsilat.md), bir ödemeyi müşteri satışlarına ve devir kalemine dağıtır. Cari ekstre ve hesapta toplam bir kez görünür; satış tahsilat geçmişinde yalnız o satışa ayrılan pay yer alır.
