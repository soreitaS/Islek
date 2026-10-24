# Satış özeti ve PDF / yazdırma

Satışta vade tarihi belirtilmişse müşteri özetinde, PNG/PDF çıktısında ve yeni sabit paylaşım bağlantısında **Vade tarihi** gösterilir. Önceki paylaşım bağlantıları sabit içeriklerini korur; vade alanı bulunmayan eski özetler okunmaya devam eder. [Vade takibi](vade-takibi.md).

İşletme sahibi **Satışlar → Detay → Yazdır / PDF olarak kaydet** bağlantısını açar. Yeni sekmede müşteriye verilecek satış özeti görüntülenir. Buradaki **Yazdır / PDF olarak kaydet** düğmesi tarayıcının yazdırma penceresini açar. Yazıcı seçebilir veya hedef olarak **PDF olarak kaydet** seçebilirsiniz. Tarayıcı üstbilgi/altbilgisini kapatarak sayfa adresini çıktıdan kaldırabilirsiniz. Yazdırma penceresinin seçenekleri kullanılan tarayıcı ve işletim sistemine göre değişir.

Bu sayfada **PNG hazırla** veya **PDF dosyası hazırla** ile doğrudan dosya oluşturulabilir. Hazır dosya indirilebilir; desteklenen telefonlarda paylaşım menüsünden WhatsApp seçilebilir. Ayrıca satış detayındaki **Paylaşım bağlantıları** bölümünden süreli müşteri bağlantısı oluşturulur. [Dosya ve bağlantı paylaşımı rehberi](satis-paylasimi.md).

## Çıktının içeriği

- İşletme adı, satış numarası ve işlem tarihi; satış anındaki müşteri adı/kodu.
- Ürün/hizmet adı, kodu, miktarı, birimi, birim fiyatı ve fiyatın KDV dahil/hariç oluşu.
- KDV oranı, satır KDV’si, KDV dahil satır tutarı ve iade edilen miktar.
- KDV hariç satış, KDV toplamı ve KDV dahil özgün satış toplamı.
- Ürün/hizmet iadesi toplamı, iade sonrası satış tutarı, tahsil edilen ve müşteriye geri ödenen tutarlar.
- Net tahsilat, kalan borç ve müşteriye geri ödenecek tutar.
- Tahsilat, ürün/hizmet iadesi ve müşteriye para iadesinin belge numarası, tarihi, yöntemi ve tutarı. Ürün iadelerinde satırlar da gösterilir.
- Hazırlanma zamanı (Türkiye saati) ve **“Satış özeti — resmî fatura değildir.”** açıklaması.

Satış satırlarındaki miktar ve fiyatlar yeniden hesaplanmaz; kesinleşmiş belgedeki tutarlar kullanılır. Birim fiyat gerektiğinde dört ondalıkla, miktar en fazla dört ondalıkla, para toplamları iki ondalıkla gösterilir. Sonradan ürün kartının adı veya fiyatı değişse de satışın özgün bilgileri korunur. İşletme adı mevcut işletme kaydından okunur.

Özet yalnızca seçilen satışın hareketlerini kapsar; aynı müşterinin başka satışları veya tedarikçi bakiyesi eklenmez. İade sonrası tutar = satış toplamı − ürün iadesi toplamı; net tahsilat = tahsilat − para iadesi. Kalan borç ve geri ödenecek tutar bu net tutarlardan hesaplanır. Ürün iadesi ile para iadesi ayrı gösterilir.

Özet açıldığı andaki kayıtların bir görüntüsüdür. Yeni tahsilat veya iade yapıldıysa özet yeniden açılmalı/yenilenmelidir; daha önce kaydedilmiş PDF kendiliğinden değişmez. Özet açmak, yazdırmak veya PDF kaydetmek satış/ödeme/stok kaydı oluşturmaz.

## Gizlilik ve erişim

