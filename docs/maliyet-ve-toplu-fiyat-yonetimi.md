# A5 — Maliyet kontrolü ve toplu fiyat yönetimi

## 1. Fiyat önerisi hesaplama sözleşmesi

İlk teslim, aktif stok ürünü için mevcut stok maliyetini ve ürün kartındaki satış fiyatını karşılaştırır. İşletme sahibinin girdiği hedef brüt marja göre birim fiyat önerisi hesaplanır. Hesap önizlemedir. Kalıcı fiyat değişikliği A5’in onay ve fiyat geçmişi adımlarında ele alınır.

| Alan | Kaynak ve anlamı |
| --- | --- |
| Güncel birim maliyet (`C`) | Ürünün kesinleşmiş stok hareketlerinden gelen **KDV hariç güncel stok değeri ÷ eldeki miktar**. Aynı stok değerleme kaynağı satış maliyetinde de kullanılır. Son alış fiyatı ve yeniden alış teklifi yerine kayıtlı hareketli ortalama esas alınır. |
| Mevcut birim satış fiyatı | Ürün kartındaki `UnitPrice`, `TaxRate` ve `PriceMode`. Karşılaştırma fiyatı `P`, birim satış fiyatının KDV hariç karşılığıdır. Formüllerde TRY ve karttaki birim kullanılır. |
| Hedef brüt marj (`M`) | İşletme sahibinin yüzde olarak girdiği değer. `0 ≤ M < 100` ve en fazla iki ondalık basamak. Hesaba `m = M / 100` olarak girer. |
| Önerilen birim fiyat | Hedef marjı sağlayan matematiksel eşik. Hesap KDV hariç yapılır ve kartın fiyat tipine göre kullanıcıya sunulur. |

### Formüller

| Hesap | Formül |
| --- | --- |
| Karşılaştırma fiyatı (`P`) | KDV hariç kartta `UnitPrice`. KDV dahil kartta `UnitPrice / (1 + TaxRate / 100)`. |
| Mevcut birim brüt kâr | `P − C` |
| Mevcut brüt marj | `(P − C) / P × 100`, `P > 0` ise. Maliyet fiyatı aşarsa negatif değer görülebilir. |
| Önerilen asgari net fiyat (`P*`) | `C / (1 − m)` |
| Kartın fiyat tipindeki öneri | KDV hariç kartta `P*`. KDV dahil kartta `P* × (1 + TaxRate / 100)`. |

Hesap `decimal` hassasiyetini kullanır. Ara değerler ekran gösterimine göre yuvarlanmaz. Ürün kartının 1 milyar TL ve dört ondalık fiyat sınırı geçerlidir. Matematiksel eşik kartın üst sınırını aşıyorsa uygulanabilir fiyat önerisi üretilemez. Kart fiyatına dönüştürürken kullanılacak yuvarlama ve satış hesaplarıyla mutabakat ilgili kabul adımında kesinleştirilecek.

