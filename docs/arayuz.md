# İşlek — Blazor arayüzü

**Satışlar → Vade takibi** veya genel bakıştaki vade kartları: Geciken, Bugün, Önümüzdeki 7 gün, Daha ileri ve Vadesiz durumlarını filtreleyin. **Satışı aç → Tahsilat al** ile alacağı kapatabilirsiniz. Yeni satış formunda isteğe bağlı vade tarihi girilir; eski satışlar vade belirtilmemiş olarak kalır. [Vade rehberi](vade-takibi.md).

**Satışlar → Yeni satış → Barkod**: barkodu yazın/okutun, Enter’a veya **Barkodla ekle** düğmesine basın. **Kamerayla okut** ilk okumadan sonra kamerayı kapatır ve ürünü ekler. Aynı ürünü yeniden okutmak mevcut tek satırın miktarını artırır; fiyatı korunur. Okutma satış kaydetmez; son kontrolün ardından **Satışı kaydet** kullanılır. Kamera için izin ve HTTPS (yerel bilgisayarda localhost) gerekir. [Kullanım, sınırlar ve test](barkod.md).

**Ürünler / Cariler → CSV dışa aktar**: ilgili işletmenin tüm kartlarını `urunler.csv` veya `cariler.csv` olarak indirir. Arama ve ekran filtresinden bağımsızdır; işletme sahibi kullanabilir. Dosya içe aktarma şablonuyla aynı sütun düzenindedir. [Kapsam ve API](csv-disa-aktarma.md).

**Ürünler / Cariler → CSV içe aktar**: şablonu indirin, örnek satırı kendi kayıtlarınızla değiştirip CSV UTF-8 olarak kaydedin. Dosyayı seçip **Dosyayı önizle** düğmesine basın; hataları düzeltin. Tüm satırlar geçerliyse **N kaydı onayla ve aktar** ile kaydedin. İşletme sahibi kullanabilir. Dosya başına 500 kayıt / 1 MiB kabul edilir. Sonuç belirsizse aynı sekmede **Aktarım sonucunu kontrol et** ile devam edin. Ürün kartı aktarımı stok oluşturmaz. [Kurallar ve API](csv-ice-aktarma.md).

Giriş/kayıt, işletme seçimi ve oluşturma, genel bakış, ürünler, cariler, mal girişleri, satışlar, satışa bağlı tahsilatlar ve iadeler, ekip ve Hesabım ekranları gerçek API’ye bağlıdır. Masaüstünde sol menü, telefonda açılır menü kullanılır. Aynı .NET uygulaması hem sayfayı hem API’yi sunar; ayrı ön yüz sunucusu veya Node/npm gerekmez.

## Başlatma

Rider’da üst araç çubuğundaki çalıştırma menüsünden **İşlek API** yapılandırmasını seçip yeşil **Run (▶)** düğmesine basabilirsin. İlk açılışta yerel PostgreSQL’i hazırlar; uygulama terminal penceresinde çalışmaya devam eder. Durdurmak için kırmızı **Stop (■)** düğmesine bas. PostgreSQL çalışmaya devam eder.

Rider’ın doğrudan API `http`/`https` profiliyle Run/Debug de kullanılabilir. Development ortamında bağlantı eksikse uygulama mevcut `.local/database.json` içindeki uygulama hesabını okur. Bu profiller PostgreSQL’i başlatmaz; veritabanı durmuşsa **İşlek API** yapılandırmasıyla başlatın. Rider’ın Database penceresindeki bağlantı ayarı API’ye otomatik aktarılmaz.

Terminalden başlatmak istersen proje klasöründe:

```sh
python3 scripts/dev-db.py start
python3 scripts/dev-db.py run-api
```

