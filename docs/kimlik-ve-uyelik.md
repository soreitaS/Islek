# Kimlik doğrulama ve işletme üyeliği

Blazor’da işletme sahibi **Ekip** ekranından kayıtlı kullanıcı koduyla üye ekleyebilir, erişimi kaldırıp salt okunur olarak yeniden açabilir ve kasiyer izinlerini düzenleyebilir. Kullanıcı kodu işletme seçicisindeki **Hesabım** veya **Ekip → Kullanıcı kodum** üzerinden kopyalanabilir.

İlk pilot e-posta/parola ile ASP.NET Core Identity kullanır. API, HttpOnly oturum cookie’si verir; parola veya bearer token istemci depolamasına yazılmaz. Giriş ve işletme ekranları aynı .NET uygulamasından `http://localhost:5289` adresinde açılır; [arayüz rehberine](arayuz.md) bakın. Aynı origin web istemcisi hedeflenir; mobil/haricî istemci token akışı bu teslimata dahil değildir.

## Çalıştırma

```sh
dotnet restore İşlek.slnx
python3 scripts/dev-db.py start
python3 scripts/dev-db.py migrate
python3 scripts/dev-db.py run-api
```

Script uygulamayı kısıtlı `islek_app` rolüyle başlatır. Identity ve iş tabloları için ayrı migration geçmişi vardır. API açılışında migration uygulanmaz. Data Protection anahtarları yerelde `.local/data-protection` altında kalır ve Git’e girmez. Aynı anahtarlarla API yeniden başladığında geçerli cookie’ler okunabilir.

Örnek istekler [İşlek.Api.http](../İşlek.Api/İşlek.Api.http) dosyasındadır. Rider HTTP Client cookie’leri istekler arasında korur. Örnek e-posta/parola alanları düzenlenmelidir.

## İlk kullanıcıdan satış hazırlığına

1. `GET /api/v1/auth/csrf` çağırın. Yanıttaki `requestToken`, sonraki veri değiştiren isteklerin `X-CSRF-TOKEN` başlığına gider; cookie’ler de korunur.
2. `POST /api/v1/auth/register` ile `email`, `password`, `displayName` gönderin. Başarılı yanıt 201 ve `userId` döndürür; otomatik giriş yapmaz.
3. `POST /api/v1/auth/login` ile e-posta/parola gönderin. Başarı 204 ve `Islek.Auth` cookie’sidir.
4. Girişten sonra CSRF token’ını yeniden alın; token kullanıcı kimliğine bağlıdır. Çıkıştan sonra da yenilenmelidir.
5. `POST /api/v1/tenants` ile `{ "name": "İşletmem" }` gönderin. Sunucu UUID üretir; işletme ve Owner üyeliği tek transaction içinde oluşur.
6. `GET /api/v1/tenants` yalnızca kullanıcının aktif üyeliklerini verir. İşletme seçimi istek adresindeki `tenantId` ile yapılır; sunucu her istekte aktif üyeliği doğrular.
7. İşletme sahibi `/api/v1/tenants/{tenantId}/products` ve `/parties` üzerinden kart oluşturabilir. Aktif çalışanlar kartları okuyabilir.

Tarayıcı istemcisi cookie’leri gönderir; tüm POST/PUT/PATCH/DELETE istekleri CSRF token’ı taşır. GET istekleri veri değiştirmez. CSRF kontrolü kayıt, giriş ve çıkışta da uygulanır. [ASP.NET antiforgery belgesi](https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery?view=aspnetcore-10.0).

## Uç noktalar

