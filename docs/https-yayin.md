# HTTPS yayın hazırlığı ve gerçek telefon denemesi

Durum: Linux sunucuya kurulum dosyaları ve yerel release hazırlama aracı hazırdır. Alan adı/sunucu henüz seçilmedi; bu belge uygulamanın internete yayınlandığı anlamına gelmez. Gerçek telefonda WhatsApp/kamera denemesi yayın sonrasında yapılır. Mevcut yerel geliştirme ayarları değişmez.

## Yerel yayın paketi

```sh
python3 scripts/prepare-release.py
```

Araç `.local/releases/<UTC-zaman>/` altında framework-dependent Release derlemesi, mevcut migration'lardan üretilen iki idempotent PostgreSQL SQL dosyası, runtime yetkileri ve Caddy/systemd örnekleri oluşturur. Veritabanına bağlanmaz, migration uygulamaz, servis çalıştırmaz, DNS veya sertifika oluşturmaz. `READY` dosyası yalnız başarılı paket üretiminde yazılır; başarısız klasör yayına hazır sayılmaz. Aynı klasörü ezmez. Paket .NET 10 runtime ister; macOS'a özel `.local` ayarı, parola veya Data Protection anahtarı pakete kopyalanmaz. Playwright sürücülerinin Linux x64/arm64 dahil tüm platformları eklenir; platforma özel apphost üretilmez.

Paketi yerelde geçici PostgreSQL ile kontrol etmek için:

```sh
python3 scripts/check-release.py .local/releases/RELEASE
```

Bu kontrol geçici veritabanı oluşturup iki SQL turunu uygular, yayınlanmış DLL'yi yalnız `127.0.0.1:5297` üzerinde Production ortamında başlatır; proxy HTTPS, HSTS, sağlık, statik dosya ve Secure CSRF cookie kontrolü yapar. Kendi sürecini ve geçici veritabanını kaldırır; mevcut yerel uygulama verisini değiştirmez. Başarıda `CHECKED` oluşturur. Bu yerel kontrol gerçek Linux, sertifika ve fiziksel telefon doğrulamasının yerine geçmez.

## Hedef sunucu

Bu paket için seçilen başlangıç düzeni: Linux x64/arm64 sunucu, .NET 10 ASP.NET Core runtime, PostgreSQL 18 ve Caddy. Alan adı sunucunun doğru A/AAAA kayıtlarına yönlenmeli, dışarıdan 80/443 Caddy'ye ulaşmalıdır. API yalnız `127.0.0.1:5080` dinler; PostgreSQL internete açılmaz. Başka sağlayıcı, konteyner veya geçici telefon denemesi seçilecekse bu düzen ona göre uyarlanır.

Caddy alan adına göre sertifika alır/yeniler ve HTTPS'i API'ye aktarır. Uygulama `X-Forwarded-For/Proto` bilgisini yalnız açıkça tanımlı proxy IP'lerinden ve tek atlamayla kabul eder; forwarded Host kabul edilmez. Güvenilmeyen istemciden gelen başlıklar istemci IP'sini veya HTTPS durumunu değiştiremez. Forwarding varsayılan olarak kapalıdır. Production/Staging HTTPS yanıtları 30 günlük HSTS kullanır; tüm alt alanlara veya preload'a uygulanmaz. [Microsoft proxy ayarları](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0), [Caddy HTTPS](https://caddyserver.com/docs/quick-starts/https).

## Kurulum sırası

Aşağıdaki adımlar sunucu/alan adı belli olduktan sonra uygulanır. Mevcut sunucudaki Caddy/PostgreSQL ayarları incelenmeden üzerine yazılmaz.

1. Sunucuda `islek` sistem kullanıcısı/grubu, `/opt/islek/releases`, `/etc/islek` ve `/var/lib/islek` dizinleri hazırlanır. Paket benzersiz release dizinine kopyalanır; uygulama dosyaları servis kullanıcısı tarafından okunabilir olur.
2. PostgreSQL'de yönetim/migration hesabı ve `islek` veritabanı hazırlanır. Runtime için **islek_app** LOGIN hesabı oluşturulur; bu hesap superuser, tablo/veritabanı sahibi veya BYPASSRLS sahibi olmaz. Şifreler gerçek sunucuda belirlenir. Aşağıdaki SQL dosyaları yalnız yönetim hesabıyla, `psql -v ON_ERROR_STOP=1` kullanılarak sırayla uygulanır:
   - `database/01-identity.sql`
   - `database/02-islek.sql`
   - `database/03-grant-runtime.sql`
   Runtime rolü `03` uygulanmadan önce var olmalıdır. Migration bağlantısı API'ye verilmez. Yeni sunucuya geliştirme verileri kendiliğinden taşınmaz.
