# PostgreSQL veri temeli

## Kurulum ve günlük kullanım

Ge  rekenler: .NET 10 SDK, Python 3 ve PostgreSQL 18 araçları (`initdb`, `pg_ctl`, `psql`). Script PATH'i, ardından macOS `/Library/PostgreSQL/18/bin` klasörünü kullanır. Farklı kurulumda `ISLEK_PG_BIN` belirtilebilir. Docker gerekmez.

```sh
dotnet restore İşlek.slnx
dotnet tool restore
python3 scripts/dev-db.py start
python3 scripts/dev-db.py migrate
python3 scripts/dev-db.py test
python3 scripts/dev-db.py run-api
```

`start`, yalnızca bu projenin `.local/postgres` klasöründe ayrı bir küme oluşturur; mevcut PostgreSQL servislerini değiştirmez. Varsayılan adres `127.0.0.1:55432`, veritabanı `islek`. İlk kurulumdan önce `ISLEK_PG_PORT` ile port değiştirilebilir; sonrasında kayıtlı port kullanılır. Yalnızca loopback TCP dinlenir; parola doğrulaması SCRAM'dir.

```sh
python3 scripts/dev-db.py status
python3 scripts/dev-db.py stop
```

Yerel geliştirme verisi kalıcıdır. Script veri klasörünü silmez. `stop` bu kümeyi kapatır. Rastgele üretilen parolalar `.local/database.json` dosyasında, yalnızca dosya sahibinin okuyabileceği izinlerle saklanır. `.local/` Git dışında tutulur. Parolaları komut satırına veya repository'ye yazmayın.

## Bağlantı ve roller

| Rol | Kullanım |
| --- | --- |
| `islek_migrator` | Yalnızca bu yerel kümenin kurulumu, migration ve geçici test veritabanları; yerel küme yöneticisidir |
| `islek_app` | API bağlantısı; superuser/CREATEDB/CREATEROLE/BYPASSRLS yok; tablolarda gerekli DML, ortak kullanıcı kimliklerinde okuma ve kayıt sırasında kendi profilini ekleme |

`run-api` uygulama bağlantısını; `migrate` yönetim bağlantısını `ConnectionStrings__Islek` ortam değişkeniyle alt sürece aktarır. Bağlantı/parola ekrana yazılmaz. API bağlantı bilgisini uygulama ayarlarından da okuyabilir: `ConnectionStrings:Islek`. Development ortamında bağlantı tanımlı değilse API, solution kökündeki `.local/database.json` dosyasından yalnızca `islek_app` hesabını yükler. Böylece Rider’ın doğrudan `http`/`https` Run/Debug profilleri de çalışır. Açıkça verilen bağlantı önceliklidir; Production/Staging bu yerel dosyayı kullanmaz. Varsayılan parola veya üretim bağlantısı kodda tutulmaz.

Üretimde ayrı bir migration rolü ve ayrı kısıtlı uygulama rolü kullanılmalıdır; yerel yönetici rolü üretim rol şablonu değildir. Runtime rolü tablo sahibi olmamalı, RLS politikası/şema değiştirememeli ve BYPASSRLS taşımamalıdır. [Rol yetkileri](../scripts/grant-runtime.sql) yerel `islek_app` rolü içindir; farklı ortamda rol adı uyarlanır.

API açılışta migration uygulamaz. Dağıtımda migration ayrı adımdır. Veri bağlamı havuzlanmaz; Npgsql bağlantı havuzu kullanılabilir.

## Şema

İş tabloları `islek`, Identity tabloları `identity` şemasındadır. İş migration geçmişi `public."__EFMigrationsHistory"`, kimlik migration geçmişi `identity."__IdentityMigrationsHistory"` tablosundadır. Script önce Identity, sonra iş migration’larını uygular; iki ayrı DbContext kullanılır.

| Tablo | Alan ve kurallar |
| --- | --- |
| `tenants` | UUID, işletme adı, UTC zamanlar ve `xmin` |
| `users` | İşletmeler arasında ortak UUID ve görünen ad; parola, telefon veya giriş sağlayıcısı içermez |
| `memberships` | İşletme + kullanıcı, Owner/Employee rolü ve aktiflik; işletme/kullanıcı çifti benzersiz, iki tarafa FK |
| `products` | İşletme, SKU, ad, isteğe bağlı barkod, birim, Stock/Service, satış fiyatı ve KDV giriş türü |
| `parties` | İşletme, cari kodu, ad, müşteri/tedarikçi rolleri; en az bir rol zorunlu |

