# CSV ile ürün ve cari içe aktarma

31 Ekim 2026: Bu işlemler Blazor’da da **Ürünler → CSV içe/dışa aktar** ve **CSV aktarımı → Ürünler / Cariler** üzerinden kullanılabilir. [Blazor kullanım ve kurtarma akışı](blazor-donusumu.md#csv-içedışa-aktarma-31-ekim-2026).

Mevcut kartları aynı düzende almak için **Ürünler / Cariler → CSV dışa aktar** kullanılabilir. [Dışa aktarma ve geri yükleme kuralları](csv-disa-aktarma.md).

İşletme sahibi **Ürünler → CSV içe aktar** ile ürünleri, **Cariler → CSV içe aktar** ile müşteri/tedarikçileri aktarabilir. Çalışanlar bu işlemi kullanamaz.

## Kullanım

1. **CSV şablonunu indir** bağlantısından ilgili şablonu alın. Örnek veri satırını kendi kayıtlarınızla değiştirin; başlıkları ve sırasını koruyun.
2. Excel veya benzer bir uygulamada dosyayı **CSV UTF-8** olarak kaydedin. Doğrudan `.xlsx` dosyası kabul edilmez.
3. Dosyayı seçip **Dosyayı önizle** düğmesine basın. Satır numarası, alanlar ve hatalar gösterilir; henüz kart oluşturulmaz.
4. Hataları dosyada düzeltip yeniden yükleyin. Hata bulunan dosyada onay düğmesi gösterilmez; geçerli satırlar ayrı aktarılmaz.
5. Tüm satırlar geçerliyse **N kaydı onayla ve aktar** düğmesine basın. Kayıtlar tek veritabanı işlemiyle oluşturulur. **Kapat** aktarımı başlatmaz.

Dosya başına en fazla **500 kayıt ve 1 MiB** kabul edilir. Şablon noktalı virgülle ayrılır; virgül ayırıcılı dosyalar da kabul edilir. Alanın içinde ayırıcı/satır sonu varsa çift tırnak içine alın; alan içindeki tırnağı `""` olarak yazın. Başlık sırası sabittir; büyük/küçük harf farkı kabul edilir. Boş satırlar atlanır. Önizlemedeki numara kaydın dosyadaki fiziksel başlangıç satırıdır.

Kod ve barkodları Excel’de **metin** olarak tutun. Uygulama kendisine gelen `0000123` değerini korur; Excel’in kaldırdığı baştaki sıfırları geri getiremez.

## Ürün şablonu

```csv
Kod;Ad;Barkod;Birim;Tur;BirimFiyat;KdvOrani;FiyatTipi;MinimumStok;Kategori;Marka;Aktif
KILIF-001;Silikon kılıf;0000123;Adet;Stok;120,50;20;Dahil;5;Aksesuar;Örnek marka;Evet
HIZMET-001;Montaj;;Saat;Hizmet;100;20;Haric;;;;Evet
```

| Alan | Kural |
| --- | --- |
| Kod | Zorunlu; en fazla 64 karakter; büyük harfle saklanır. |
| Ad | Zorunlu; en fazla 200 karakter. |
| Barkod | İsteğe bağlı; en fazla 128 karakter. |
| Birim | Zorunlu; en fazla 20 karakter; örneğin Adet veya Saat. |
| Tur | `Stok` veya `Hizmet`. |
| BirimFiyat | 0–1.000.000.000; en fazla dört ondalık. |
| KdvOrani | 0–100; en fazla iki ondalık. |
| FiyatTipi | `Dahil` veya `Haric`. |
| MinimumStok | İsteğe bağlı; 0–1.000.000, en fazla dört ondalık. Hizmette boş bırakılır. |

Ondalık için virgül veya nokta kabul edilir; binlik ayırıcı/bilimsel gösterim kabul edilmez. Virgülle ayrılan CSV’de ondalık virgül içeren alan tırnak içine alınmalıdır. Para birimi TRY’dır.

Dosyadaki tekrarlı kod/barkodlar ve aynı işletmede mevcut kod/barkodlar hata gösterir. Mevcut ürünler güncellenmez. Bu adım **ürün kartlarını** oluşturur; stok ve maliyet için [mal girişi](mal-girisi.md) veya [stok sayımı](stok-sayimi.md) kullanılır.

## Cari şablonu

```csv
Kod;Ad;Musteri;Tedarikci;Telefon;Eposta
CARI-001;Deniz İletişim;Evet;Hayir;+90 532 123 45 67;deniz@example.test
CARI-002;Ortak Ticaret;Evet;Evet;;
```

Kod zorunlu/en fazla 64, ad zorunlu/en fazla 200 karakterdir. `Musteri` ve `Tedarikci` değerleri `Evet` veya `Hayir` olmalıdır. En az biri `Evet` olmalıdır; iki rol aynı caride kullanılabilir. Kod büyük harfle saklanır. Dosyada veya aynı işletmede tekrarlanan kod reddedilir. Mevcut cariler güncellenmez; açılış borcu/alacağı aktarılmaz. Başka işletmenin kartları çakışma sayılmaz.

## Güvenilirlik ve kayıt kapsamı

Geçerli önizleme **30 dakika** boyunca onaylanabilir; işletmeye, kullanıcıya, aktarım türüne ve dosya içeriğine bağlı imzalı/şifreli token içerir. Dosya değiştirilirse tekrar önizlenir. Onay anında kod/barkodlar yeniden kontrol edilir. Arada çakışan kart eklenmişse hiçbir satır kaydedilmez; dosya yeniden önizlenir.

Onay öncesinde işlem anahtarı ve token tarayıcının oturum depolamasına yazılır. Sonuç belirsizse **aynı sekmede** sayfayı yenileyip ilgili ekranın **Aktarım sonucunu kontrol et → Aktarımı kontrol et / tekrar dene** düğmesini kullanın. Aynı anahtar ikinci kez kart oluşturmaz. Başarılı işlem, önizleme süresi dolduktan sonra da aynı token/anahtarla doğrulanabilir. Oturum depolaması kullanılamıyorsa aktarım başlatılmaz. Sekme kapatıldığında bu depolama kaybolabilir.

Kartlarla birlikte değiştirilemeyen `islek.card_imports` denetim kaydı oluşur: işletme/işlem kimliği, tür, içerik özeti, satır sayısı, kullanıcı ve kayıt zamanı. CSV veritabanına kaydedilmez. Stok/cari hareketi üretilmez. EF tenant filtreleri ve PostgreSQL FORCE RLS uygulanır. Data Protection anahtarları kalıcı tutulmalıdır; anahtar kaybında bekleyen önizlemeler doğrulanamaz.

Kart listeleri API’den 100’erli sayfalarla tamamen yüklenir. İçe aktarılan 100. kayıttan sonraki kartlar da arama ve satış/mal girişi seçimlerinde kullanılabilir. Çok büyük kataloglarda sunucu tarafında arama ayrıca değerlendirilebilir.

## API / kurulum

Temel yol: `/api/v1/tenants/{tenantId}/card-imports/{kind}`. `kind`, `products` veya `parties` olur.

- `GET /template`: UTF-8 BOM içeren CSV.
- `POST /preview`: `{"csv":"..."}`. Yanıt `headers`, `rows` (`line`, `values`, `errors`), genel `errors`, `validCount`, `token`, `expiresAtUtc` içerir. Hatalı dosyada token yoktur.
- `POST /confirm`: `{"token":"..."}` ve UUID `Idempotency-Key`. Yanıt `id`, `kind`, `rowCount`, `createdAtUtc`, `createdByName`, `replayed` içerir.

Tüm uç noktalar aktif işletme sahibi üyeliği; POST işlemleri ayrıca CSRF başlığı gerektirir. Aynı anahtar/farklı içerik veya onay anında çakışma 409 döndürür. Geçersiz/yabancı veya süresi dolmuş önizleme 400 döndürür. Yanıtlar `no-store` ile sunulur. Ürün/cari listelerine `offset` eklenmiştir; yanıtlar mevcut dizi biçimini korur, `limit` en fazla 100’dür.

Migration `20261020190424_AddCardImports` denetim tablosunu ekler. Yerel güncelleme: `python3 scripts/dev-db.py migrate`, ardından API’yi yeniden başlatın.

Testler: CSV ayrıştırma/UTF-8/satır hataları, 500 kayıt, onay öncesi kayıt oluşmaması, son anda çakışma, rol/CSRF, işletme izolasyonu, eşzamanlı onay, güvenli tekrar ve stok/bakiye değişmemesi. Chrome testi masaüstü/telefon, dosya indirme/yükleme, hata düzeltme, vazgeçme, kayıp yanıt sonrası yeniden yükleme ve 100 kayıttan sonraki kartları kullanmayı kapsar. Görseller `.local/ui-artifacts/csv-*` altındadır.

Telefon ve e-posta isteğe bağlıdır. Eski dört sütunlu cari dosyaları da kabul edilir. [İletişim doğrulaması](cari-iletisim.md#csv).

Ürün şablonundaki `Kategori` ve `Marka` isteğe bağlı, en fazla 100 karakterdir. `Aktif`, `Evet` veya `Hayir` olmalıdır; arşiv durumu dışa aktarma/yeniden aktarmada korunur. Önceki dokuz sütunlu ürün dosyaları da kabul edilir; kategori/marka boş ve kart aktif olur. Arşivdeki kartlar dışa aktarmaya dahildir. [Kart düzenleme ve fiyat geçmişi](urun-karti-fiyat-yonetimi.md).

Otomatik **Genel Müşteri** sistem kartı cari CSV dışa aktarımına dahil edilmez; başka işletmede ilk başarılı genel peşin satışla oluşur. Normal cari dosyalarının biçimi değişmemiştir. [Peşin satış akışı](pesin-satis.md).