| Yol | İstek | Yetki / sonuç |
| --- | --- | --- |
| `/api/v1/auth/csrf` | GET | Herkese açık; CSRF token’ı |
| `/api/v1/auth/register` | POST | Kayıt; CSRF ve hız sınırı |
| `/api/v1/auth/login` | POST | Giriş; CSRF, hesap kilidi ve hız sınırı |
| `/api/v1/auth/me` | GET | Giriş; kullanıcı UUID/e-posta/görünen ad |
| `/api/v1/auth/logout` | POST | Giriş + CSRF; kullanıcının tüm oturumlarını geçersiz kılar |
| `/api/v1/tenants` | GET / POST | Giriş; kendi işletmelerini listeleme / işletme açma |
| `/api/v1/tenants/{tenantId}/memberships` | GET / POST | Owner; üye listesi / kayıtlı kullanıcıyı çalışan ekleme |
| `/api/v1/tenants/{tenantId}/memberships/{membershipId}` | DELETE | Owner; çalışan üyeliğini pasifleştirme |
| `/api/v1/tenants/{tenantId}/products` | GET / POST | Aktif üye okur; Owner oluşturur |
| `/api/v1/tenants/{tenantId}/products/{id}` | GET | Aktif üye |
| `/api/v1/tenants/{tenantId}/parties` | GET / POST | Aktif üye okur; Owner oluşturur |
| `/api/v1/tenants/{tenantId}/parties/{id}` | GET | Aktif üye |
| `/api/v1/tenants/{tenantId}/goods-receipts` | GET / POST | Owner; alış maliyetleri içerir; POST ayrıca Idempotency-Key ister |
| `/api/v1/tenants/{tenantId}/goods-receipts/{id}` | GET | Owner; mal girişi detayı |
| `/api/v1/tenants/{tenantId}/goods-receipts/supplier-balances` | GET | Owner; hareketlerden tedarikçi borcu |
| `/api/v1/tenants/{tenantId}/sales` | GET / POST | Owner veya izinli Cashier; POST ayrıca Idempotency-Key ister |
| `/api/v1/tenants/{tenantId}/sales/{id}` | GET | Owner veya kendi satışında Cashier; maliyet içermez |
| `/api/v1/tenants/{tenantId}/sales/customer-balances` | GET | Owner; satış ve müşteri devrinden kalan bakiye |
| `/api/v1/tenants/{tenantId}/sales/{saleId}/payments` | GET / POST | Owner veya kendi satışında Cashier; yazma için tahsilat izni; POST CSRF ve Idempotency-Key ister |
| `/api/v1/tenants/{tenantId}/sales/{saleId}/payments/{id}` | GET | Owner veya kendi satışında Cashier; tek tahsilat |
| `/api/v1/tenants/{tenantId}/sales/{saleId}/returns` | GET / POST | Owner veya kendi satışında Cashier; yazma için ürün iadesi izni; POST CSRF ve Idempotency-Key ister |
| `/api/v1/tenants/{tenantId}/sales/{saleId}/returns/{id}` | GET | Owner veya kendi satışında Cashier; tek iade |
| `/api/v1/tenants/{tenantId}/sales/{saleId}/refunds` | GET / POST | Owner veya kendi satışında Cashier; yazma için para iadesi izni; POST CSRF ve Idempotency-Key ister |
| `/api/v1/tenants/{tenantId}/sales/{saleId}/refunds/{id}` | GET | Owner veya kendi satışında Cashier; tek geri ödeme |
| `/api/v1/tenants/{tenantId}/parties/{id}/statement` | GET | Owner; tarih filtreli ve sayfalı cari ekstre |
| `/api/v1/sales/calculations/line` | POST | Giriş + CSRF; yalnızca hesaplar, kayıt oluşturmaz |

Kart listelerinde `limit` 1–100 arasındadır, varsayılan 50; SKU/cari koduna göre ilk kayıtlar döner. Tam sayfalama ve arama sonraki katalog ekranıyla genişletilecektir.

## Çalışan ekleme ve çıkarma

Çalışan önce kendi hesabını açar. `/auth/me` üzerinden aldığı `userId` bilgisini işletme sahibiyle paylaşır. Sahip aşağıdaki isteği gönderir:

```json
{ "userId": "çalışanın-kullanıcı-uuid-değeri" }
```

Bu işlem e-posta/SMS göndermez ve e-posta sahipliği üzerinden otomatik eşleştirme yapmaz. Yalnızca mevcut hesabı işletmeye bağlar; eklenen rol Employee’dır. İstemci `role` veya `tenantId` ekleyerek yetki atayamaz; sözleşme dışı alanlar 400 döndürür.

Aktif üyeliği yeniden ekleme 409 döner. Pasif çalışan yeniden eklendiğinde aynı üyelik etkinleşir. Üyelik pasifleştirildiği anda sonraki işletme isteği 403 döner; cookie’nin süresinin dolması beklenmez. Owner bu akıştan çıkarılamaz; sahiplik devri ayrı özellik olacaktır. Başka işletmede Owner olmak, çalışan olunan işletmede yönetim yetkisi vermez.

## Oturum ve veri güvenilirliği

- Parolalar ASP.NET Identity tarafından hash’lenir. En az 12 karakter, büyük/küçük harf ve rakam gerekir. Kayıt e-postaları büyük/küçük harfe duyarsız benzersizdir.
- Beş hatalı parola denemesi hesabı 15 dakika kilitler. Giriş yanıtı, bilinmeyen/kilitli hesap için ayrıntı ayırmaz. Kayıt ve giriş, uygulama örneği başına IP bazında ortak dakikalık 10 istek sınırı kullanır. [Identity ayarları](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity-configuration?view=aspnetcore-10.0).
- Cookie HttpOnly ve SameSite=Lax’tır. Development dışında Secure zorunludur. Yapılandırılmış ticket süresi 8 saattir; Identity security stamp doğrulaması her istekte yapılır. Bu doğrulama cookie yenileyebilir; 8 saat sabit mutlak oturum sınırı olarak değerlendirilmemelidir.
- Çıkış security stamp’i değiştirir ve cookie’yi siler; diğer oturumlar bir sonraki istekte reddedilir. Oturum başına ayrı cihaz yönetimi henüz yoktur.
- Cookie yalnızca kullanıcı kimliğini doğrular. İşletme ve rol, her işletme isteğinde aktif üyelikten yeniden okunur. İstemciden gelen işletme UUID’si üyelik doğrulanmadan veri bağlamına aktarılmaz.
- İşletme seçilmeden önce RLS yalnızca oturum sahibinin üyeliklerini ve aktif olduğu işletmelerin adlarını açar. Ürün/cari RLS sınırı korunur. Oturum kullanıcı/işletme değerleri havuz bağlantısının her açılışında yeniden ayarlanır.
- Identity kaydı ve ortak `islek.users` profili aynı veritabanı transaction’ında oluşturulur. Profil yazımı başarısız olursa giriş hesabı da geri alınır. İşletme ve ilk Owner üyeliği de birlikte yazılır. API yönetici bağlantısı veya SECURITY DEFINER fonksiyon kullanmaz.

