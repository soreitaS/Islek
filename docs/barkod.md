# Satışta barkodla ürün bulma

İşletme sahibi ve satış yetkili kasiyer **Satışlar → Yeni satış** ekranındaki **Barkod** alanını kullanır. Önce ürün kartına barkod girilmiş olmalıdır: yeni ürün için **Ürünler → Ürün ekle → Barkod**, mevcut ürün için **Ürünler → Detay → Barkod düzenle** kullanılır. CSV ürün aktarımındaki `Barkod` sütunu da yeni kartlara barkod tanımlar. Barkod isteğe bağlıdır; tanımlanmamış kartlar normal ürün listesinden seçilebilir.

Mevcut barkod düzenlenebilir veya alan boş bırakılarak kaldırılabilir. Aynı işletmede başka ürüne ait barkod reddedilir. Kart başka oturumda değişmişse güncel kart yeniden açılır; önceki değerle değişikliğin üzerine yazılmaz. Barkod değişikliği stok/cari hareketi oluşturmaz ve geçmiş satışın kayıtlarını değiştirmez.

Blazor arayüzünde de `http://localhost:5289/sales` → **Yeni satış → Barkod / Kamerayla okut** üzerinden kullanılabilir. Ortak API ve yerel kamera modülü kullanılır. Blazor testi: `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --blazor-only`.

## Elle veya okuyucuyla

1. Satışın müşterisini seçin.
2. **Barkod** alanına tıklayın. Barkodu yazın veya klavye gibi çalışan USB/Bluetooth okuyucuyla okutun.
3. **Enter** tuşuna veya **Barkodla ekle** düğmesine basın. Okuyucuda Enter sonlandırıcısı ayarlanmalıdır.
4. Ürünü, miktarı ve fiyatını kontrol edin. **Satışı kaydet** ile satış tamamlanır.

Enter, barkod alanında yalnızca ürün arar; satış oluşturmaz. Eşleşme tam barkod metniyle yapılır. Başlangıç sıfırları, harf büyüklüğü ve özel karakterler korunur; ürün koduyla veya kısmi barkodla tahmin yapılmaz. Aynı barkod farklı işletmelerde kullanılabilir; her işletme kendi aktif kartını bulur. Pasif veya bulunamayan kartta durum mesajı gösterilir ve mevcut satırlar korunur.

İlk eklemede kartın güncel satış fiyatı, KDV oranı ve dahil/hariç tercihi sunucudan alınır. Hazır boş satır varsa kullanılır; yoksa yeni satır eklenir. Form açıldıktan sonra başka oturumda oluşturulmuş ürün de bulunabilir. Stoklu üründe mevcut miktar gösterilir; stok yeterliliği satış kaydı sırasında tekrar doğrulanır.

Aynı ürün formda tek satırdaysa tekrar okutma miktarı 1 artırır; o satırdaki fiyat, KDV veya kullanıcının yaptığı değişiklik korunur. Ürün farklı fiyatlarla birden fazla satıra eklenmişse hangi satırın artırılacağı tahmin edilmez; yeni satır eklenir. Hatalı miktar, miktar sınırı veya 100 satır sınırında durum mesajı gösterilir. Kullanıcı satırları normal form üzerinden düzenleyebilir.

Arama sürerken tekrar arama ve satış onayı bekler. Sunucu hatasında mevcut satırlar değişmez; barkod yeniden denenebilir. Form kapanır veya işletme/oturum değişirse geç gelen yanıt yeni satışa ürün ekleyemez. Sonucu belirsiz önceki satış için mevcut güvenli tekrar ekranı kullanılır; barkod ekleme o ekranda sunulmaz.

## Kamerayla

1. **Kamerayla okut** düğmesine basın ve tarayıcının kamera iznini verin.
2. Barkodun tamamını iyi ışıkta görüntüye alın. Arka kamera tercih edilir; cihaz bunu sağlayamazsa uygun kamera kullanılabilir.
3. İlk okuma sonrası kamera kapanır, barkod aranır ve bulunan ürün forma eklenir. Başka ürün için düğmeye yeniden basın.
4. **Kamerayı kapat** ile okumayı durdurabilirsiniz. 45 saniye içinde okuma yapılmazsa kamera kapanır ve tekrar açılabilir.

Tek okumadan sonra durma, kamerada aynı barkodun birden fazla karede görünmesinin miktarı yanlışlıkla artırmasını engeller. Kamera önizlemesi formun içindedir; pencere kapatma/Escape, sayfadan ayrılma veya sekmenin arka plana geçmesi görüntü akışını ve tarama döngüsünü durdurur. Kullanıcı pencereyi kapattıktan sonra izin isteği sonuçlanırsa geç gelen akış da kapatılır. İzin reddi, kamera bulunamaması veya kameranın başka uygulamada kullanılması ayrı mesajlarla açıklanır; elle/okuyucuyla giriş kullanılabilir.