Güncel maliyet pozitifse sıfır liste fiyatı için hedefe göre öneri hesaplanabilir. Bu durumda mevcut marj tanımsızdır. Pozitif stok ve pozitif güncel maliyet, marj önerisi için ön koşuldur. [Eksik ve sıfır maliyet kuralları](#3-eksik-ve-sıfır-maliyet).

Öneri, ürün kartındaki iskonto öncesi birim fiyatı esas alır. POS komisyonu ve işletme giderleri brüt marj hesabının dışında kalır. Kesinleşmiş satışların kârlılığı satış anında kaydedilen maliyet ve iskonto sonrası net satış üzerinden raporlanır. Yeni stok maliyeti, öneri veya fiyat değişikliği eski satışları etkilemez.

Güncel yeniden alış teklifi, kayıtlı stok maliyetinden ayrı bir girdidir. Eski ürün planındaki bu seçenek sonraki kapsamda kendi kaynağı ve tarihiyle değerlendirilir. [Yeniden alış maliyeti araştırması](gelistirme-yol-haritasi-2026-10-24.md#62-fiyat-kontrolü-muhasebe-maliyeti-ile-yeniden-alış-maliyetini-ayır)

### Hesap örnekleri

| Girdi | Beklenen sonuç |
| --- | --- |
| Güncel maliyet 100 TL, kart fiyatı 120 TL KDV hariç, hedef %20 | Mevcut birim brüt kâr 20 TL, mevcut marj yaklaşık %16,67, önerilen net fiyat **125 TL**. |
| Güncel maliyet 100 TL, kart fiyatı 144 TL KDV dahil, KDV %20, hedef %20 | Net karşılaştırma fiyatı 120 TL, mevcut marj yaklaşık %16,67, önerilen kart fiyatı **150 TL KDV dahil**. |
| Güncel maliyet 100 TL, kart fiyatı 80 TL KDV hariç, hedef %0 | Mevcut birim brüt kâr −20 TL, mevcut marj −%25, önerilen net fiyat **100 TL**. |
| Güncel maliyet 100 TL, liste fiyatı 0 TL, hedef %25 | Mevcut marj tanımsız. Matematiksel net öneri **100 ÷ 0,75 TL**. |
| Hedef %100 veya negatif | Hedef geçersiz. Öneri hesaplanmaz. |

[Ürün fiyatı ve sınırları](urun-karti-fiyat-yonetimi.md) · [Stok değerleme ve satış maliyeti](satis.md#stok-maliyet-ve-tutarlılık) · [Brüt kâr raporu](satis-raporu.md)

## 2. Brüt marj, maliyet üzerine ekleme ve KDV

### Yüzde hesapları

Her iki yüzde de bölüm 1’deki KDV hariç birim satış fiyatı (`P`) ve güncel birim maliyet (`C`) üzerinden hesaplanır. İlk fiyat önerisinde kullanıcı girdisi **Hedef brüt marj (%)** olur. Maliyet üzerine ekleme yüzdesi karşılaştırma gösterimidir. Toplu değişiklikte sunulacak giriş seçenekleri ilgili A5 adımında belirlenir.

| Ölçü | Formül | Hesap koşulu |
| --- | --- | --- |
| Brüt marj (%) | `(P − C) / P × 100` | Geçerli maliyet ve `P > 0`. |
| Maliyet üzerine ekleme (%) | `(P − C) / C × 100` | Geçerli maliyet ve `C > 0`. |

100 TL maliyet ve 125 TL net fiyatta birim brüt kâr 25 TL, **brüt marj %20**, **maliyet üzerine ekleme %25** olur. Maliyete %20 eklenseydi net fiyat 120 TL, brüt marj yaklaşık %16,67 olurdu. Fiyat maliyetin altındaysa hesaplanabilen yüzdeler negatif gösterilir. Fiyat sıfır ve maliyet pozitifse brüt marj tanımsız, maliyet üzerine ekleme −%100 olur. Hesabı tanımsız değerler boş gösterilir. Ekrandaki yüzdeler iki ondalık basamakla gösterilir. Ham değerler fiyat hesabında korunur.

### KDV dahil ve hariç fiyat

Kartın kayıtlı `TaxRate` değeri ve `PriceMode` seçimi kullanılır. `K = 1 + TaxRate / 100`. Karttaki KDV oranı 0–100 aralığında ve en fazla iki ondalık basamaklıdır.

| Kartın fiyat tipi | Kart fiyatından net karşılaştırma fiyatı | KDV hariç öneriden kart fiyatı |
| --- | --- | --- |
| KDV hariç | `P = UnitPrice` | `UnitPrice önerisi = P*` |
| KDV dahil | `P = UnitPrice / K` | `UnitPrice önerisi = P* × K` |

- Maliyet KDV hariç stok değerinden gelir. Karttaki satış KDV oranı maliyete uygulanmaz. Net fiyat, birim brüt kâr, marj ve maliyet üzerine ekleme her zaman KDV hariç esasla karşılaştırılır.
- Önizlemede mevcut ve önerilen kart fiyatı aynı KDV oranı ve fiyat tipinde gösterilir. KDV dahil veya hariç etiketi tutarla birlikte yer alır. Tipler arası karşılaştırmada her tutar kendi KDV oranıyla nete çevrilir. %0 KDV’de katsayı 1’dir ve iki fiyat tipi aynı tutarı verir.
- Fiyat önerisinin birim hesabı `decimal` hassasiyetinde yürür. Belge kesildiğinde mevcut satış hesaplayıcısı miktar ve iskontoyu uygulayıp satırı kuruşa yuvarlar. Örneğin 1 adet × 100 TL KDV dahil satış, %20 KDV ile 83,33 TL net ve 16,67 TL KDV oluşturur. Öneride ara net 100 ÷ 1,20 olarak korunur. Kartın dört ondalık fiyatına son dönüş ve satış satırıyla mutabakat A5 yuvarlama adımında kesinleştirilecek. [Satış hesaplayıcısı](../Islek.Domain/Sales/SaleCalculator.cs)

### Kabul örnekleri

| Maliyet ve kart fiyatı | Brüt marj | Maliyet üzerine ekleme |
| --- | --- | --- |
| 100 TL maliyet, 125 TL KDV hariç | %20 | %25 |
| 100 TL maliyet, 150 TL KDV dahil (%20 KDV) | %20 | %25 |
| 100 TL maliyet, 125 TL KDV dahil (%0 KDV) | %20 | %25 |
| 100 TL maliyet, 96 TL KDV dahil (%20 KDV) | −%25 | −%20 |
| 100 TL maliyet, 0 TL fiyat | Boş | −%100 |

## 3. Eksik ve sıfır maliyet

Fiyat önerisinin maliyet kaynağı ürünün stok hareketlerindeki `Quantity` ve `NetCost` toplamlarıdır. Sorgu, hiç hareket bulunmayan ürün ile toplam stok değeri sıfır olan ürünü ayrı değerlendirebilmek için stok hareketi grubunun varlığını korur. `NetCost` kayıtlı bir tutardır. Pozitif miktarda sıfır stok değeri, maliyet kaydı bulunan fakat toplam değeri sıfır olan bir stok anlamına gelir. Bedelsiz başlangıç stoğu buna bir örnektir. [Stok hareketi modeli](../Islek.Domain/Purchasing/GoodsReceipt.cs) · [Başlangıç stoğu kuralları](stok-sayimi.md#ürün-oluştururken-başlangıç-stoğu)

| Durum | Güncel maliyet gösterimi | İşletme sahibine gösterilecek uyarı |
| --- | --- | --- |
| Stok ürünü için hareket kaydı bulunmuyor. | Boş | **Bu ürün için stok maliyeti kaydı yok. Hedef marja göre fiyat önerisi hesaplanamadı.** |
| Hareket kaydı var ve eldeki miktar sıfır. | Boş | **Stokta ürün kalmadığı için güncel birim maliyet hesaplanamadı.** |
| Elde stok var ve stok değeri tam olarak sıfır. | `0 TL` | **Kayıtlı stok maliyeti 0 TL. Hedef marja göre fiyat önerisi hesaplanamadı.** |
| Miktar negatif, stok değeri negatif veya sıfır miktarda stok değeri kalmış. | Boş | **Stok miktarı ve değeri tutarsız. Fiyat önerisi için stok kayıtlarını kontrol edin.** |
| Hizmet kartı. | Uygulanmaz | **Bu hizmet için stok maliyeti hesaplanmaz.** |

Tutarsız kayıt kontrolü, sıfır stok ve sıfır maliyet kontrollerinden önce gelir. Pozitif stok ve pozitif stok değeri varsa birim maliyet hesaplanır. Pozitif bir maliyet ekranda yuvarlanınca `0,00 TL` görünecek kadar küçükse **0,01 TL’den az** olarak gösterilir. Hesapta tam değer kullanılır.

Tüm uyarı durumlarında mevcut liste fiyatı gösterilir. Birim brüt kâr, brüt marj, maliyet üzerine ekleme ve hedef marjdan önerilen fiyat boş kalır. Hesaplanamayan tutar veya yüzde için API değeri `null`, ekrandaki karşılığı **—** olur. Sıfır maliyet satırında yalnız kayıtlı maliyet `0 TL` olarak görünür. Hedef marja dayalı öneri sunucuda da hesaplanmaz ve uygulanabilir fiyat olarak onaya gelemez. İşletme sahibi mevcut ürün kartı fiyat düzenleme akışını kullanabilir.

Son alış fiyatı, geçmiş satış maliyeti veya satış fiyatı yedek maliyet olarak kullanılmaz. Sıfır maliyetli stok, pozitif değer getiren yeni kesinleşmiş stok hareketlerinden sonra hesaplanabilir. Bu adım stok kaydı veya fiyatı değiştirmez. Veri okuma hatası, kullanıcıya yeniden deneme olanağı veren ayrı bir hata durumudur.

Kabul örneklerinde yeni ürünün maliyeti boş, bedelsiz 10 adet stoğun maliyeti `0 TL` görünür. İki durumda da pozitif liste fiyatı ve geçerli hedef girilmiş olsa bile marj ve öneri boştur. Bedelsiz 10 adedin yanına toplam değeri 100 TL olan 10 adet kesinleşmiş giriş kaydedilirse 20 adet ve 100 TL stok değeri üzerinden güncel birim maliyet **5 TL** olur. Bu durumda %20 hedef brüt marj için net fiyat önerisi **6,25 TL**’dir.
