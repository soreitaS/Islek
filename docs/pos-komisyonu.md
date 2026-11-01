# POS aktarımında komisyon

Blazor’da **Kasa ve banka → Transfer yap** ile POS → banka kesintisi girilir. **POS komisyonları** düğmesi tarihli toplamı, sayfalı listeyi ve transfer detayını açar. Yeni migration gerekmez.

**Kasa ve banka → Transfer yap** yolunu açın. Kaynak olarak POS, hedef olarak banka hesabı seçtiğinizde **Komisyon tutarı (₺)** alanı görünür. Transfer tutarı POS’tan çıkacak toplamdır; komisyonu bankanın kestiği toplam tutar olarak girin. Önizleme hedefe geçecek net tutarı gösterir.

Örnek: Transfer 1.000 TL, komisyon 20 TL → POS’tan 1.000 TL çıkar, bankaya 980 TL girer ve 20 TL POS komisyon gideri kaydedilir. Bankadan ayrıca bir kez daha 20 TL düşülmez. İşletmenin toplam hesap bakiyesi yalnızca komisyon kadar azalır.

**Kasa ve banka → POS komisyonları** tarih aralığına göre giderleri ve toplamını gösterir. Liste 50’şer kayıtla sayfalanır; toplam bütün seçili döneme aittir. Transfer detayı, kaynak/ hedef hesap, toplam çıkış, komisyon, net giriş, kullanıcı ve kayıt zamanını gösterir. Hesap hareketlerindeki Transfer detayı da aynı belgeyi açar.

## Kurallar

- Komisyon yalnızca POS → banka aktarımında pozitif olabilir. Diğer yönlerde sıfır olmalıdır; arayüz yön değiştiğinde komisyonu sıfırlar ve alanı gizler.
- Komisyon sıfır veya pozitif, en fazla iki ondalıklı ve transfer tutarından küçük olmalıdır. Bankaya net giriş pozitif kalır. Yüzde yerine kesinti tutarı girilir.
- Sıfır komisyonda gider kaydı oluşturulmaz; mevcut komisyonsuz transfer akışı korunur.
- Kaynak bakiyesi brüt transfer tutarını karşılamalıdır. Açılış tarihi ve işletme kontrolleri uygulanır.
- Transfer belgesi, iki hesap hareketi, komisyon gideri ve outbox tek veritabanı işleminde kesinleşir. Herhangi biri başarısızsa tamamı geri alınır.
- Aynı işlem anahtarı/içerikle tekrar gönderimde bir gider kaydı oluşur. Komisyon değiştirilerek aynı anahtar kullanılırsa 409 döner. Önceki sürümdeki komisyonsuz isteklerin aynı anahtarla tekrarı da çalışır.
- Komisyon gideri değiştirilemez/silinemez. İşletme sahibi görebilir; çalışan gider API’sine ve menüsüne erişemez.

Gider, transfer işlem tarihinde kaydedilir. Cari ve stok etkilenmez; satış ve mevcut brüt kâr raporu değişmez. Bu gider ekranı net kâr hesabı değildir. KDV ayrıştırılmaz; bankanın kestiği toplam tutar kaydedilir. Gerçek banka transferi veya POS mutabakatı başlatılmaz.

## API

Mevcut `POST /api/v1/tenants/{tenantId}/account-transfers` gövdesine isteğe bağlı `commissionAmount` eklenir. Gönderilmezse sıfırdır:

```json
{
  "sourceAccountId": "11111111-1111-1111-1111-111111111111",
  "targetAccountId": "22222222-2222-2222-2222-222222222222",
  "amount": 1000,
  "commissionAmount": 20,
  "operationDate": "2026-10-19",
  "description": "POS gün sonu aktarımı"
}
```

Yanıtta `amount` kaynak çıkışı, `commissionAmount` gider, `netAmount` hedef girişidir; `commissionExpenseId` yalnızca pozitif komisyon varsa doludur. Diğer transfer sözleşmesi, CSRF ve UUID `Idempotency-Key` kuralları korunur. Komisyon hassasiyeti, sınırı veya yönü geçersizse 400 döner; kayıt yazılmaz.

`GET /api/v1/tenants/{tenantId}/pos-commission-expenses?from=2026-10-01&to=2026-10-31&offset=0&limit=50`

Tarih sınırları dahildir ve isteğe bağlıdır (2000–2100). `offset >= 0`, `limit` 1–100. Yanıt `from`, `to`, `totalAmount`, `totalCount`, `offset`, `limit`, `hasMore`, `entries` içerir. Satırda belge kimliği/numarası, işlem tarihi, hesap kodu/adları, brüt çıkış, net giriş, gider, açıklama, kaydeden ve kayıt zamanı bulunur. Boş dönemde toplam sıfır, liste boştur. Owner üyeliği zorunludur; no-store uygulanır. Sayfa ve toplamlar aynı Repeatable Read görüntüsünden okunur.

## Veri ve testler

`AddPosCommissions` transfer belgesine varsayılanı sıfır olan `commission_amount` sütununu, komisyon sınır kısıtını ve `pos_commission_expenses` tablosunu ekler. Önceki belgelere gider oluşturulmaz. Gider tablosunda FORCE RLS, işletme filtresi ve SELECT/INSERT yetkisi vardır. İşletme/transfer/tutar/tarih bileşik FK’si giderin belgedeki komisyonla eşleşmesini, transfer başına tekil indeks bir gider oluşmasını sağlar.

`python3 scripts/dev-db.py test --filter PosCommission`: net/brüt tutarlar, kuruş hassasiyeti, yön/sınır hataları, aynı anahtarla tekrar, sıfır komisyon uyumluluğu, gider hatasında rollback, RLS, yetkiler ve 120 kayıtla sayfalama/tarih toplamları. Chrome testi alanın doğru yönde açılmasını, önizlemeyi, gider listesini, banka/POS bakiyelerini ve kayıp yanıt sonrası güvenli tekrarı masaüstü/telefonda doğrular.
