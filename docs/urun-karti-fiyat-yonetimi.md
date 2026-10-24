# Ürün kartı düzenleme ve fiyat yönetimi

İşletme sahibi **Ürünler → Detay → Kartı ve fiyatı düzenle** yolundan mevcut ürün/hizmetin adını, kategorisini, markasını, birim satış fiyatını, KDV oranını ve KDV dahil/hariç seçimini değiştirebilir. Kategori/marka isteğe bağlı, en fazla 100 karakterlik metinlerdir; listede gösterilir ve aramada kullanılır. Ayrı kategori/marka sözlüğü henüz yoktur. Yeni ürün formunda da girilebilir.

Fiyat 0–1.000.000.000 arasında, en fazla dört ondalıklı; KDV 0–100 arasında, en fazla iki ondalıklı olabilir. Para birimi TRY'dır. Değişiklik açıklaması zorunludur (500 karakter). Yeni fiyat sonraki satışların varsayılan fiyatıdır; satış satırında mevcut elle fiyat girişi devam eder. Toplu fiyat artışı, müşteri fiyat listesi veya kâr marjından otomatik fiyat hesaplama bu adımın kapsamında değildir.

**Değişiklik geçmişi**, önceki/yeni değerleri, kayıt zamanını, kullanıcıyı ve açıklamayı sayfalı gösterir. Ad/kategori/marka/fiyat/KDV ve arşiv durumundaki gerçek değişiklikler kaydedilir; aynı değerleri tekrar kaydetmek geçmiş üretmez. İlk kayıt ve özellikten önceki değişiklikler için geriye dönük kayıt uydurulmaz. Barkod ve kritik stok düzenlemesi mevcut ayrı ekranlarından devam eder; bu geçmişin kapsamına dahil değildir.

Kart ve geçmiş kaydı tek veritabanı işlemiyle kaydedilir. Ekran açıldıktan sonra başka bir oturum kartı değiştirmişse 409 `product_changed` döner; arayüz güncel kartı açar, kullanıcı değişikliği kontrol ederek tekrar girer. Yanıt kaybolduktan sonra eski sürümü tekrar göndermek yeni bir değişiklik üretmez. Geçmiş `PostedEntity` korumasına, sadece SELECT/INSERT veritabanı yetkisine ve FORCE RLS işletme izolasyonuna sahiptir.

## Arşiv ve geçmiş belgeler

**Detay → Arşivle**, gerekçeyle kartı pasif yapar. **Ürünler → Arşiv → Detay → Yeniden etkinleştir** ile geri açılır. Arşivdeki kartın kodu/barkodu aynı işletmede başka karta verilemez.

Arşivdeki ürün yeni satış, mal girişi ve stok sayımında seçilemez; API de bunları reddeder. Arşivleme ve finansal/stok işlemleri aynı işletme kilidinde sıraya girer. Stok silinmez, değerlenmiş maliyet değişmez; stok hareketleri okunabilir. Aktif stok uyarıları arşiv kartını kapsamaz. Geçmiş satış/alışlara ait iadeler belge üzerinden devam eder.

Önceki satışın ürün adı, fiyatı, KDV'si ve maliyeti kendi satırında sabittir; kart düzenlemek geçmiş satış, iade veya sabit müşteri paylaşımını yeniden hesaplamaz. Ürün kodu, türü ve birimi bu ekrandan değiştirilmez. Stok miktarı mal girişi ve stok sayımıyla yönetilir.

CSV şablonu kategori, marka ve aktif durumunu taşır. Arşivdeki ürün başka işletmeye aktarıldığında arşivde kalır. Eski dokuz sütunlu dosyalar kategori/marka olmadan, aktif ürün olarak kabul edilir. İçe aktarma mevcut kartları güncellemez; fiyat geçmişi CSV'ye aktarılmaz.

## API ve kurulum

- `PUT /api/v1/tenants/{tenantId}/products/{id}`: `name`, `category`, `brand`, `unitPrice`, `taxRate`, `priceMode`, `version`, `reason`. Kategori/markayı temizlemek için açıkça `null` gönderilir.
- `PUT …/products/{id}/status`: `isActive`, `version`, `reason`.
- `GET …/products/{id}/changes?offset=0&limit=25`: toplam kayıt, sayfa ve önceki/yeni değerler; limit en fazla 100.

Bu işlemler yalnız işletme sahibine açıktır; yazma isteklerinde CSRF gereklidir. Ürün liste/detay yanıtları kategori, marka ve aktif durumunu içerir; liste API'si arşivdekileri de döndürür, arayüz filtreler.

`AddProductCardManagement` migration'ı ve güncel `scripts/grant-runtime.sql` uygulanmalıdır. Yerel yardımcı: `python3 scripts/dev-db.py migrate`. Sonrasında Rider'da API'yi Stop/Run yapıp tarayıcıyı yenileyin. Geçici HTTPS tüneli bu işlem için açılmaz.