İşletmeye bağlı kartların anahtarı `(tenant_id, id)` çiftidir. Sonraki hareket/satış tabloları da ürün/cari ilişkisini `(tenant_id, product_id/party_id)` bileşik FK ile kurmalıdır. Böylece farklı işletmelerin kartlarını yanlışlıkla birbirine bağlamak engellenir.

SKU ve cari kodu uygulamada kırpılıp büyük harfe çevrilir; işletme içinde benzersizdir. Barkod kırpılır; boş barkod `NULL` olur. Barkodun işletme içi kısmi benzersiz indeksi vardır; birden fazla barkodsuz ürün mümkündür. Türkçe arama/benzerlik indeksi sonraki katalog akışında ele alınacak.

Fiyat `numeric(18,4)`, vergi oranı `numeric(5,2)`; negatif fiyat ve 0–100 dışı vergi oranı veritabanında reddedilir. İlk kapsam TRY'dir. Domain, fiyat/vergi hassasiyetini kontrol ederek sessiz yuvarlamayı engeller. Kartta stok miktarı, maliyet veya cari bakiye tutulmaz; stok ve tedarikçi borcu mal girişi hareketlerinden hesaplanır.

Her kartın oluşturma/güncelleme zamanı UTC tutulur. EF `SaveChanges` oluşturma zamanını korur, güncelleme zamanını yazar. SQL ile yönetim değişikliklerinde zamanları ayrıca yönetmek gerekir. `xmin` güncelleme/silmede optimistic concurrency sağlar; sonraki HTTP sözleşmeleri sürüm bilgisini taşımalıdır. Eski ekranın güncellemesi sessizce son kaydın üstüne yazılmamalıdır. [Npgsql concurrency belgesi](https://www.npgsql.org/efcore/modeling/concurrency.html).

## İşletme izolasyonu

1. Cookie ile doğrulanmış kullanıcı kimliği `IUserContext` üzerinden alınır. İşletme adresindeki UUID aktif üyelik kontrolünden geçer; yalnızca başarılı kontrolden sonra `VerifiedTenantContext` dolar. `ITenantContext` ve kullanıcı kimliği DbContext oluşturulurken sabitlenir. Header/body içindeki işletme veya rol bilgisine güvenilmez.
2. EF global filtreleri tüm kartları mevcut işletmeyle sınırlar. Ortak kullanıcı tablosunda yalnızca bu işletmenin üyeleri görünür. İşletme yokken sorgu boş döner.
3. Senkron ve asenkron `SaveChanges`, farklı işletmeye veya bağlamsız yazmayı reddeder. Ortak kullanıcı profilinin değiştirilmesi ayrı kimlik akışına ayrılmıştır.
4. Bağlantı havuzdan her açıldığında interceptor `islek.tenant_id` ve `islek.user_id` oturum değerlerini ayarlar; boş bağlamda boşaltır. Bağlamlar/işletmeler arasında açık bağlantı paylaşılmaz.
5. PostgreSQL `ENABLE/FORCE ROW LEVEL SECURITY`, iş satırının işletmesini bu değere göre denetler. Kullanıcı ayrıca kendi üyeliklerini ve aktif üyelik sahibi olduğu işletmelerin adlarını görebilir; bu, işletme seçim ekranına ayrılmıştır. Ortak kullanıcı profilinde kendi kaydı veya mevcut işletmenin üyeleri görünür. EF filtreleri kapatılsa veya ham SQL kullanılsa da kısıtlı rol işletme sınırını aşamaz.

RLS uygulamanın doğrulanmış işletme bağlamına güvenmesini tamamlar; kimlik doğrulama ve rol/yetki kontrolünün yerine geçmez. Uygulama rolü oturum değerini ayarlayabildiğinden SQL injection veya ele geçirilmiş veritabanı parolasına karşı ayrı bir kimlik sınırı sayılmaz. Parametreli sorgular ve güvenilir üyelik çözümlemesi zorunludur. Superuser/BYPASSRLS rolleri RLS'yi atlar; gerçek izolasyon testleri bu yüzden yöneticiyle değil kısıtlı uygulama rolüyle yapılır. [PostgreSQL satır güvenliği belgesi](https://www.postgresql.org/docs/18/ddl-rowsecurity.html), [EF filtreleri](https://learn.microsoft.com/en-us/ef/core/querying/filters).

`identity.users` ASP.NET Core Identity giriş kaydıdır; `islek.users` ortak görünen profilidir. Kayıt sırasında ikisi aynı transaction içinde oluşturulur. Profil INSERT politikası yalnızca sunucunun ürettiği yeni kullanıcı kimliğine izin verir; kullanıcı profili UPDATE/DELETE izni açılmadı. İşletme sahibi kart ve üyelik yönetir; çalışan kart okuyabilir. Bu başlangıç rol modeli, ilerideki maliyet/iskonto/iade yetkilerinden ayrıdır. Akışlar [kimlik/üyelik rehberinde](kimlik-ve-uyelik.md).

## Migration ve test

İş migration’ları `InitialFoundation`, `ConnectIdentityMemberships`, `AddGoodsReceipts` , `AddSales`, `AddSalePayments`, `AddSaleReturns`, `AddSaleRefunds` ve `AddSupplierPayments`; Identity migration’ı `InitialIdentity` şeklindedir. İlk migration tabloları, kısıtları, indeksleri ve tenant RLS’yi; ikinci iş migration’ı kullanıcının kendi üyeliklerini okuma ve profil kaydı politikalarını kurar. Snapshot EF modeli içindir; RLS SQL'i migration'da açıkça yer alır. Rollerin oluşturulması ve GRANT adımı ortama ait olduğundan migration dışında tutulur.

```sh
python3 scripts/dev-db.py migrate
python3 scripts/dev-db.py check-model
python3 scripts/dev-db.py test
```

Yeni migration oluşturmak için yönetim bağlantısını `ConnectionStrings__Islek` ortam değişkeniyle güvenli biçimde sağlayıp:

```sh
dotnet ef migrations add DegisiklikAdi --project Islek.Infrastructure --context IslekDbContext
# Identity modeli değiştiğinde:
dotnet ef migrations add KimlikDegisikligi --project Islek.Infrastructure --context IslekIdentityDbContext --output-dir Identity/Migrations
```

Design-time factory aynı PostgreSQL modelini kullanır, bağlantı yoksa açıklayıcı hata verir. [EF design-time belgesi](https://learn.microsoft.com/en-us/ef/core/cli/dbcontext-creation).

Normal `dotnet test` iş kuralları ve bağlamsız/yabancı işletme yazma korumasını çalıştırır. `ISLEK_TEST_ADMIN_CONNECTION` ve `ISLEK_TEST_APP_CONNECTION` tanımlı değilse PostgreSQL testleri gerekçesiyle atlanır. `dev-db.py test` bu değişkenleri yerel ayarlardan doldurur; tüm testleri çalıştırır.

Entegrasyon testleri her çalışmada `islek_test_<uuid>` adlı ayrı veritabanı oluşturur, migration uygular ve sonunda yalnızca bu veritabanını kaldırır. Geliştirme `islek` verisine dokunmaz. Yönetim test bağlantısının veritabanı oluşturma/silme yetkisi gerekir; bu değişkenler yalnızca test sunucusuna yöneltilmelidir.

HTTP kontrolleri ayrıca kayıt/giriş/çıkış, HTTPS cookie, CSRF, hesap kilidi, hız sınırı, üyelik/rol ve üyelik iptalini kapsar. Veritabanı kontrolleri: EF ve RLS izolasyonu, bağlamsız okuma, ham SQL ile işletme dışına yazma/silme, havuz bağlantısının yeniden kullanımı, benzersiz barkod/SKU, barkodsuz ürünler, FK/check kısıtları, atomik kayıt, `xmin` çakışması ve migration rollback/yeniden kurulum.

## Sağlık uç noktaları

- `/health/live`: süreç ayakta mı; veritabanı yokken de 200.
- `/health/ready`: bağlantı, kısıtlı runtime rolü ve uygulanmamış migration kontrolü; eksik/yanlış bağlantıda veya yükseltilmiş yetkili rolde 503.

Yanıtta bağlantı bilgisi veya hata ayrıntısı yayınlanmaz. `run-api` sonrasında varsayılan adres `http://localhost:5289` olur. Veritabanı bağlantısı olmadan canlılık kontrolü çalışır, readiness sağlıksız kalır. Giriş ve işletme işlemleri veritabanı gerektirir; hesaplama uç noktası da oturumla korunur.

## Mal girişi tabloları

`AddGoodsReceipts` migration’ı `goods_receipts`, `goods_receipt_lines`, `stock_movements`, `party_movements`, `receipt_outbox` tablolarını ekler. Tamamı işletme filtresi ve zorunlu RLS kullanır. Uygulama rolünde yalnızca SELECT/INSERT yetkisi vardır; EF yazma koruması da kesinleşmiş kaydın güncelleme/silinmesini reddeder. FK’ler işletmeyi, satırdaki ürünü ve belgedeki tedarikçiyi birlikte doğrular. Oluşturan kullanıcı aynı işletmenin üyeliğine bağlıdır.

Stok ve borç ürün/cari kartına yazılmaz; hareketlerden hesaplanır. Kayıt işlemi, UUID tekrar kontrolü, işletme/yıl sıra numarası, belge/satırlar, iki hareket türü ve outbox olayı tek transaction içinde çalışır. Aynı işletmenin mal girişleri transaction ömürlü advisory lock ile sıralanır. [PostgreSQL kilit belgesi](https://www.postgresql.org/docs/current/explicit-locking.html#ADVISORY-LOCKS). Kurallar ve sonraki kapsam [mal girişi rehberinde](mal-girisi.md).

## Satış tabloları

`AddSales` migration’ı `sales`, `sale_lines`, `sale_outbox` tablolarını RLS ile ekler. Uygulama rolü SELECT/INSERT ile sınırlıdır. Mevcut hareket tablolarına alternatif satış FK’leri eklenir: stok hareketi tam olarak bir mal girişi satırına veya satış satırına, cari hareketi tam olarak bir mal girişine veya satışa bağlıdır. FK’ler işletme/ürün/müşteri eşleşmesini kapsar. Kaynak, miktar ve tutar işaretleri check kısıtlarıyla korunur; mevcut mal girişleri korunur.

Alış ve satış aynı işletmenin ortak transaction advisory lock’unu kullanır. Satış mevcut miktar/değeri kilit altında okuyup stok çıkışını, müşteri borcunu ve outbox olayını atomik kaydeder. Tamamen tükenen stokta değer sıfırlanır. Maliyet ve kayıt sırası ayrıntıları [satış rehberinde](satis.md).

## Satış tahsilatları

`AddSalePayments` migration’ı `sale_payments` ve `payment_outbox` tablolarını RLS ile ekler. Uygulama rolü SELECT/INSERT ile sınırlıdır. Tahsilatın işletme/satış/müşteri bileşik FK’si ve kullanıcı üyeliği FK’si bulunur. Cari hareketinin üçüncü kaynağı `payment_id` olur; mal girişi/satış/tahsilattan tam olarak biri seçilir. Tahsilat hareketi negatiftir. Önceki hareketler korunur.

Tahsilat aynı işletmenin transaction kilidi altında kalan borcu kontrol eder; ödeme, cari hareketi ve outbox tek işlemde yazılır. Stok hareketi oluşturmaz. `paidAmount` tahsilatlardan, müşteri borcu işaretli satış/tahsilat hareketlerinden türetilir; satış belgesi veya müşteri kartına değişken bakiye yazılmaz. Ayrıntılar [tahsilat rehberinde](tahsilat.md).

## Cari ekstre sorgusu

Ekstre mevcut `party_movements` kayıtlarını kaynak satış, tahsilat veya mal girişiyle işletme bileşik anahtarları üzerinden birleştirir. Kaynak belgenin işlem tarihi; hareketin UTC kayıt zamanı ve UUID’si sıralamayı belirler. Yeni tablo/bakiye alanı yazılmaz; migration gerekmez. EF filtreleri ve RLS tüm kaynaklarda uygulanır.

Tek yanıtın dönem başı/toplam/sayfa satırları RepeatableRead transaction içinde tutarlı okunur. Sayfalama limit/offset kullanır; dönem toplamları sayfa limitiyle kesilmez, önceki sayfaların hareket toplamı sayfa açılış bakiyesine eklenir. Farklı HTTP istekleri canlı veriyi yeniden okur; arada geçmiş tarihli yeni hareket eklenirse önceki sayfalar da değişebilir. Kullanım/sözleşme [cari ekstre rehberinde](cari-ekstre.md).

## Satış iadeleri

`AddSaleReturns`, `sale_returns`, `sale_return_lines` ve `return_outbox` tablolarını zorunlu RLS ile ekler. Runtime rolü SELECT/INSERT ile sınırlıdır. Hareketlerin yeni kaynakları `return_line_id` ve `return_id` olur; önceki kayıtlar korunur. Bileşik FK’ler satırı özgün satış/ürüne, belgeyi satış/müşteriye ve oluşturanı üyeliğe bağlar. Negatif cari hareketi ve pozitif stok hareketleri belge/outbox ile atomiktir. Satış/alış/tahsilatla aynı işletme kilidi kullanılır. [İade kuralları](satis-iadesi.md).

## Müşteriye para iadesi

`AddSaleRefunds`, `sale_refunds` ve `refund_outbox` tablolarını zorunlu RLS ile ekler. Runtime rolü yalnızca SELECT/INSERT yapabilir. Cari hareketinin beşinci kaynağı `refund_id` olur; geri ödeme tutarı pozitiftir. Bileşik FK’ler satış/müşteri/işletmeyi ve kullanıcı üyeliğini doğrular. Geri ödeme, cari hareketi ve outbox ortak işletme kilidi altında atomiktir. Stok değişmez; ödeme özeti tahsilat eksi geri ödeme üzerinden hesaplanır. [Para iadesi rehberi](para-iadesi.md).

## Tedarikçi ödemeleri

`AddSupplierPayments`, `supplier_payments` ve `supplier_payment_outbox` tablolarını zorunlu RLS ile ekler. Runtime rolü SELECT/INSERT ile sınırlıdır. Cari hareketinin altıncı kaynağı `supplier_payment_id` olur; ödeme pozitiftir. İşletme/mal girişi/tedarikçi ve kullanıcı üyeliği bileşik FK’lerle doğrulanır. Ödeme/cari/outbox ortak işletme kilidiyle atomiktir. Stok değişmez; kalan borç mal girişi toplamı eksi bağlı ödemelerden hesaplanır. [Tedarikçi ödemesi rehberi](tedarikci-odemesi.md).

## Stok hareketleri sorgusu

Yeni migration gerektirmez. Mevcut `stock_movements`, mal girişi/satış/iade satır ve başlıkları işletme bileşik anahtarlarıyla birleştirilir. Maliyet/fiyatlar projeksiyona alınmaz. İşlem tarihi, kayıt zamanı ve hareket UUID’si sıralamayı belirler; sayfa devri ve dönem/güncel stok tek Repeatable Read snapshot’ında hesaplanır. EF filtreleri ve RLS korunur. [Stok hareketleri rehberi](stok-hareketleri.md).

## Stok sayımları

`AddStockCounts`, `stock_counts`, `stock_count_outbox` ve `stock_movements.count_id` kaynağını ekler. Stok farkı pozitif/negatif/sıfır olabilir. Tablolar zorunlu RLS ve SELECT/INSERT runtime yetkisi kullanır. Belge/hareket/outbox ortak işletme kilidiyle atomiktir. Eski miktar ve append-only stok hareketi sayısı kilit altında doğrulanır; miktar geri dönse bile eski revizyon reddedilir. Mevcut ortalama maliyet, tam tükenmede artık tüketimi ve sıfır stokta açık başlangıç maliyeti uygulanır. [Sayım rehberi](stok-sayimi.md).

## Minimum stok

`AddMinimumStock`, `products.minimum_stock_quantity numeric(18,4) NULL` alanını ve stok türü/miktar check kısıtını ekler. Eski ürünler null başlar. Ürün RLS ve xmin korunur; runtime GRANT değişmez. Uyarılar aktif stok ürünleri ve mevcut hareket toplamları üzerinden, tüm ürünleri kapsayan Repeatable Read sorgusuyla hesaplanır; ayrı bildirim/stok alanı tutulmaz. [Kritik stok rehberi](kritik-stok.md).

`AddFinancialAccounts`: kasa/banka/POS kartları (`financial_accounts`), açılış hareketi (`account_movements`) ve olay kaydı (`account_outbox`). Üç tabloda FORCE RLS, SELECT/INSERT çalışma yetkisi ve işletme içeren FK vardır. Uygulama rolleri için `scripts/grant-runtime.sql` güncellendi. [Hesap kuralları](kasa-banka.md).

`AddAccountTransfers`: transfer belgesi/outbox ve hesap hareketlerindeki kaynak/hedef bağlantıları. FORCE RLS, bileşik hesap FK, kaynak/işaret kısıtı ve SELECT/INSERT yetkileri eklendi. [Transfer rehberi](hesap-transferi.md).

`AddPosCommissions`: transfer komisyon tutarı ve pozitif kesintiler için değiştirilemez `pos_commission_expenses` kaydı. Varsayılan sıfır eski transferleri korur; tutar/tarih FK, tekillik, FORCE RLS ve SELECT/INSERT yetkisi uygulanır. [Komisyon rehberi](pos-komisyonu.md).

`AddBusinessExpenses`: `business_expenses`, `expense_outbox` ve hesap hareketinde `expense_id`. FORCE RLS, SELECT/INSERT, kaynak/işaret kısıtı, tekil gider hareketi indeksi ve işletme/gider/hesap bileşik FK vardır. [Gider rehberi](isletme-giderleri.md).