3. `deploy/islek.env.example` gerçek değerlerle `/etc/islek/islek.env` yapılır; root sahibi ve 0600 izinli tutulur. `AllowedHosts` gerçek DNS adı, `Sharing__PublicBaseUrl` tam HTTPS adresi olur. İkisindeki örnek `islek.example.com` değiştirilir. Npgsql parolası noktalı virgül gibi karakter içeriyorsa bağlantı dizesi Npgsql kurallarına göre ayrıca doğru alıntılanır; env dosyası ve bağlantı dizesi farklı kaçış katmanlarıdır.
4. Data Protection anahtarları `/var/lib/islek/data-protection` altında kalıcı tutulur ve `islek` kullanıcısı erişir. Kaybı oturumları/paylaşım token'larını etkiler. Anahtar dizini release klasörüne konmaz.
5. PNG/PDF için Playwright'ın paketle eşleşen Chromium'u kurulur. Sunucudaki yönetici, gerçek release yolunu kullanarak çalıştırır:

```sh
sudo env PLAYWRIGHT_BROWSERS_PATH=/opt/islek/browsers dotnet /opt/islek/releases/RELEASE/app/İşlek.Api.dll --install-browser
```

Bu açık komut yalnız Playwright Chromium ve Linux sistem bağımlılıklarını kurar; API/veritabanı açılmaz. Sunucu kurulumunda ağ ve paket yöneticisi erişimi gerekir. Tarayıcı dizini `islek` kullanıcısı tarafından okunabilir olmalıdır. Tarayıcı yalnız müşteri özetinden üretilen yerel HTML'i işler; dış kaynaklar ve JavaScript mevcut renderer'da kapalıdır. [Playwright tarayıcı kurulumu](https://playwright.dev/dotnet/docs/browsers).

6. `/opt/islek/current` yeni release'e yönlendirilir. `deploy/islek.service` uygun systemd dizinine kurulur; `/usr/bin/dotnet` ve yollar sunucuda doğrulanır. `daemon-reload` sonrası API başlatılır. `StateDirectory` kalıcı dizini oluşturur; Caddy başlamadan API sağlık yanıtı kontrol edilir.
7. `deploy/caddy.env.example` gerçek alan adıyla `/etc/islek/caddy.env` yapılır. `deploy/caddy-islek.conf` servis yapılandırmasına eklenir. `deploy/Caddyfile` içindeki global log filtresi mevcut global seçenekler bloğuna, paylaşım başlığı şablonu ve site bloğu ana yapılandırmaya eklenir. `log_skip` için Caddy 2.8 veya üzeri kullanılır. Caddy yapılandırması servis kullanıcısı ve aynı ortamla doğrulanır, ardından yeniden yüklenir. [Caddy log_skip](https://caddyserver.com/docs/caddyfile/directives/log_skip)

Örnek çevre dosyaları gerçek parolalarla depoya eklenmez. Kurulum komutları, hedef sunucu belli olduğunda somut yollarla hazırlanacaktır.

## Kontroller ve geri dönüş

- Alan adından `/health/ready` 200, HTTP → HTTPS yönlendirmesi, sertifika zinciri ve 443 bağlantısı doğrulanır. Doğru host ile gelen proxy isteklerinde HTTPS yönlendirme döngüsü olmamalıdır.
- Kayıt/giriş/çıkış, Secure cookie, CSRF, işletme seçimi ve başka işletmenin verilerine erişememe test edilir.
- Stoklu başlangıç ürünü → cari → satış → kısmi tahsilat → cari ekstre akışı örnek pilot verisiyle denenir.
- PNG/PDF oluşturulup indirilir; müşteri bağlantısı oluşturma/iptal ve gerçek HTTPS adresi doğrulanır. Sunucu restartından sonra anahtarların ve bağlantıların korunduğu görülür.
- Telefonda HTTPS adresini açıp kamera izni/barkod, **Hatırlatma → WhatsApp’ta aç**, **Görselle paylaş → Görseli hazırla → WhatsApp / paylaş** denenir. Gerçek gönderimde alıcı ve tutar kullanıcı tarafından kontrol edilir. Başka telefonda müşteri bağlantısı giriş yapmadan okunur; uygulamanın özel ekranları açılmaz.
- Güncellemeden önce veritabanı ve kalıcı anahtar dizini yedeklenir; geri yükleme denemesi ayrı veritabanına yapılır. Geri dönüşte uyumlu önceki uygulama release'i seçilir. Şema geri alma veya eski yedeğe dönme, yeni işlem kaybı değerlendirilmeden yapılmaz; idempotent SQL bir geri alma mekanizması değildir.

Caddy, PostgreSQL ve Linux/systemd kurulumu bu macOS çalışma alanında yapılmaz. Paket yerelde derlenebilir; gerçek sertifika, systemd servisi, Linux tarayıcı bağımlılıkları ve gerçek telefon sonuçları hedef ortamda doğrulanmalıdır. Docker daemon yerelde çalışmıyor; bu aşama Docker'a bağımlı değildir.
