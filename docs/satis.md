# Cariye satış ve stok düşümü

**Satışlar → Yeni satış → Vade tarihi (isteğe bağlı)** ile satışın vadesini belirleyin. **Vade takibi** ekranı kalan borcu bulunan satışları tarihlerine göre listeler; tahsilat/iade sonrası tutar güncellenir. [Kurallar ve kullanım](vade-takibi.md).

**Satışlar → Yeni satış → Barkod** ile ürünü elle/okuyucuyla veya kamera üzerinden bulup ekleyebilirsiniz. Tekrar okutma mevcut tek satırın miktarını artırır ve fiyatını korur. Okutma satış kaydetmez; **Satışı kaydet** ile onaylanır. [Barkod kullanımı](barkod.md).

İşletme sahibi çok satırlı satış kaydedebilir. Satış, negatif stok hareketi, pozitif müşteri borcu ve `SalePosted.v1` outbox olayı aynı PostgreSQL transaction’ında oluşur. Veresiye satış tüm tutarı borç kaydeder; satış detayından kısmi/tam tahsilat alınabilir. Peşin satışta tam tahsilat ve seçilen hesap hareketi de aynı transaction içinde oluşur. Satış detayından [kısmi/tam iade](satis-iadesi.md) yapılabilir. İsimsiz peşin satış için Genel Müşteri desteği hazırdır. Satır iskontosu, karma ödeme ve sepet taslağı hazırdır; resmi fatura sonraki kapsamdır. [Tahsilat rehberi](tahsilat.md). Employee stok miktarını okuyabilir. Cashier kendi satışlarını okuyup verilen satış izinleriyle işlem yapabilir; toplam cari borçlar işletme sahibine açıktır. [Kasiyer yetkileri](kasiyer-yetkileri.md).

Blazor satış listesi ve yeni satış ekranı `http://localhost:5289/sales` altında çalışır. Çok satırlı veresiye/peşin satış, Genel Müşteri, satır iskontosu ve karma ödeme desteklenir. **Satış raporu** Blazor içinde açılır; eski satış arayüzüne geçiş kaldırılmıştır; barkod/kamera Blazor’da da kullanılabilir; son satış fiyatı ve geçmiş satıştan yeni sepet de Blazor’da kullanılabilir; satış sonrası tahsilat, ürün iadesi ve para iadesi de satış detayından Blazor içinde yapılır. Vade düzenleme, süreli paylaşım bağlantıları, hatırlatma mesajı ve PNG/PDF paylaşımı da satış detayında Blazor içinde kullanılabilir. Blazor sepet taslakları otomatik saklanır; X/Escape korur, **Beklet ve yeni satış** boş form açar, **Sepetler** geri yükleme/silme sunar; sonucu belirsiz gönderilmiş satışlar **Satış sonucunu kontrol et** ile aynı komut üzerinden kurtarılır.

## Arayüzden deneme

```sh
python3 scripts/dev-db.py start
python3 scripts/dev-db.py migrate
python3 scripts/dev-db.py run-api
```