Ardından tarayıcıda **[http://localhost:5289](http://localhost:5289)** adresini açın. Terminal açık kalmalıdır; `Ctrl+C` uygulamayı durdurur. PostgreSQL çalışmaya devam eder. Bilgisayarı yeniden başlattıysan her zamanki gibi Run’a bas; PostgreSQL kendiliğinden başlar.

Temiz kurulumda önce `dotnet restore İşlek.slnx`, `dotnet tool restore` ve `python3 scripts/dev-db.py migrate` çalıştırılır. Mevcut kurulumun migration’ları önceki adımlarda uygulanmıştır. [Veritabanı rehberi](veritabani.md).

## İlk deneme

1. **Hesap oluştur** sekmesinde ad soyad, e-posta ve parola girin. Parola en az 12 karakter, büyük/küçük harf ve rakam içermelidir. Başarıyla kayıt olunca e-posta ve parolanızla giriş yapın.
2. **İşletme oluştur** alanında işletme adını girin. İşletme sahibi olarak ürünler ekranına geçersiniz; Genel bakış menüden açılır.
3. **Ürünler → Ürün ekle** üzerinden ad, benzersiz kod, isteğe bağlı barkod, birim, ürün/hizmet türü, fiyat, KDV oranı ve dahil/hariç tercihini kaydedin. Fiyatta `149,90` veya `149.90` kullanılabilir; binlik ayırıcı girilmez.
4. **Cariler → Cari ekle** üzerinden cari adı, benzersiz kod ve müşteri/tedarikçi türünü girin. Aynı cari her iki türde olabilir.
5. Arama alanı ve tür filtreleriyle kartları bulun. **Detay** düğmesi kart bilgilerini açar.
6. Birden fazla işletme için sol menünün üstündeki işletme seçimini kullanın. Normal sayfa yenilemesinde işletme yeniden seçilir; eski hash yer imlerindeki tercih ayrıca güncel üyelikle doğrulanır.

Başlangıçta listeler boştur. Arayüz gelir, stok veya bakiye için örnek tutar göstermez. Genel bakıştaki sayılar yüklenen ürün/cari kartlarından gelir; başlangıç adımları gerçek kayıtlara göre tamamlanır.

## Ekibi deneme

- İkinci bir tarayıcı profili veya gizli pencerede başka hesap açın.
- Yeni hesabın **Hesabım → Kullanıcı kodun** alanındaki kodu kopyalayın.
- İşletme sahibi hesabında **Ekip → Çalışan ekle** ile bu kodu girin.
- Çalışan hesabında **İşletmelerimi yenile** düğmesine basıp işletmeyi seçin. Ürün/cari okuyabilir; kart ve ekip yönetim düğmeleri gösterilmez.
- Sahip hesabında çalışanın **Erişimi kaldır** düğmesini kullanın. Çalışan bir sonraki veri isteğinde erişimini kaybeder; ekrandaki eski kartlar temizlenir. Pasif üye **Etkinleştir** ile geri alınabilir.

Kullanıcı kodu akışı mesaj göndermez. Ayrıntılı rol ve oturum davranışı [kimlik/üyelik rehberindedir](kimlik-ve-uyelik.md).

## Veri ve erişim davranışı

Arayüz her veri değiştiren istekte güncel CSRF token’ı alır; oturum HttpOnly cookie ile korunur. Parola/token localStorage veya sessionStorage’a yazılmaz. sessionStorage eski yer imleri için yalnız gezinme tercihini ve sonucu doğrulanmamış mal girişi/satış/tahsilat/ürün iadesi/para iadesi/tedarikçi ödemesinin işlem anahtarı/gövdesini saklar; sunucu bu tercihe yetki olarak güvenmez. Kartlar bellekte tutulur, çıkışta/işletme değişiminde temizlenir. İstek hatasında finansal veya kart yazımı otomatik tekrarlanmaz.

Üyelik veya rol değişince 403 yanıtı güncel işletme seçimini/rolünü yükler. Süresi dolmuş oturum 401 yanıtında giriş ekranına döner. Sunucu/bağlantı hatalarında yeniden deneme sunulur; boş listelerle hata durumu birbirinden ayrılır. Kart adları metin olarak işlenir. CSP, haricî script/nesne ve iframe gömmesini sınırlar.

Kart ekranları şu anda **oluşturma, listeleme ve detay okuma** içindir. CSV ile toplu oluşturma ve önizleme de hazırdır; satışta barkod okuma ve Ürünler → Detay → Barkod düzenle de hazırdır; ürün kartı/fiyat düzenleme ve arşiv, cari iletişim düzenleme de Blazor içinde hazırdır. İşletme sahibi Cariler → Detay → Cari ekstre yolundan satış/tahsilat/mal girişini, tarih aralığını ve devreden net bakiyeyi görebilir. [Cari ekstre rehberi](cari-ekstre.md). Satış detayında Tahsilat al, kalan borç ve tahsilat geçmişi hazırdır. [Tahsilat rehberi](tahsilat.md). Mal girişi, satış, ürün stok miktarı ve sahibi için cari detayında alış/satış borçları hazırdır. [Satış rehberi](satis.md). [Mal girişi rehberi](mal-girisi.md). Kart listeleri 100’erli sayfalarla yüklenir; daha fazla yükleme ve arama sınırı ekranda belirtilir. Genel bakış ilk 100 ürün/cariyi sayar. İşlem seçimleri bütün gereken sayfaları yükler.

## Doğrulama

```sh
python3 scripts/dev-db.py test
```

Bu testler kimlik/veritabanı ve sayfanın/statik dosyaların herkese açılırken işletme API’lerinin korunmasını kapsar.

Gerçek tarayıcı testi için Python sanal ortamı ve kurulu Chrome kullanılır:

```sh
python3 -m venv .local/browser-venv
.local/browser-venv/bin/python -m pip install -r scripts/browser/requirements.txt
dotnet build İşlek.slnx --no-restore
.local/browser-venv/bin/python scripts/browser/smoke-ui.py
```

Test, `5298` portunda geçici API başlatır ve `islek_ui_test_<uuid>` adlı ayrı veritabanı kullanır. Kullanıcının Chrome profilini veya geliştirme `islek` verisini kullanmaz. Test sonunda geçici sunucu ve veritabanı kaldırılır. Ekran görüntüleri `.local/ui-artifacts` klasöründedir; yalnızca test verisi içerir ve Git’e girmez.

Chrome kontrolü: masaüstü/telefon düzeni, gerçek kayıt/giriş, işletme açma/seçme, ürün/cari ekleme, mükerrer kod hatası, Türkçe arama, tür filtreleri, mal girişi/satış/tahsilat/cari ekstre/stok/cari borcu, yetersiz stok, kayıp yanıt sonrası güvenli tekrar, modal klavye odağı, çalışan yetkileri, anında erişim iptali, işletme değişiminde veri temizliği, yenilemede oturum ve metin/HTML ayrımı. Bu çalışma yerel geliştirmedir; site yayınlanmadı.

Satış detayında **Ürün iadesi** ile kısmi/tam iade, stok geri girişi ve müşteriye geri ödenecek tutar izlenebilir. [Satış iadesi rehberi](satis-iadesi.md).

Satış detayında **Para iadesi yap** gerçekleşen kısmi/tam geri ödemeyi kaydeder; geri ödenen ve net tahsilat tutarları ile geri ödeme geçmişi gösterilir. [Para iadesi rehberi](para-iadesi.md).

Mal girişi detayında **Ödeme yap** ile kısmi/tam tedarikçi ödemesi, kalan borç ve ödeme geçmişi izlenir. [Tedarikçi ödemesi rehberi](tedarikci-odemesi.md).

**Ürünler → Detay → Stok hareketleri** işletme sahibine ürün/tarih filtreli giriş, çıkış, iade, bağlı belge/cari ve her hareket sonrası stoğu gösterir. Dönem başı/sonu ve güncel stok ayrı izlenir; 50 hareketlik sayfalar stok devrini korur. Hizmette ve çalışanda hareket düğmesi yoktur. [Stok hareketleri rehberi](stok-hareketleri.md).

**Ürünler → Detay → Stok sayımı** işletme sahibinin fiziksel sayımı, fark önizlemesi ve gerekçeyle kaydetmesini sağlar. Stok hareketleri ekranından da açılır. Sıfır stoktan girişte maliyet istenir; stok değişirse form yenilenir. Sayım sonucu belirsizse aynı anahtarla doğrulanır. [Stok sayımı rehberi](stok-sayimi.md).

**Ürünler → Detay → Kritik stok seviyesi** ile minimum ayarlanır. Ürün etiketleri ve genel bakıştaki **Azalan stoklar** bölümü güncel miktardan hesaplanır. Uyarı listesi tüm aktif stok ürünlerini kapsar; 50’lik sayfalar ve azalan/tükenen durum filtresi vardır. Çalışan uyarıları okuyabilir, minimumu değiştiremez. [Kritik stok rehberi](kritik-stok.md).

## Satış ve brüt kâr raporu

İşletme sahibi **Genel bakış → Satış raporu** veya **Satışlar → Satış raporu** ile raporu açabilir. İlk açılış bu ayın başından bugüne kadardır; tarihleri değiştirip Göster düğmesine basabilir veya Tüm tarihler seçebilirsiniz. Satış, iade, net satış, maliyet, brüt kâr ve marj üstte; ürünler net miktara göre altta listelenir. Her sayfa 50 üründür; toplamlar bütün dönem içindir. Ayrıntılar: [Hesaplama kuralları](satis-raporu.md).

## Kasa ve banka

İşletme sahibi menüden **Kasa ve banka → Hesap ekle** ile açılış bakiyeli hesap oluşturabilir. Liste sayfalıdır; Detay açılış hareketini ve kaydeden kişiyi gösterir. Çalışan bu menüyü göremez. Yeni tahsilat, para iadesi ve tedarikçi ödemesinde yönteme uygun Hesap seçimi zorunludur. Detayda sayfalı hesap hareketleri görünür; eski hesapsız kayıtlar açıkça belirtilir. [Kullanım ve kurallar](kasa-banka.md).

## Hesaplar arası transfer

**Kasa ve banka → Transfer yap** üzerinden kaynak, hedef, tutar ve tarih seçilir. Sonuç her iki hesabın hareketlerinde de görünür; **Transfer detayı** aynı belgeyi açar. İşlem komisyonsuzdur. [Kurallar ve API](hesap-transferi.md).

## POS komisyonu

**Kasa ve banka → Transfer yap**: POS kaynak ve banka hedef seçilince Komisyon tutarı alanı açılır; net giriş önizlenir. **Kasa ve banka → POS komisyonları**: dönem toplamı, sayfalı giderler ve transfer detayları. [Kurallar ve API](pos-komisyonu.md).

## İşletme giderleri

Sol menü **Giderler → Gider ekle**: kategori, açıklama, kasa/banka, ödenen tutar ve tarih seçilir. Liste tarih/kategoriye göre filtrelenir; toplam tüm seçili dönemi kapsar. POS komisyonları ayrı ekranından izlenir. [Kullanım ve API](isletme-giderleri.md).

## Dönemsel kârlılık özeti

**Genel bakış → Dönem özeti** veya **Giderler → Dönem özeti**: net satış, maliyet, brüt kâr, işletme giderleri, POS komisyonları ve dönem sonucu bir arada gösterilir. Tarihleri değiştirip Göster’e basın; Tüm tarihler sınırları kaldırır. Gider kategorileri de listelenir. İşletme sahibi kullanabilir. Satışlar KDV hariç, giderler kayıtlı toplamlarıyla alınır; sonuç vergi sonrası net kâr değildir. [Hesaplama ve API](donemsel-karlilik.md).

## Tedarikçiye ürün iadesi

**Mal girişleri → Detay → Tedarikçiye iade**: gönderilecek miktarları, tarih ve nedeni girin. Stok ve tedarikçi borcu azalır; ödenmiş alımlarda geri alınacak tutar görünür. Detayda iade geçmişi, cari ekstre ve stok hareketlerinde iade kaydı vardır. Para girişi ayrıca kaydedilmelidir. [Kurallar ve API](alis-iadesi.md).

## Tedarikçiden para iadesi

**Mal girişleri → Detay → Tedarikçiden para iadesi**: tedarikçiden gelen tutarı, nakit/banka yöntemini, hesabı ve tarihi seçin. Kasa/banka artar, geri alınacak tutar azalır. Kısmi ve tam kayıt desteklenir; tutar alacağı aşamaz. Geçmiş, net ödeme ve kalan alacak detayda gösterilir. [Kurallar ve API](tedarikciden-para-iadesi.md).

## Satış özeti ve PDF

**Satışlar → Detay → Yazdır / PDF olarak kaydet** yeni sekmede müşteri özetini açar. Oradaki düğmeyle yazdırma penceresinde yazıcı veya PDF olarak kaydet seçilir. Ürünler, fiyat/KDV, tahsilatlar, iadeler ve kalan borç görünür; maliyet, kâr ve iç hesap bilgileri görünmez. Çıktı resmî fatura değildir. İşletme sahibi kullanabilir. Yeni işlem yapıldıysa özeti tekrar açın. [Kullanım ve API](satis-ozeti.md).

**PNG hazırla / PDF dosyası hazırla** ile dosya doğrudan oluşturulur. Ardından indirin veya **Dosyayı paylaş** düğmesinden telefonun paylaşım menüsünde WhatsApp’ı seçin. Desteklenmeyen tarayıcıda indirme alternatifi gösterilir.

**Satışlar → Detay → Paylaşım bağlantıları**: geçerlilik süresini seçip bağlantı oluşturun. Bağlantıyı kopyalayabilir, önizleyebilir veya iptal edebilirsiniz. Bağlantı oluşturulduğu andaki tutarları gösterir; sonradan yapılan tahsilat/iade için yenisini oluşturun. Yayın adresi tanımlandıysa **WhatsApp’ta aç** görünür. Yerel adres müşterinin telefonundan açılmaz; internete açık HTTPS yayını gerekir. [Kurulum ve paylaşım rehberi](satis-paylasimi.md).

**Ürünler → Ürün ekle → Başlangıç stoğu** ile mevcut miktar, KDV hariç birim maliyet ve başlangıç tarihi ürünle birlikte kaydedilebilir. Tedarikçi borcu oluşturmaz; sonraki alışlar Mal girişleri üzerinden yapılır. [Kurallar ve kullanım](stok-sayimi.md#ürün-oluştururken-başlangıç-stoğu).

**Satışlar → Detay → Vade düzenle** ile eski satışlara vade atanır, vade değiştirilir veya kaldırılır. Gerekçe, eski/yeni tarih, kullanıcı ve zaman geçmişte saklanır; vade listesi ve güncel çıktılar son tarihi kullanır. [Kurallar](vade-takibi.md#vade-düzenleme-ve-geçmiş).

**Satışlar → Vade takibi → Hatırlatma hazırla** ile mesajı düzenleyip kopyalayabilir veya WhatsApp’ta açabilirsiniz. HTTPS yayın adresi tanımlıysa güncel satış özeti bağlantısı da eklenebilir. [Kullanım ve sınırlar](tahsilat-hatirlatma.md).

**Satışlar → Detay → Görsel / PDF paylaş** ve **Hatırlatma hazırla → Görselle paylaş** dosyayı hazırladıktan sonra desteklenen cihazın paylaşım menüsünü açar. Metin bilgisayarda WhatsApp Web’e, telefonda WhatsApp’a yönlenir. Dosya paylaşımı desteklenmiyorsa indirip sohbete ekleme adımı gösterilir. [Kullanım](satis-paylasimi.md#metin-ve-görseli-birlikte-paylaşma).

**Cariler → Cari ekle** isteğe bağlı telefon/e-posta alır. **Cariler → Detay → İletişim bilgilerini düzenle** ile mevcut bilgiler değiştirilir/kaldırılır. Kayıtlı telefon, WhatsApp metnini ilgili müşterinin sohbetine yönlendirir. [Kurallar](cari-iletisim.md).

Gerçek telefondan geçici HTTPS denemesi için Rider’da **İşlek Telefon Denemesi → Run** kullanılır. Adres konsolda görünür; mevcut hesapla giriş yapılır. **İşlek Telefon Denemesini Kapat → Run** yalnız deneme süreçlerini kapatır. [Kullanım](telefon-denemesi.md).
