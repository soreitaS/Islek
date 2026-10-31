# Ürün ve cari CSV dışa aktarma

31 Ekim 2026: Bu işlemler Blazor’da da **Ürünler → CSV içe/dışa aktar** ve **CSV aktarımı → Ürünler / Cariler** üzerinden kullanılabilir. [Blazor kullanım ve kurtarma akışı](blazor-donusumu.md#csv-içedışa-aktarma-31-ekim-2026).

İşletme sahibi **Ürünler → CSV dışa aktar** veya **Cariler → CSV dışa aktar** düğmesini kullanır. Ürünler `urunler.csv`, cariler `cariler.csv` adıyla indirilir. Telefon ve masaüstünde aynı düğme kullanılır. Dosya hazırlanırken düğme bekler; indirme başarısız olursa hata gösterilir ve tekrar denenebilir.

## Dosyanın kapsamı

Dosya, seçilen işletmenin otomatik Genel Müşteri kartı dışındaki **tüm kartlarını** kapsar; arama, ürün/hizmet veya müşteri/tedarikçi filtresinden etkilenmez. İlk 100 kayıtla sınırlanmaz. Boş işletmede yalnızca başlık satırı bulunur.

Ürün dosyasının sütunları:

```csv
Kod;Ad;Barkod;Birim;Tur;BirimFiyat;KdvOrani;FiyatTipi;MinimumStok;Kategori;Marka;Aktif
```

Cari dosyasının sütunları:

```csv
Kod;Ad;Musteri;Tedarikci;Telefon;Eposta
```

Ürün türü `Stok/Hizmet`, fiyat tipi `Dahil/Haric`, cari rolleri `Evet/Hayir` olarak yazılır. Fiyatlar dört, vergi oranları iki ondalığa kadar korunur; ondalık ayırıcı virgüldür. Boş barkod veya minimum stok alanı boş hücre olur. Dosya UTF-8 BOM, noktalı virgül ayırıcı ve CRLF satır sonu kullanır. Türkçe karakterler, alan içindeki ayırıcılar, çift tırnaklar ve çok satırlı adlar CSV kurallarına göre yazılır.

Dosya kart bilgilerini kapsar. Stok miktarı, maliyet/kâr, cari bakiye, ödeme/hesap bilgileri, satışlar ve belge geçmişi bu dosyalara eklenmez. Tam veritabanı yedeklemesi ayrıca planlanır.

## Excel ve geri aktarma

Dosya [CSV içe aktarma](csv-ice-aktarma.md) şablonuyla aynı sütun düzenindedir. İndirilen dosya başka işletmede önizlenip onaylanabilir. Aynı işletmeye geri yüklemede mevcut kod/barkodlar tekrar hatası verir; kartlar güncellenmez. Dışa aktarma 500 kayıtla sınırlı değildir; içe aktarma dosya başına 500 kayıt / 1 MiB kabul ettiğinden büyük dosyalar başlıkları korunarak bölünmelidir.

Formül başlangıcına benzeyen metinlere ve sayıyla başlayan metin alanlarına, çift tırnak içinde başa sekme karakteri eklenir. Bu işlem formül yorumlama riskini azaltır ve sayısal kod/barkodların metin olarak taşınmasına yardımcı olur. İçeri aktarma ayrıştırıcısı bu sınır sekmesini temizler; özgün kod, barkod ve ad geri alınır. Veritabanındaki kart değişmez. Sayısal fiyat/vergi hücrelerine bu koruma eklenmez.

Koruma seçimi [OWASP CSV Injection rehberindeki](https://github.com/OWASP/www-community/blob/master/pages/attacks/CSV_Injection.md) Excel için sekme öneki yaklaşımını izler. Hesap tablosu uygulamaları farklı davranabilir; Excel’de gerekirse **Veri → Metinden/CSV’den** yolunu kullanıp kod/barkod sütunlarını metin olarak seçin. Dosya dış uygulamada değiştirilip yeniden kaydedildiğinde biçimlendirme veya koruyucu karakterler değişebilir.

## Erişim ve API

- `GET /api/v1/tenants/{tenantId}/card-exports/products`
- `GET /api/v1/tenants/{tenantId}/card-exports/parties`

Aktif işletme sahibi üyeliği gerekir. Oturumsuz istek 401, çalışan/yetkisiz istek 403, geçersiz tür 404 döndürür. EF tenant filtresi ve PostgreSQL RLS kullanılır. Her dosya tek SQL sorgusundan okunur; kayıtlar aynı sorgu görüntüsüne aittir. Veri yazılmaz. Yanıt `text/csv; charset=utf-8`, dosya eki ve `no-store` başlıklarıyla sunulur. Mevcut `exports` hız sınırı uygulanır. Dosya sunucuda kalıcı olarak saklanmaz.

Bu adım migration veya ek paket gerektirmez. API’yi yeniden başlatıp sayfayı yenilemek yeterlidir.

## Doğrulama

Birim/API/PostgreSQL testleri UTF-8 BOM, tırnaklama, formül benzeri metinler, sayısal kodlar, dört ondalıklı fiyatlar, müşteri/tedarikçi rolleri, geri ayrıştırma, 601 kaydın tamamı, boş işletme, yetkiler ve işletme izolasyonunu kapsar. Chrome testi gerçek indirme, arama/filtreye rağmen tüm kayıtlar, telefonda taşma olmaması, başarısız indirmeden sonra tekrar ve indirilen dosyanın başka işletmeye geri aktarılmasını doğrular.

CSV tarayıcı kontrolü: `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --imports-only`. İndirilen örnekler ve telefon görüntüsü `.local/ui-artifacts/csv-disari-*` ile `csv-disa-aktarma-telefon.png` altındadır. Excel uygulamasının kendi iç davranışı otomatik testte çalıştırılmaz.

Cari dosyası kayıtlı telefon ve e-posta bilgilerini de içerir; boş iletişim alanları boş hücre olarak yazılır. Telefonun + işareti metin/formül korumasıyla korunur ve içe aktarmada geri alınır.

Ürün şablonundaki `Kategori` ve `Marka` isteğe bağlı, en fazla 100 karakterdir. `Aktif`, `Evet` veya `Hayir` olmalıdır; arşiv durumu dışa aktarma/yeniden aktarmada korunur. Önceki dokuz sütunlu ürün dosyaları da kabul edilir; kategori/marka boş ve kart aktif olur. Arşivdeki kartlar dışa aktarmaya dahildir. [Kart düzenleme ve fiyat geçmişi](urun-karti-fiyat-yonetimi.md).

Otomatik **Genel Müşteri** sistem kartı cari CSV dışa aktarımına dahil edilmez; başka işletmede ilk başarılı genel peşin satışla oluşur. Normal cari dosyalarının biçimi değişmemiştir. [Peşin satış akışı](pesin-satis.md).
