# Geçici HTTPS ile telefonda deneme

Bu seçenek alan adı/sunucu gerektirmeden bu bilgisayardaki İşlek uygulamasını geçici bir HTTPS adresinden açar. Cloudflare Quick Tunnel kullanılır. Uygulamanın giriş/işletme yetkileri korunur; mevcut yerel veritabanı ve kullanıcı hesapları kullanılır. Veritabanı portu internete açılmaz. HTTPS denemesi `127.0.0.1:5296` üzerinde ayrı API süreci kullanır; normal Rider API portu 5289 etkilenmez.

## Rider üzerinden

- Başlat: çalıştırma listesinden **İşlek Telefon Denemesi** seçip **Run** deyin. Hazır olduğunda konsoldaki `https://…trycloudflare.com` adresini telefondan açın.
- Kapat: **İşlek Telefon Denemesini Kapat** yapılandırmasını seçip **Run** deyin. Bu işlem yalnız telefon denemesinin API/tünel süreçlerini kapatır; normal Rider API'sini veya PostgreSQL'i durdurmaz.
- Aynı deneme zaten açıksa tekrar Run ikinci tünel açmaz; mevcut durumu gösterir. Önce kapatıp tekrar başlatarak yeni adres alınır.

İlk indirme bu makinede tamamlandı. Cloudflared, resmi Cloudflare GitHub release'inden proje içindeki `.local/tools` altına indirilir; arşiv SHA256 özeti resmi release metadata'sıyla doğrulanır. Sistem geneline/Homebrew kurulumu yapılmaz. İndirme ve tünel bağlantısı için internet gerekir.

## Terminal alternatifi

```sh
python3 scripts/phone-preview.py start
python3 scripts/phone-preview.py status
python3 scripts/phone-preview.py stop
```

`start` arka planda denemeyi başlatır; terminal komutu bittikten sonra deneme çalışmaya devam eder. `run` ön planda çalışır (Rider bu seçeneği kullanır). `stop`, kayıttaki PID'nin gerçekten bu scriptin `run` süreci olduğunu kontrol ederek yalnız ilgili sürece kapatma sinyali verir. Kendi API/tünel alt süreçleri temizlenir. Durum ve günlükler `.local/phone-preview/` altındadır: `state.json`, `preview.log`, `api.log`, `tunnel.log`. Başlatma/bağlantı hatasında bu günlükler incelenir. Hazır durumu ancak dış HTTPS `/health/ready` yanıtı başarılı olduğunda yazılır.

Cloudflare varsayılan bağlantı protokolü kullanılır; kullanıcıya ait named-tunnel kimlik bilgileri okunmaz. Var olan kullanıcı config dosyasının quick mode'u etkilememesi için gerektiğinde boş config yolu kullanılır.

## Telefonda deneme

1. Bilgisayar açık ve internete bağlı kalsın. Telefonda oluşturulan HTTPS adresini açın; aynı Wi-Fi zorunlu değildir.
2. Yereldeki mevcut e-posta/parolanızla giriş yapıp işletmenizi seçin. Telefonda farklı bir alan adında olduğunuz için yeniden giriş gerekir.
3. **Satışlar → Detay → Görsel / PDF paylaş → Görseli hazırla → WhatsApp / paylaş** yolundan WhatsApp'ı ve alıcıyı seçin. Dosya paylaşımı desteği cihaz/tarayıcıya bağlıdır; destek yoksa indirme alternatifi vardır.
4. **Satışlar → Vade takibi → Hatırlatma hazırla → WhatsApp’ta aç** ile metni kontrol edin. Cari telefonu kayıtlıysa ilgili sohbet, yoksa alıcı seçimi açılır. Gönderimi kendiniz tamamlayın.
5. İsterseniz güncel satış özeti bağlantısı ekleyip başka telefonda oturumsuz açın; uygulamanın özel ekranları giriş istemeye devam etmelidir.
6. Barkod için satış ekranında kamera iznini vererek deneyin. Fiziksel telefon/WhatsApp sonucu kullanıcı tarafından doğrulanır; tarayıcı emülasyonu gerçek gönderimi doğrulamaz.

## Geçici adresin ömrü

Adres yalnız tünel açıkken çalışır. Bilgisayarın kapanması, uyku/internet kesintisi veya tünelin durması erişimi kesebilir. Yeniden başlatıldığında adres değişir. Daha önce WhatsApp'tan gönderilmiş eski adresler bu nedenle kalıcı müşteri bağlantısı olarak kullanılmamalıdır; yeni adres üzerinden yeniden paylaşılır. Bu deneme kalıcı yayın değildir.

Uygulama Production ortamında, yalnız yerel tünel sürecini güvenilir proxy kabul ederek çalışır. Auth/CSRF cookie'leri Secure'dür; müşteri bağlantılarının yayın adresi yalnız bu sürecin ortamında geçici HTTPS adresine ayarlanır. Yerel/kalıcı ayar dosyaları değiştirilmez; mevcut Data Protection anahtar dizini kullanılır.

## Doğrulama

Gerçek tünelden sağlık yanıtı, giriş ekranı, tarayıcı `isSecureContext`, HSTS ve Secure/HttpOnly CSRF cookie kontrolü yapılır. Bu kontrol mevcut hesapla giriş yapmaz, iş verisi oluşturmaz veya WhatsApp'a mesaj göndermez. Fiziksel telefon paylaşımı yukarıdaki adımlarla ayrıca denenir. Ekran görüntüsü `.local/ui-artifacts/telefon-https-giris.png` altındadır.

Kaynak: [Cloudflare Quick Tunnels](https://developers.cloudflare.com/tunnel/get-started/quick-tunnels/), [resmi indirmeler](https://developers.cloudflare.com/tunnel/downloads/).