Kamera akışı [getUserMedia](https://developer.mozilla.org/en-US/docs/Web/API/MediaDevices/getUserMedia) ve yerelde sunulan [ZXing Browser](https://github.com/zxing-js/browser) okuyucusunu kullanır. Ses istenmez. Görüntü çözümlemesi tarayıcıda yapılır; video sunucuya gönderilmez veya kaydedilmez. Ürün aramasında yalnızca çözümlenen barkod metni API’ye iletilir.

Kamera için tarayıcı izni ve [güvenli bağlam](https://developer.mozilla.org/en-US/docs/Web/Security/Defenses/Secure_Contexts) gerekir. Bilgisayarda `http://localhost:5289` yerel deneme için kullanılabilir. Telefonun bilgisayarın yerel IP adresini HTTP ile açması kamera erişimi sağlamaz; telefondan deneme için erişilebilir, geçerli HTTPS adresi hazırlanmalıdır. Yayın ve sertifika kurulumu bu adımda yapılmadı. Yerel elle/okuyucu akışı HTTPS yayını beklemez.

Okuyucu 1D ürün barkodları içindir; EAN-13/EAN-8, Code 128/Code 39 ve ZXing’in diğer desteklenen 1D biçimleri denenebilir. QR kod okuma bu akışa dahil değildir. Barkod biçimi, kamera netliği ve cihaz performansı sonucu etkiler. UPC/EAN gibi biçimlerde çözümlenen metin kartta kayıtlı değerle aynı olmalıdır; otomatik sıfır ekleme/silme yapılmaz. Gerçek pilot telefonlarda barkod etiketleriyle deneme gerekir.

## API ve kurulum

`GET /api/v1/tenants/{tenantId}/products/by-barcode?barcode={urlEncodedBarcode}`

`PUT /api/v1/tenants/{tenantId}/products/{productId}/barcode` mevcut kartın barkodunu günceller. Gövde `{"barcode":"0000123","version":123}` biçimindedir; `version` güncel ürün yanıtından alınır. Kaldırmak için `barcode:null` kullanılır. İşletme sahibi ve CSRF başlığı gerekir. Alanın eksik olması/128 karakteri aşması 400, barkod çakışması `barcode_exists` koduyla 409, eski kart sürümü `product_changed` koduyla 409 döndürür.

Aktif işletme sahibi veya kasiyer üyeliği gerekir; satış oluşturma için ilgili veresiye/peşin yetkisi ayrıca uygulanır. Barkod 1–128 karakterdir; baş/son boşluklar temizlenir. Aktif ürün için normal ürün sözleşmesi, fiyat/vergi ve güncel stok ipucu döner. Bulunamayan/pasif ürün 404, geçersiz girdi 400, oturumsuz istek 401, yetkisiz istek 403 döndürür. EF tenant filtreleri ve PostgreSQL RLS uygulanır. Yanıt `no-store` ile sunulur. Bu GET işlemi stok, cari veya satış kaydı oluşturmaz. Satış aynı mevcut POST uç noktasından kesinleştirilir.

Migration veya yeni .NET paketi gerekmez. API’yi yeniden başlatıp tarayıcıyı yenileyin. ZXing `@zxing/browser 0.2.1` sabit sürümlü UMD dosyası `wwwroot/assets/vendor` altındadır ve yalnızca kamera açıldığında yüklenir. Harici CDN çağrısı yapılmaz; CSP gevşetilmez. MIT lisansı ve paket/bundle bütünlük bilgileri aynı klasördedir. Paketi yeniden edinmek için `python3 scripts/vendor-barcode.py` kullanılır; betik arşivin SHA512 değerini dosya yazmadan önce doğrular.

## Doğrulama

API/PostgreSQL testleri tam eşleşme, sıfırlar, harf büyüklüğü/özel karakterler, güncel fiyatlar, pasif ürün, hatalı girdi, yetki, işletme izolasyonu ve aramanın kayıt oluşturmamasını kapsar. Mevcut ürüne barkod atama/kaldırma, CSRF, çakışma ve kart sürümü de doğrulanır.

Chrome testi elle/okuyucu Enter akışı, özel fiyatın korunması, bulunamayan barkod ve sunucu hatası, formdan sonra eklenen ürün, XSS, sanal kameradan **gerçek EAN-13 çözümleme**, izin/hardware hataları, tekrarlı karelerin ikinci satır üretmemesi, geç gelen izin/arama yanıtları, kapatma/Escape, arka plan ve zaman aşımını kontrol eder. Satış onayından önce stok değişmez; onaydan sonra 10 adet stoktan 2 adet satışın 8 adet bırakması doğrulanır. Fiziksel kamera veya okuyucu kullanılmaz.

Barkod dahil tam Blazor tarayıcı kontrolü: `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --blazor-only`. Telefon ekranı `.local/ui-artifacts/barkod-satis-telefon.png`; test EAN-13 görseli `Islek.Tests/Fixtures/barcode-ean13.svg` dosyasındadır. Gerçek telefonun izin/odaklama davranışı ve fiziksel okuyucu pilot cihazlarda ayrıca doğrulanmalıdır.