1. [http://localhost:5289](http://localhost:5289) adresinde işletmeni seç. Stok ürünü veya hizmet seçilebilir. Kayıtlı cari müşteri türünde olmalıdır; Genel Müşteri seçimi için önceden cari açılmaz.
2. Gerekirse **Mal girişleri** ile 10 adet stok ekle.
3. **Satışlar → Yeni satış** aç. Müşteri ve ürünü seç; satış fiyatı/KDV ürün kartından gelir ve bu satış için değiştirilebilir. Ürün kartı fiyatı değişmez.
4. **2 adet, 120 TL, %20 KDV dahil** girip kaydet: satış toplamı **240 TL**, stok **8 adet** olur (başlangıçta 10 adet varsa).
5. **Cariler → Detay** içinde **Satışlardan kalan müşteri borcu** 240 TL görünür (başka satış yoksa). Tahsilat kaydedilmediyse borcun tamamı kalır. Detaydan 100 TL tahsilat alınca kalan 140 TL olur.
6. Mevcut stoğu aşan satış reddedilir; satış/borç/stok kaydı oluşmaz. Miktarı düzeltip yeniden kaydedebilirsin.

Hizmet satırları satılabilir; stoktan düşmez ve stok maliyeti sıfırdır. Aynı ürün birkaç satırda bulunabilir; miktarlar birlikte kontrol edilir. Kesinleşmiş satış için düzenleme/silme yoktur.

**Satışlar → Detay → Yazdır / PDF olarak kaydet** ile maliyet/kâr içermeyen müşteri özeti açılır. Tarayıcıdan yazdırılabilir veya PDF kaydedilebilir. [Satış özeti rehberi](satis-ozeti.md).

Özet sayfasında PNG/PDF dosyası hazırlayıp indirin veya desteklenen telefonda paylaşın. **Satışlar → Detay → Paylaşım bağlantıları** ile süreli, giriş gerektirmeyen ve iptal edilebilir müşteri bağlantısı oluşturun. Dış erişim gerçek HTTPS yayını gerektirir. [Paylaşım rehberi](satis-paylasimi.md).

Aynı cari müşteri ve tedarikçi olabiliyorsa alışlardan kalan borcunuz ile satışlardan kalan müşteri borcu **ayrı gösterilir**, otomatik mahsup yapılmaz. Hareketlerin işaretli toplamı net cari konumunu ifade eder; mahsup/birden fazla satışa toplu tahsilat dağıtımı ayrıca geliştirilecektir.

## API

Yol: `/api/v1/tenants/{tenantId}/sales`, aktif Owner veya izinli Cashier üyeliği gerekir; Cashier yalnız kendi satışlarına erişir.

- `GET ?limit=100`: son satışlar ve satırları; limit 1–100.
- `GET /{id}`: mevcut işletmenin satış detayı veya 404.
- `GET /customer-balances`: `{ partyId, receivable }` listesi, satış, bağlı tahsilat ve iade hareketlerinin işaretli toplamı; negatif tutar müşteriye geri ödenecek bakiyedir.
- `POST`: cookie, güncel `X-CSRF-TOKEN` ve UUID `Idempotency-Key` başlığı gerekir.

```json
{
  "customerId": "müşteri-uuid",
  "operationDate": "2026-10-18",
  "reference": "Tezgah satışı",
  "lines": [
    { "productId": "ürün-uuid", "quantity": 2, "unitPrice": 120,
      "taxRate": 20, "priceMode": "TaxInclusive" }
  ]
}
```

İlk kayıt 201 ve Location döner. Aynı işletme/satış türünde aynı anahtar+içerik 200 ile aynı satış kaydını döndürür (tahsil edilen/kalan alanları güncel türetilir); stok tekrar düşmez. Farklı içerikte aynı anahtar 409 döner. Yetersiz stok 409 ve Problem Details içinde `code: "insufficient_stock"` döner; bu hata hiçbir kayıt oluşturmaz. Arayüz bu durumda formu düzeltmeye izin verir. Bağlantı/5xx belirsizliğinde anahtar ve gövde korunur; yeniden açma/aynı sekmeyi yenileme sonrası önceki istek güvenle tekrar denenir. İstek otomatik tekrarlanmaz.

Miktar pozitif, en fazla 1.000.000; fiyat 0–1.000.000.000; ikisi en fazla dört ondalıktır. KDV 0–100 ve en fazla iki ondalıktır. Satır sayısı 1–100, işlem tarihi 2000–2100 arasındadır. Aktif müşteri/ürün ve aynı işletmeye ait kimlikler zorunludur. İstemci maliyet gönderemez; sözleşme dışı alanlar reddedilir. Yanıtlarda maliyet yoktur.

## Stok, maliyet ve tutarlılık

- Alış ve satış ortak işletme kilidi altında işlenir. Stok, hareketlerdeki miktar toplamıdır. Satış negatif miktar/negatif maliyet, mal girişi pozitif miktar/pozitif maliyet yazar. Eksi stok engellenir; iki eşzamanlı satış son birimi birlikte tüketemez.
- Maliyet, kayıt sırasındaki mevcut KDV hariç stok değeri / miktarıyla hesaplanır. Satırdaki birim maliyet 8 ondalık, tahsis edilen toplam maliyet 2 ondalık olarak saklanır. Kısmi çıkış AwayFromZero ile yuvarlanır; son çıkış kalan değerin tamamını tüketir. Toplam maliyet tahsisi esastır; birim maliyetin gösterim hassasiyetinden yeniden hesaplanmaz.
- Yeni alış, kalan stok miktarı/değeri üzerinden hareketli ortalamayı değiştirir. Önceki satışın maliyetini değiştirmez. İşlem tarihi geçmişe verilirse maliyet yine kayıt sırasına göre hesaplanır; geçmiş dönem maliyetleri geriye doğru yeniden hesaplanmaz.
- Fiyat/KDV hesabı TRY, satır bazında 2 ondalık ve AwayFromZero politikasını kullanır. Belge toplamları satır toplamlarıdır.
- Ürün adı/kodu/birimi/türü, fiyat/KDV, müşteri adı/kodu ve maliyet anlık görüntüleri saklanır. Kartın sonraki değişikliği belgeyi değiştirmez.
- `ST-yıl-sıra` numarası işletme/yıl kapsamında kilit altında tahsis edilir. Başarısız transaction numara tüketmez. Belge/satır/hareket/outbox değiştirilemez veya silinemez; düzeltme için bağlantılı ters belge geliştirilecektir.
- Outbox olayı atomik saklanır; arka plan dağıtıcısı henüz yoktur. Ürün/cari seçicileri tüm kartları 100’erli sayfalarla yükler; satış listesi son 100 kayıtla sınırlıdır.

## Doğrulama

```sh
python3 scripts/dev-db.py test
python3 scripts/dev-db.py check-model
.local/browser-venv/bin/python scripts/browser/smoke-ui.py
```

Gerçek PostgreSQL testleri: 10 giriş → 2 satış → stok 8/borç 240, hareketli maliyet, tükenme küsuratı, aynı ürünün birden fazla satırda satılması, son birimin eşzamanlı satışı, eşzamanlı aynı anahtar, satın almayla ortak kilit, outbox hatası sonrası rollback, tarih/fiyat hassasiyeti, maliyet gizliliği, RLS/tenant/yetki ve CSRF. Chrome testi masaüstü/telefon formu, yetersiz stok düzeltmesi ve sunucu kaydından sonra kayıp yanıt/sayfa yenilemesi/aynı isteğin güvenli tekrarını kapsar.

[Genel Müşteri ve satış anında tahsilat](pesin-satis.md) eklendi. Yeni satış ekranında kayıtlı müşteriye peşin/veresiye; Genel Müşteri’ye yalnız peşin satış yapılır. Peşin satışta satış, stok ve tam tahsilat tek veritabanı işlemiyle kaydedilir.

[Satır iskontosu](satir-iskontosu.md) ürün satırında yüzde/tutar indirimi ve nedenle kullanılır; KDV/tahsilat ve iadeler indirimli tutara dayanır.

[Karma ödeme](karma-odeme.md): peşin satış toplamını kasa, POS ve banka satırlarına bölerek tek onayla tahsil edebilirsiniz.

[Sepet taslağı ve bekletme](sepet-taslagi.md): kaydedilmemiş sepet bu tarayıcıda saklanır, geri açılırken güncel fiyat/stok kontrol edilir ve onaydan sonra mevcut satış akışıyla kaydedilir.

Müşteri bakiye özeti, satış/tahsilat/iade hareketlerine ek olarak müşteri rolündeki [devir bakiyesini](cari-devir-bakiyesi.md) ve devir düzeltmelerini içerir. Satış belgelerinin ve vade listesinin kendi kalan tutarları devirden etkilenmez.

## Fiyat hafızası ve tekrar sepet

Müşteri ve ürün seçilince son görünür satış fiyatı satır altında gösterilir. Satış detayındaki **Bu satıştan yeni sepet** güncel fiyatlarla yeni taslak açar. Kullanım, iskonto sonrası birim ve kasiyer sınırları: [Son fiyat ve tekrar sepet](son-fiyat-ve-tekrar-sepet.md).
