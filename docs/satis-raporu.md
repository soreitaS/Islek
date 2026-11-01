# Satış ve brüt kâr raporu

Blazor’da **Genel bakış → Satış raporu** veya **Satışlar → Satış raporu** kullanılabilir. Tarih filtresi, bütün dönem toplamları ve 50’lik ürün sayfalaması mevcut API üzerinden çalışır. Yeni migration gerekmez; yalnız işletme sahibine açıktır.

Rider’da İşlek API’yi Run ile açın. İşletme sahibi olarak **Genel bakış → Satış raporu** veya **Satışlar → Satış raporu** düğmesini kullanın. Başlangıç görünümü bu ayın ilk günü–bugün aralığıdır. Tarihleri değiştirip Göster’e basın; Tüm tarihler sınırları kaldırır. Çalışan bu raporu göremez ve API’ye erişemez.

## Hesaplama

- Satış: dönem içindeki satış satırlarının KDV hariç tutarı.
- İade: dönem içindeki ürün iadesi satırlarının KDV hariç tutarı.
- Net satış = satış − iade.
- Net satış maliyeti = satış satırlarının kayıtlı maliyeti − iade satırlarının kayıtlı maliyeti.
- Brüt kâr = net satış − net satış maliyeti.
- Brüt kâr marjı = brüt kâr / net satış × 100; yüzde iki ondalığa yuvarlanır. Net satış sıfır veya negatifse marj boş döner.
- Net KDV ve KDV dahil net tutar ayrıca gösterilir. Brüt kâr hesabı KDV hariçtir.

Örnek: 120 TL KDV dahil (%20) satış, 70 TL kayıtlı maliyet → 100 TL net satış, 30 TL brüt kâr, %30 marj.

Tarih sınırları dahildir ve kaydetme zamanı yerine belge işlem tarihi kullanılır. İade, asıl satışın tarihinden bağımsız olarak kendi işlem tarihinde düşülür. Bu yüzden yalnızca önceki dönem satışlarına ait iadelerin olduğu bir dönemde net satış ve maliyet negatif olabilir. Sonradan değişen ürün fiyatı veya alış maliyeti geçmiş hesapları değiştirmez; satış ve iade anında saklanan kuruş tutarları kullanılır.

Tahsilat, müşteriye para iadesi, tedarikçi ödemesi ve stok sayımı satış kârına eklenmez. Kira, maaş ve diğer işletme giderleri dahil değildir; sonuç net kâr değildir. Hizmetlerde kayıtlı satış maliyeti sıfırdır; hizmetin emek/gider maliyetini hesaplamaz.

## Ürün listesi ve API

Ürünler net miktara (satılan − iade edilen) göre azalan, eşitlikte ürün kodu ve kimliğine göre sıralanır. Farklı birimlerdeki miktarlar tek bir toplam adette birleştirilmez. Ürün açıklaması mevcut karttan, miktar ve mali tutarlar belge satırlarından alınır. Listede ilk 100 kart sınırı yoktur; aktif olmayan ürünlerin geçmiş satışları da hesaba katılır.

`GET /api/v1/tenants/{tenantId}/reports/sales?from=2026-10-01&to=2026-10-31&offset=0&limit=50`

`from` ve `to` isteğe bağlıdır (2000–2100); ters aralık reddedilir. `offset >= 0`, `limit` 1–100 (varsayılan 50). Yanıt: `from`, `to`, `totals`, `totalCount`, `offset`, `limit`, `hasMore`, `products`. Ürünlerde satılan/iade/net miktarlar ve `amounts` mali toplamları bulunur. Toplamlar sayfalama öncesi bütün döneme aittir. Boş dönem sıfır tutarlar, boş liste ve boş marj döndürür.

İşletme üyeliği ve Owner politikası zorunludur. EF işletme filtreleri ve PostgreSQL RLS uygulanır; yanıtlar `no-store` ile sunulur. Toplamlar ve sayfa aynı Repeatable Read görüntüsünden okunur. Yeni tablo veya migration gerekmez; bu özellik kayıt değiştirmez.

## Doğrulama

`python3 scripts/dev-db.py test --filter SalesReportTests`: maliyetin korunması, hizmet, ayrı tarihli iade, boş/negatif dönem, işletme izolasyonu, 120 ürünle sayfalama, değişmeyen genel toplam, yetki ve tarih doğrulaması.

`scripts/browser/smoke-ui.py`: gerçek Chrome ile masaüstü/telefon görünümü, tarih filtresi, tam iade sonrası sıfır toplam ve boş dönem; çalışan rapor düğmesini göremez. Testler ayrı geçici veritabanlarında çalışır.
