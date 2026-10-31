# Sepet taslağı ve sepet bekletme

İşletme sahibi **Satışlar → Yeni satış** ekranında kaydedilmemiş sepetini bu tarayıcıda saklayabilir. Taslak satış değildir; stok, cari, kasa/POS/banka hareketi oluşturmaz ve stok ayırmaz.

Blazor arayüzünde de `http://localhost:5289/ui/sales` → **Sepetler / Yeni satış** yoluyla kullanılabilir. Aynı `DraftStore` ve saklama alanı kullanılır. Blazor doğrulaması: `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --blazor-only`.

## Kullanım

- Ürün, müşteri veya açıklama girdikçe sepet otomatik saklanır. **Sepet adı** isteğe bağlıdır; örneğin Tezgâh 2 yazılabilir. Durum satırında kaydedildiği veya kaydedilemediği görünür.
- Pencereyi **X**, dışarı tıklama veya **Escape** ile kapatmak sepeti korur. Sayfayı yenileyip **Yeni satış** açıldığında bu sekmenin son sepeti geri gelir.
- **Beklet ve yeni satış**, mevcut sepeti bekletir ve boş satış açar. Birden fazla sepet bekletilebilir.
- **Satışlar → Sepetler → Sepeti aç** ile bekleyen ya da otomatik saklanmış sepet geri açılır. **Yeni boş satış** başka bir boş sepet açar; önceki saklanan sepet listede kalır.
- **Vazgeç**, açık sepeti siler. Listedeki **Sil** yalnız seçilen yerel taslağı siler; kesinleşmiş satışa dokunmaz.

Müşteri, satış şekli, işlem/vade tarihi, açıklama, ürün/miktar/fiyat/KDV, iskonto ve nedeni, tek tahsilat hesabı veya karma ödeme satırları saklanır. Tamamlanmamış `12,` gibi metinler de geri yüklenir; geçerli bir satışa dönüşene kadar normal alan kontrolleri sürer. Kamera görüntüsü veya henüz ürüne dönüşmemiş barkod araması taslak değildir.

## Güncel bilgi kontrolü

Sepet açılırken oturum ve işletme yetkisiyle güncel ürün/cari/hesap listeleri okunur. Taslağın işlem kimliğiyle önceden satış yapılmışsa yeniden sepet düzenlemek yerine mevcut satış açılır.

- Ürün adı, birim/tür, fiyat veya KDV bilgisi değişmişse uyarı çıkar. **Güncel kart fiyatlarını uygula**, tüm satırları güncel kart fiyatı/KDV'sine çevirir; elle yazılmış fiyatlar da değişir, iskonto bilgileri korunur. Alternatif olarak **Değişen bilgileri kontrol ettim; sepetteki fiyatlarla devam et** onaylanabilir.
- Arşivlenen/bulunamayan ürün veya müşteri değiştirilmeden satış kaydedilemez.
- Güncel stok, aynı ürünün bütün sepet satırları toplanarak kontrol edilir. Yetersizse miktar düzeltilir veya satır kaldırılır. Kesirli stok karşılaştırması dört ondalıklı tam sayı birimleriyle yapılır.
- Güncel hesap seçimi, hesap açılış tarihi, vade, iskonto ve karma ödeme toplamı kontrolleri uygulanır. Fiyat değişince daha önce yazılan ödeme tutarları otomatik değiştirilmez; kontrol edilir ve gerekirse **Kalanı bu satıra yaz** kullanılır.

Bu kontroller stok rezervasyonu değildir. Son doğrulama satışın mevcut PostgreSQL transaction’ında yapılır. İnternet yokken taslak okunabilir veri olarak tarayıcıda kalır; bu adım çevrimdışı kesinleşmiş satış oluşturmaz. Sepeti açma/satışı kaydetme için API bağlantısı gerekir.

## Güvenli tekrar ve sekmeler

Her sepetin sabit UUID'si satışın `Idempotency-Key` değeri olarak kullanılır. Aynı sepetin farklı sekmelerden gönderilmesi veya yanıtın kaybolması ikinci satış/tahsilat oluşturmaz. Başarılı satışta yerel taslak kapanır.

Yanıt belirsizse önceki **Satış sonucunu kontrol et → Kaydı kontrol et / tekrar dene** akışı önceliklidir. Ödeme içeriği değiştirilerek yeni bir satış denenmez. Sepet başka sekmede farklı içerikle zaten satılmışsa sunucudaki mevcut satış okunur ve gösterilir.

Yerel kayıtlar sürüm numarasıyla ve Web Locks ile güncellenir. Başka sekme sepeti değiştirirse eski sekmenin otomatik kaydı ve satış gönderimi durur; **Sepetler** listesinden güncel kayıt tekrar açılır. Eski sekme yeni verinin üzerine yazmaz. Silinmiş veya satılmış bir sepet eski yerel kopyayla kendiliğinden yeniden oluşturulmaz.

## Saklama kapsamı

Taslaklar **bu cihazdaki bu tarayıcı profilinde**, kullanıcı kimliği ve işletme kimliğiyle ayrılan anahtarlarda saklanır. Başka kullanıcı/işletme seçildiğinde onun kapsamı açılır. Oturumu kapatmak taslakları silmez; aynı kullanıcı geri döndüğünde ilgili işletmede listelenir. Başka cihaz/tarayıcıyla eşitleme bu adımın kapsamında değildir. Tarayıcı verisini temizlemek yerel taslakları da kaldırır.

İşletme/kullanıcı başına en fazla **20 sepet**, sepette **100 ürün**, **10 ödeme satırı** ve **200 KiB** içerik desteklenir. Güncel Web Locks destekli tarayıcı gerekir. Depolama dolu/kapalıysa hata görünür; mevcut taslakların üzerine sessizce yazılmaz ve yeni satış gönderimi başlatılmaz. Sekme içi yedek, anlık girişleri yenileme sırasında korur; hem kayıt hem yedek başarısızsa çıkışta tarayıcı uyarısı istenir.

## Kurulum ve doğrulama

Yeni veritabanı tablosu veya migration yoktur. Taslaklar `sale-drafts.js`, form yakalama/güncel kontrol `sale-draft-ui.js` üzerinden çalışır. Mevcut satış API'sinin çakışma yanıtına `sale_conflict` kodu eklenmiştir. Çalışan API'yi Rider'da Stop/Run yapıp tarayıcıyı yenileyin.

- `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --sale-drafts-only`: yenileme, yarım giriş, eski vade, iskonto/karma ödeme, bekletme, fiyat ve stok değişikliği, arşiv, iki sekme, kayıp yanıt, tekrar satış koruması, XSS, depolama hatası, kayıt sınırı ve kapsam ayrımı.
- `python3 scripts/dev-db.py test`: mevcut satış, tahsilat, iade, stok, rapor, kimlik ve işletme izolasyonu testleri.

Geçmiş satıştan **Bu satıştan yeni sepet** ile bağımsız taslak oluşturulabilir. Önceki sepet korunur; yeni sepet güncel kart/fiyat/stokla açılır ve eski ödeme/vade/iskontolar taşınmaz. [Ayrıntılar](son-fiyat-ve-tekrar-sepet.md).