## Yanıtlar ve kalan işler

401 giriş yok/geçersiz oturum, 403 aktif üyelik veya rol yok, 400 doğrulama/CSRF/sözleşme dışı alan, 404 mevcut işletmede bulunmayan kart/üye, 409 mükerrer kayıt veya eşzamanlı değişiklik, 429 hız sınırıdır. Veritabanı hata/bağlantı ayrıntıları yanıt gövdesine taşınmaz. Başka işletmenin kart kimliğini kendi işletme adresinde aramak 404 döner.

Henüz e-posta doğrulama, şifre sıfırlama, OTP, MFA, davet gönderimi, sahiplik devri ve ayrıntılı maliyet/iskonto/iade yetkileri yoktur. Üretim kurulumu HTTPS, kalıcı ve korunan Data Protection anahtarları ve dağıtım topolojisine uygun güvenilir proxy/IP sınırı gerektirir; bu teslimatta yayınlama yapılmadı. Bu konular pilotun dış kullanıma açılması planlanırken tamamlanacaktır.

## Doğrulama

```sh
python3 scripts/dev-db.py test
python3 scripts/dev-db.py test --filter Authentication --verbose
python3 scripts/dev-db.py check-model
```

HTTP testleri gerçek PostgreSQL ve kısıtlı uygulama rolüyle, geçici veritabanlarında çalışır. Girişsiz/işletme dışı erişim, CSRF, HTTPS cookie, hesap kilidi, hız sınırı, çoklu işletmede farklı roller, üyelik iptali/yeniden etkinleştirme, çıkışta diğer oturumların iptali ve kayıt rollback’i kapsanır. Testlerde kimlik doğrulama taklit edilmez.

Tedarikçi ödeme uçları: `GET/POST /api/v1/tenants/{tenantId}/goods-receipts/{receiptId}/payments` ve `GET .../payments/{id}` yalnızca Owner üyeliğine açıktır. POST güncel CSRF ve Idempotency-Key gerektirir.

`GET /api/v1/tenants/{tenantId}/products/{id}/stock-movements` belge/cari ayrıntıları içerdiğinden yalnızca Owner üyeliğine açıktır. Çalışan ürün kartındaki `stockQuantity` alanını okumaya devam edebilir. Stok hareketi yanıtı maliyet veya fiyat taşımaz.

Stok sayımı: `GET .../products/{productId}/stock-counts/state`, `GET .../stock-counts/{id}` ve `POST .../stock-counts` yalnızca Owner içindir. POST CSRF ve Idempotency-Key gerektirir. Kullanıcı kimliği/adı sunucudaki oturum ve profilden alınır; istemciden kabul edilmez. Çalışan güncel stok miktarını okumaya devam edebilir.

`GET /api/v1/tenants/{tenantId}/products/stock-alerts` tüm aktif üyeliklere açıktır; yalnız stok/ürün bilgisi içerir. `PUT .../products/{id}/stock-threshold` Owner ve CSRF gerektirir; gövdedeki güncel `version` ile eski ekranın ayarı ezmesi önlenir.

## Kasiyer rolü

`Employee` varsayılan salt okunur roldür. İşletme sahibi Ekip ekranından `Cashier` rolü verebilir. Satış, tahsilat, iade ve iskonto/fiyat sınırları ile güncel API erişim matrisi [kasiyer rehberindedir](kasiyer-yetkileri.md). Kasiyer yalnız kendi satışlarını ve onların ödeme/iade geçmişini okur; POST işlemleri ayrıca ilgili izni gerektirir. Raporlar, mal girişleri, toplam cari borçlar, hesap bakiyeleri ve üyelik yönetimi Owner yetkili kalır.

Cari devir uçları: `GET/POST /api/v1/tenants/{tenantId}/parties/{partyId}/opening-balances` yalnız Owner üyeliğine açıktır. POST, CSRF ve Idempotency-Key gerektirir. Kullanım ve düzeltme kuralları: [cari devir bakiyesi](cari-devir-bakiyesi.md).
