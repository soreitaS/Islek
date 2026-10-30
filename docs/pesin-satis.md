# Genel Müşteri ve satış anında tahsilat

İşletme sahibi **Satışlar → Yeni satış** ekranında satış ve tahsilatı birlikte kaydedebilir. Ürünler mevcut listeden veya barkodla eklenir; stoklu ürünlerde yeterli miktar bulunmalıdır.

## Kullanım

1. İsimsiz satış için **Genel Müşteri · Peşin satış** seçin. Önceden cari oluşturmanız gerekmez. Kayıtlı bir müşteriyi de seçebilirsiniz.
2. Genel Müşteri seçilince satış şekli **Peşin · şimdi tahsil et** olur. Kayıtlı müşteride **Veresiye · sonra tahsil et** veya **Peşin · şimdi tahsil et** seçilebilir.
3. Peşin satış için tahsilat yöntemini ve hesabı seçin: **Nakit → kasa**, **Kart → POS**, **Banka → banka hesabı**. Önceden Kasa ve banka bölümünde uygun hesap açılmalıdır. İşlem tarihi hesap açılışından önce olamaz.
4. Ürünleri, miktarları ve fiyatları kontrol edip **Satışı kaydet** düğmesine basın.

Peşin satışta toplamın tamamı tahsil edilir, satıştan kalan borç sıfır olur. Ayrı Tahsilat al işlemi gerekmez. Satış detayında satış anında tahsil edildiği ve mevcut tahsilat kaydı görünür. Peşin satışa vade girilemez veya sonradan vade eklenemez. Veresiye satışın önceki akışı ve vade desteği korunur.

[Karma ödeme](karma-odeme.md) ve [satır iskontosu](satir-iskontosu.md) hazırdır. Sepet taslağı hazırdır. Kısmi peşinat henüz bu akışta yoktur. Peşin toplam pozitif olmalıdır; tamamen bedelsiz veya kuruşa yuvarlandığında sıfır olan satış bu adımda reddedilir.

## Genel Müşteri kartı

İlk başarılı genel satış sırasında işletmeye özel tek bir sistem kartı oluşturulur. Başarısız işlem kart bırakmaz. Aynı anda yapılan satışlar aynı kartı kullanır; veritabanındaki filtreli tekil indeks de işletmede ikinci sistem kartını engeller.

Sistem kartı adından/kodundan tahmin edilmez. Önceden elle açılmış `GENEL-MUSTERI` kodlu normal bir cari varsa onun geçmişi kullanılmaz; sistem kartına farklı bir kod verilir. Genel Müşteri yalnız müşteridir, tedarikçi olarak kullanılamaz ve veresiye satış yapılamaz. Kişisel telefon/e-posta bilgisi eklenemez; iletişim düzenleme düğmesi gösterilmez. Carilerde ortak kart ve ekstresi okunabilir. Her satış ve iade kendi belge numarasıyla izlenir.

Sistem kartı cari CSV dışa aktarımına dahil edilmez. Başka işletmede ilk genel satışla yeniden oluşturulur; müşteri verileri ve fiyatlar işletmeler arasında paylaşılmaz. CSV’deki normal kartlar ve mevcut dosya biçimi değişmez.

## İşlem bütünlüğü ve tekrar deneme

Satış, maliyetli stok çıkışı, cari borç hareketi, tam tahsilat, cari alacak hareketi, seçilen hesap hareketi ve satış/tahsilat outbox kayıtları **aynı PostgreSQL transaction’ında** kaydedilir. Genel kart yeni oluşturuluyorsa o da aynı işlemdedir. Herhangi bir kayıt hatasında tamamı geri alınır. Mevcut tahsilat kuralları ortak koddan uygulanır; iç içe transaction açılmaz.

