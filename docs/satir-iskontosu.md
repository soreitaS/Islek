# Satışta satır iskontosu

**Satışlar → Yeni satış** ekranında ürün satırının **Satır iskontosu** alanından `İskonto yok`, `Yüzde (%)` veya `Tutar (₺)` seçilebilir. İndirim ürün kartının fiyatını değiştirmez; yalnız bu satış satırına uygulanır. Peşin ve veresiye satışta kullanılabilir.

## Kullanım ve hesaplama

1. Ürün, miktar, birim fiyat ve KDV dahil/hariç seçimini kontrol edin.
2. İskonto türünü seçin, değerini girin ve **İskonto nedeni** alanını doldurun.
3. Satışın tahmini toplamını kontrol edip kaydedin. Peşin satışta indirimli toplamın tamamı tahsil edilir.

**Tutar indirimi satır toplamından düşülür; birim başına değildir.** Girilen fiyat KDV dahilse dahil satır tutarından, hariçse hariç satır tutarından indirilir. İndirim sonrası matrah/KDV hesaplanır.

Örnekler:

| Satır | İskonto | KDV hariç | KDV | Tahsil edilecek |
| --- | --- | --- | --- | --- |
| 2 × 120 TL, KDV dahil, %20 KDV | %10 (24 TL) | 180 TL | 36 TL | 216 TL |
| 2 × 120 TL, KDV hariç, %20 KDV | 24 TL | 216 TL | 43,20 TL | 259,20 TL |

Önce miktar × birim fiyat kuruşa yuvarlanır. Yüzde indirimi bu tutardan hesaplanıp kuruşa yuvarlanır; ardından KDV hesaplanır. Yuvarlama `AwayFromZero` kuralını izler. Arayüz tahmin gösterir; kayıtta sunucunun decimal hesaplaması kullanılır.

İskonto değeri en fazla iki ondalıklıdır. Yüzde 0’dan büyük ve en fazla 100 olabilir. Tutar pozitif olmalı ve satır toplamını aşmamalıdır. İndirim yoksa değer 0, neden boş olmalıdır. Neden indirimli satırda zorunludur, en fazla 500 karakterdir. Tamamen sıfıra inen peşin satış önceki peşin toplam kuralı gereği reddedilir; sıfır tutarlı tahsilat oluşturulmaz.

## Kayıt ve iade

Satırda özgün birim fiyat, iskonto türü/değeri, uygulanan indirim, indirimin KDV hariç karşılığı ve nedeni sabitlenir. Kullanıcı ve zaman satış kaydında korunur. Kesinleşen satır değiştirilemez. Aynı işlem anahtarıyla değer veya neden değiştirilerek tekrar gönderim 409 verir; eski iskontosuz/bekleyen peşin satış isteklerinin hash biçimi korunur.

İade **özgün indirimli satış tutarı** üzerinden hesaplanır. Kısmi iadelerde satırın net/KDV/maliyet ve indirim tutarları kümülatif dağıtılır; son iadede kalan kuruş farkı tam kapatılır. Tam iadelerin toplamı özgün satış tutarını ve indirimini aşmaz. Peşin tahsil edilmiş satışta indirimli iade tutarı kadar geri ödeme yükümlülüğü oluşur; para iadesi mevcut ayrı akıştan yapılır.

İskonto stok miktarını veya hareketli ortalama maliyeti değiştirmez. Brüt kâr indirimli net satıştan hesaplanır. **Satış raporu** ve **Dönemsel kârlılık** ekranlarındaki **Net iskonto (KDV hariç)** bilgi amaçlıdır; zaten indirilmiş net satıştan ikinci kez düşülmez. İadeler kendi işlem tarihlerinde iskontoyu tersler. Yalnız önceki dönemin iadelerini içeren bir raporda net iskonto negatif olabilir.

## Müşteriye paylaşım

Satış detayında neden dahil tüm iskonto bilgisi işletme sahibine gösterilir. Müşteri özeti, PNG/PDF ve yeni paylaşım bağlantıları indirim türü/değeri/tutarını gösterir; **iskonto nedeni paylaşılmaz**. Önceden oluşturulmuş sabit bağlantılar değişmez. Eski bağlantılarda eksik iskonto alanları sıfır/`None` kabul edilir.

## API ve kurulum

Satış satırına isteğe bağlı alanlar eklenmiştir:

```json
{
  "productId": "PRODUCT_UUID",
  "quantity": 2,
  "unitPrice": 120,
  "taxRate": 20,
  "priceMode": "TaxInclusive",
  "discountKind": "Percentage",
  "discountValue": 10,
  "discountReason": "Kampanya"
}
```

`discountKind`: `None`, `Percentage`, `Amount`. Eksik alanlar iskontosuz eski davranışı korur. Satış/iade yanıtları `discountKind`, `discountValue`, `discountAmount`, `discountNetAmount`, `discountReason` içerir. Müşteri sözleşmesinde `discountNetAmount` ve `discountReason` bulunmaz. `POST /api/v1/sales/calculations/line` aynı matematiği `discountKind` ve `discountValue` ile önizleyebilir; kayıt oluşturmaz.

`AddSaleLineDiscounts` migration’ı satış ve satış iade satırlarına alanlar/kısıtlar ekler; önceki kayıtlar sıfır/None kalır. Yeni tablo veya yetki gerekmez. `python3 scripts/dev-db.py migrate` sonrasında Rider’da Stop/Run ve tarayıcı yenilemesi gerekir.

Bu adım satır iskontosudur. [Karma ödeme](karma-odeme.md) hazırdır. Sepet taslağı hazırdır. Belge geneline indirim dağıtımı ve çalışan iskonto limitleri sonraki kapsamdadır.

## Doğrulama

- `python3 scripts/dev-db.py test --filter Discount`: KDV dahil/hariç, yüzde/tutar, kesirli miktar, yuvarlama, sınırlar, peşin tahsilat, parçalı iade, stok maliyeti, rapor, güvenli tekrar ve müşteri verisi kapsamı.
- `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --discount-only`: masaüstü/telefon, zorunlu neden, hatalı tutar, peşin satış, indirimli iade ve müşteri özeti.

[Sepet taslağı ve bekletme](sepet-taslagi.md): kaydedilmemiş sepet bu tarayıcıda saklanır, geri açılırken güncel fiyat/stok kontrol edilir ve onaydan sonra mevcut satış akışıyla kaydedilir.