Müşteri çıktısı ayrı, açık alanları tanımlanmış bir veri sözleşmesi kullanır. Maliyet, kâr, marj, stok değeri, hesap numarası/kodu/adı, kullanıcı kimliği/adı, istek özeti ve iç referans/notlar aktarılmaz. Tam veri nesneleri HTML’ye gömülmez. Ürün, müşteri ve işletme metinleri Razor tarafından HTML olarak kodlanır.

JSON, yazdırma ve dosya üretme uç noktaları aktif Owner üyeliği gerektirir; çalışan ve giriş yapmamış kişi erişemez. Başka işletmenin satışına erişilemez. EF filtreleri ve PostgreSQL RLS uygulanır; satış, satırlar ve ödeme/iade toplamları aynı Repeatable Read görüntüsünden okunur. Yanıtlar `no-store` ile sunulur. Yazdırma sayfası arama motorlarına indekslenmemesi için işaretlenir. Müşterinin oturumsuz açabileceği bağlantı ayrıca ve açıkça oluşturulur; bu bağlantı yalnızca oluşturulduğu andaki müşteri özetini gösterir.

## Yazdırma düzeni

A4 sayfa ve 14 mm kenar boşluğu kullanılır. Ekrandaki işlem düğmeleri ve yönlendirmeler yazdırılmaz. Uzun satışlar birden fazla sayfaya yayılır; tablo başlıkları tekrarlanır. Telefon ekranında tablolar yatay kaydırılabilir. Belgenin tamamı alınır; satışın 100 satırı ve tüm ödeme/iade geçmişi kapsanır, ilk liste sayfasıyla sınırlanmaz.

## API

`GET /api/v1/tenants/{tenantId}/sales/{saleId}/summary`

Müşteriye uygun JSON sözleşmesi: `businessName`, `number`, `operationDate`, `customerCode`, `customerName`, `preparedAtUtc`, özgün ve güncel mali toplamlar, `lines`, `payments`, `returns`, `refunds`. Bu sözleşmede maliyet veya iç hesap/kullanıcı bilgileri yoktur.

`GET /api/v1/tenants/{tenantId}/sales/{saleId}/summary/print`

Aynı verinin HTML yazdırma görünümünü döndürür. Yanıt `text/html`; sayfa yalnızca yerel CSS ve JavaScript dosyalarını kullanır. İki uç nokta da oturum cookie’siyle çalışır; veri değiştirmeyen GET olduğundan CSRF veya işlem anahtarı gerekmez. Bulunamayan/başka işletmenin satışı 404, yetersiz yetki 403, oturumsuz erişim 401 döndürür.

`GET /api/v1/tenants/{tenantId}/sales/{saleId}/summary/file/{format}`

`format` olarak `png` veya `pdf` kabul edilir; dosya indirme yanıtı döner. Dosya oluşturma Playwright/Chromium kullanır. Tarayıcı kurulumu ve paylaşım tablosunun migration bilgileri [paylaşım rehberinde](satis-paylasimi.md).

## Doğrulama

`python3 scripts/dev-db.py test --filter CustomerSaleSummaryTests`: satış anlık görüntüleri, güncel tahsilat/ürün iadesi/para iadesi ve geri ödenecek tutar, gizli alanların dışlanması, kayıtların değişmemesi, 100 satır + 120 tahsilat, tenant izolasyonu, JSON/HTML yetkileri, no-store ve HTML kodlama.

Chrome testi ödenmemiş, kısmi tahsil edilmiş, geri ödeme bekleyen ve kapanmış satışların masaüstü/telefon özetlerini doğrular. Yazdırma düğmesinin tarayıcı çağrısı denetlenir; fiziksel yazıcıya çıktı gönderilmez. Gerçek PDF dosyaları, 100 satırlık çok sayfalı belge, Türkçe karakterler ve dört ondalıklı fiyatlar kontrol edilir. Çalışan doğrudan yazdırma sayfasına erişemez. Geçici test veritabanı kullanılır; ekran görüntüleri ve PDF’ler `.local/ui-artifacts/satis-ozeti-*` altında oluşur.