Satış, tahsilat ve stok işlemleri aynı işletme kilidini kullanır. Aynı son ürün iki kez satılamaz. Aynı `Idempotency-Key` ile aynı isteği tekrar göndermek ikinci satış/tahsilat oluşturmaz; hesap, yöntem, müşteri seçimi veya satırlar değişirse aynı anahtar 409 döndürür. Eski veresiye satış isteklerinin hash biçimi korunur.

Yanıt kaybolursa aynı sekmede sayfayı yenileyip **Yeni satış → Kaydı kontrol et / tekrar dene** kullanılır. Bekleyen kayıtta peşin/veresiye, tahsilat yöntemi ve seçilen hesap bilgisi korunur. Doğrulanmamış işlem yerine yeni satış başlatılmamalıdır.

İade ve para iadesi mevcut satış belgesi üzerinden yapılır. Ürün iadesi stoğu ve satış tutarını düzeltir; peşin alınan para ayrıca iade edilene kadar belgede geri ödenecek tutar görünür. Genel Müşteri’nin toplu ekstresi farklı isimsiz müşterilerin işlemlerini içerdiğinden iade ilgili satıştan takip edilir.

## API

`POST /api/v1/tenants/{tenantId}/sales`, işletme sahibi yetkisi, CSRF ve `Idempotency-Key` gerektirir. Yeni kayıt 201, aynı isteğin tekrarı 200 döndürür.

```json
{
  "useGeneralCustomer": true,
  "operationDate": "2026-10-24",
  "lines": [
    {
      "productId": "PRODUCT_UUID",
      "quantity": 2,
      "unitPrice": 120,
      "taxRate": 20,
      "priceMode": "TaxInclusive"
    }
  ],
  "immediatePayment": {
    "accountId": "CASH_ACCOUNT_UUID",
    "method": "Cash"
  }
}
```

Genel satışta `customerId` gönderilmez veya boş UUID olur. Genel seçimle birlikte başka müşteri kimliği gönderilemez. Kayıtlı müşteride gerçek `customerId` gönderilir ve `useGeneralCustomer` false/eksik olur. `immediatePayment` yoksa önceki veresiye davranışı korunur; gerçek Genel Müşteri kimliğini doğrudan vererek veresiye yasağı aşılamaz.

Tahsilat tutarı istemciden alınmaz; sunucu satırların KDV dahil, kuruşa yuvarlanmış toplamını kullanır. `immediatePayment` içinde `amount` gibi tanımsız alanlar reddedilir. Mevcut satış yanıtına `paidAtCheckout`, cari yanıtına `isGeneralCustomer` eklenmiştir. Önceki kayıtlar false kalır; geçmişte sonradan alınan tahsilatlar peşin satış diye yeniden sınıflandırılmaz.

`AddGeneralCustomerCheckout` migration’ı uygulanmalıdır: `python3 scripts/dev-db.py migrate`. Yeni tablo yoktur; mevcut işletme filtreleri, FORCE RLS ve runtime yetkileri korunur. Ardından Rider’da API’yi Stop/Run yapıp tarayıcıyı yenileyin.

## Doğrulama

`python3 scripts/dev-db.py test --filter CheckoutTests` gerçek PostgreSQL’de atomik kayıt, nakit/kart/banka, sunucu toplamı, hesap türü/tarihi ve işletme izolasyonu, eşzamanlı satış, mükerrer istek, outbox/hesap hatasında rollback, iade/para iadesi, rol/CSRF ve CSV kurallarını doğrular.

`.local/browser-venv/bin/python scripts/browser/smoke-ui.py --checkout-only` masaüstü/telefon, hesap yokluğu, stok yetersizliği, kayıp yanıt ve yenileme sonrası tekrar, kayıtlı müşteriyle peşin/veresiye ve hesap seçimini geçici test sunucusunda doğrular.

[Sepet taslağı ve bekletme](sepet-taslagi.md): kaydedilmemiş sepet bu tarayıcıda saklanır, geri açılırken güncel fiyat/stok kontrol edilir ve onaydan sonra mevcut satış akışıyla kaydedilir.
