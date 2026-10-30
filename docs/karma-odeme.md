# Satışta karma ödeme

**Satışlar → Yeni satış** ekranında Genel Müşteri veya kayıtlı müşteri seçin. Satış şekli **Peşin · şimdi tahsil et** olduğunda **Ödemeyi böl (karma ödeme)** kutusunu işaretleyin.

## Kullanım

1. Ürünleri, miktarları ve varsa satır iskontolarını girin.
2. Her ödeme satırında yöntemi, hesabı ve tutarı seçin: **Nakit → kasa**, **Kart → POS**, **Banka → banka hesabı**.
3. **Ödeme satırı ekle** ile farklı yöntem veya hesap ekleyin. Kullanılmayan satır kaldırılabilir; en az bir satır kalır.
4. **Kalanı bu satıra yaz** seçilen satırı, diğer ödemelerden sonra kalan tutarla doldurur. Ürün/iskonto değişirse yazılmış tutarlar otomatik değiştirilmez; yeniden kontrol edilir.
5. **Ödemeler toplamı** indirimli satış toplamına eşit olduğunda kaydedin. Eksik/fazla ödeme varken kayıt yapılmaz.

Örnek: 1.000 TL satış → 300 TL nakit kasa + 500 TL POS + 200 TL banka. Aynı yöntem/hesap birden fazla satırda kullanılabilir; her satır ayrı tahsilattır. Her tutar pozitif, iki ondalıklı ve en fazla 1.000.000.000 TL olabilir; bir satışta 1–10 ödeme satırı desteklenir. İşlem tarihi seçilen hesapların tamamının açılış tarihine uygun olmalıdır.

Bu adım tam peşin tahsilattır; ödeme toplamının altında açık borç bırakan kısmi peşinat değildir. Veresiye ve tek hesapla otomatik tam tahsilat akışları korunur. Genel Müşteri’de yalnız peşin satış yapılabilir. Peşin satışta vade girilemez.

## Kayıt bütünlüğü

Satış ve stok çıkışı birer kez kaydedilir. Her ödeme satırı için mevcut `SalePayment`, cari alacak hareketi, hesap hareketi ve outbox kaydı oluşturulur. Tüm satırlar satışla aynı PostgreSQL transaction’ındadır. İkinci/sonraki ödeme veya outbox kaydı başarısız olursa ilk ödemeler, satış, stok çıkışı ve yeni Genel Müşteri kartı dahil tamamı geri alınır.

Kayıp yanıt sonrasında aynı sekmede yenileyip **Yeni satış → Kaydı kontrol et / tekrar dene** kullanılmalıdır. Bekleyen kayıtta her ödeme satırının hesap/yöntem/tutarı korunur. Aynı işlem anahtarı ikinci satış veya tahsilat oluşturmaz. Tutar, hesap, yöntem, satır sırası veya satış içeriği değiştirilerek aynı anahtar tekrar gönderilemez. Eski tek tahsilat, iskontosuz ve veresiye isteklerinin hash biçimleri korunur.

Arayüz satır toplamını, iskontoyu ve KDV’yi tam sayı kuruş hesaplarıyla karşılaştırır; kayan nokta toplama farklarıyla doğru ödeme engellenmez. Örneğin 1 × 1,005 TL, KDV hariç %0 satırı 1,01 TL olur; 0,50 + 0,51 TL ile kapanır. Son kontrol her zaman sunucudadır.

## Detay, paylaşım ve iadeler

Satış detayında bütün TH tahsilat belgeleri ve ilgili hesapları görülebilir. Kasa/POS/banka hareketleri kendi tutarlarını alır. Müşteri özeti, PDF/PNG ve yeni paylaşım bağlantıları birden fazla tahsilatı mevcut liste üzerinden gösterir; özel hesap bilgileri paylaşılmaz.

Ürün iadesi ve para iadesi mevcut satış belgesinden yapılır. Para iadesi tek tek ödeme satırlarına otomatik dağıtılmaz; kullanıcı geri ödemenin yapıldığı hesabı/yöntemi seçer. Mevcut kalan borç, geri ödeme üst sınırı ve nakit bakiye kuralları korunur. Kısmi iadede matrah/KDV ayrı yuvarlandığından kuruş farkı oluşabilir; son iade tüm özgün tutarı tam kapatır.

## API

`POST /api/v1/tenants/{tenantId}/sales` mevcut işletme sahibi, CSRF ve `Idempotency-Key` gereksinimlerini korur. Satış satırları ve müşteri seçimine ek olarak:

```json
{
  "immediatePayments": [
    { "accountId": "CASH_UUID", "method": "Cash", "amount": 300 },
    { "accountId": "POS_UUID", "method": "Card", "amount": 500 },
    { "accountId": "BANK_UUID", "method": "Bank", "amount": 200 }
  ]
}
```

Bu örnekte indirimli satış toplamı 1.000 TL olmalıdır. `immediatePayment` tek tahsilat nesnesi ve `immediatePayments` listesi birlikte gönderilemez. Eksik/fazla toplam `400`, `code: checkout_total_mismatch`, `expectedTotal` döndürür. Yeni satış 201, aynı isteğin güvenli tekrarı 200 döndürür. Yanıttaki `paidAtCheckout` true, `paidAmount` toplam ödeme ve `remainingAmount` sıfır olur; mevcut satış tahsilat endpoint’i satırları listeler.

Yeni tablo/migration gerekmez; mevcut tahsilat ve hesap tabloları kullanılır. API değişikliği için Rider’da Stop/Run yapıp tarayıcıyı yenileyin.

## Doğrulama

- `python3 scripts/dev-db.py test --filter MixedCheckoutTests`: üç hesaplı iskonto sonrası satış, hatalı toplam/limitler, yanlış/yabancı hesap, ikinci ödeme/outbox hatasında rollback, eşzamanlı güvenli tekrar, kuruş yuvarlaması, tam iade/para iadesi ve yetkiler.
- `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --mixed-checkout-only`: telefon/masaüstü, eksik/fazla tutar, kalan tutarı doldurma, kayıp yanıt ve yeniden yükleme, çoklu tahsilat detayı, yuvarlama ve veresiye akışına dönüş.

[Sepet taslağı ve bekletme](sepet-taslagi.md): kaydedilmemiş sepet bu tarayıcıda saklanır, geri açılırken güncel fiyat/stok kontrol edilir ve onaydan sonra mevcut satış akışıyla kaydedilir.
