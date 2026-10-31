# Stok sayımı ve düzeltme

31 Ekim 2026: Blazor `/ui/` arayüzünde de **Ürünler → Detay → Stok sayımı** ve **Stok hareketleri → Stok sayımı** kullanılabilir. Sonucu belirsiz isteklerde ürün listesindeki **Sayım sonucunu kontrol et** düğmesi aynı anahtarla kurtarma sağlar; depolama kapalıysa yeni istek gönderilmez. [Blazor dönüşümü](blazor-donusumu.md).

İşletme sahibi **Ürünler → Detay → Stok sayımı** yolundan rafta saydığı toplam miktarı kaydeder. **Stok hareketleri** ekranından da sayım açılabilir. Sistem miktarı ile sayılan miktar arasındaki fark yeni stok hareketi olur; eski hareketler değiştirilmez. Cari borç, tahsilat veya ödeme oluşmaz.

Yerel migration `AddStockCounts`, `python3 scripts/dev-db.py migrate` ile uygulanır. Rider’da uygulama açıksa **Stop → Run** yapıp tarayıcıyı yenileyin.

## Ürün oluştururken başlangıç stoğu

**Ürünler → Ürün ekle → Başlangıç stoğu (isteğe bağlı)** bölümünden eldeki miktar girilebilir. Pozitif miktar girince **KDV hariç birim maliyet** ve **Başlangıç stok tarihi** zorunlu olur. Tarih başlangıçta Türkiye'deki bugündür; gerçek stok başlangıç tarihi seçilebilir. Bedelsiz ürünlerde maliyet açıkça 0 girilir. Boş/sıfır miktar stok hareketi oluşturmaz; hizmet kartlarında bu alanlar gösterilmez.

Ürün, sıfırdan pozitif miktara sayım belgesi, maliyetli stok hareketi ve outbox kaydı tek transaction içinde kaydedilir. Hata durumunda ürün kartı da kaydedilmez. Geçmişte `SS-…` belgesi, **Başlangıç stoğu** açıklaması ve kaydeden kullanıcı görünür. Cari borç, kasa/banka hareketi veya işletme gideri oluşmaz. Sonraki alımlar **Mal girişleri**, mevcut karttaki düzeltmeler **Stok sayımı** üzerinden yapılır. Birim maliyet satış fiyatından alınmaz; satış maliyeti ve stok değerlemesine kaynak olur.

Ürün oluşturma API'si isteğe bağlı `initialStockQuantity`, `initialUnitCost`, `initialStockDate` alanlarını kabul eder. Miktar 0–1.000.000, maliyet 0–1.000.000.000 ve en fazla dört ondalıktır. Pozitif miktarda maliyet ve 2000–2100 arası tarih gerekir; sıfır/boş miktarda maliyet ve tarih gönderilmez. Hizmette üç alan da boş olmalıdır. Eski API istemcileri alanları göndermeden ürün oluşturabilir. Yanıttaki `stockQuantity` açılış miktarını içerir; maliyet yanıt sözleşmesine eklenmez. Ürün kodu/barkod benzersizliği aynı ürünün yeniden kaydını engeller; kayıp yanıttan sonra kodu değiştirip tekrar oluşturmak yerine Ürünler listesini kontrol edin.

Yeni migration gerekmez. Rider'da **Stop → Run** ve tarayıcıda yenileme yeterlidir. PostgreSQL/API testleri maliyetli satış, yetki, işletme sınırı, eksik/geçersiz alanlar, sıfır/bedelsiz/hizmet ve outbox hatasında ürün dahil tam rollback'i kapsar. Tarayıcı kontrolü: `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --opening-stock-only`.

## Kullanım

1. Stok ürününün detayında **Stok sayımı** açın. Güncel sistem miktarı sunucudan alınır.
2. Fark miktarını değil, **Sayılan miktar** alanına raftaki toplam miktarı girin. Örneğin sistem 9, rafta 8 ise 8 girilir; önizleme **1 adet eksik** gösterir.
3. Sayım tarihi ve zorunlu **Sayım / düzeltme nedeni** girin. Kırık ürün, kayıp, eksik/fazla sayım gibi bir gerekçe kullanabilirsiniz.
4. **Sayımı kaydet** sonrasında stok hareketleri açılır. `SS-yıl-sıra` belgesi, fark, neden ve kaydeden kullanıcının adı görünür. Ürün kartının stoğu güncellenir.

Miktar 0–1.000.000 arasında, en fazla dört ondalıklı olabilir. Sıfır girerek mevcut stok tamamen düşürülebilir. Fark yoksa da sayımın yapıldığına dair sıfır miktarlı hareket ve sayım belgesi kaydedilir. Tarih ürünün son stok işleminden önce olamaz; 2000–2100 aralığındadır. Sayım güncel stoğa uygulanır; geçmişteki fiziksel stoğu yeniden oluşturmaz. Neden en fazla 500 karakterdir. Hizmet kartları ve çalışan üyelikleri sayım yapamaz.

## Maliyet politikası

- Stok mevcutsa eksik/fazla fark, mevcut hareketli ortalama maliyetle hesaplanır. İstemci farklı bir maliyet veremez. Stok miktarıyla birlikte stok değeri de düzeltilir.
- Stoğun tamamı düşürülürse kalan stok değeri tam olarak tüketilir; kuruş artığı bırakılmaz. Diğer farklar iki ondalık, AwayFromZero ile hesaplanır; birim maliyet snapshot’ı sekiz ondalıktır.
- Sistem stoğu sıfır ve sayılan miktar pozitifse **KDV hariç birim maliyet** zorunludur. Tutar 0–1.000.000.000 arasında ve en fazla dört ondalıklı olabilir. Bedelsiz ürün için açıkça 0 girilebilir. Satış fiyatı maliyet yerine kullanılmaz.
- Sayım herhangi bir tedarikçiye borç veya muhasebe gider belgesi oluşturmaz. Maliyet snapshot’ları stok hareketleri/sayım yanıtlarında yayınlanmaz; bu aşamada ayrı bir değerleme ekranı yoktur.

## Stok değişikliği ve güvenli tekrar

Sayım açıldığında sistem miktarı ve stok hareketlerinin revizyonu alınır. Kaydetmeden önce satış, alış, iade veya başka sayım yapılırsa eski ekranın kaydı reddedilir. Miktar azalıp tekrar aynı miktara gelse de revizyon değiştiği için eski sayım kabul edilmez. Arayüz güncel bilgilerle yeni sayım formunu açar; sayılan miktarı ve nedeni yeniden girmeniz gerekir. Eski sayım otomatik uygulanmaz.

Yanıt kaybolursa anahtar, ürün ve istek gövdesi kullanıcı/işletmeye bağlı sessionStorage’da korunur. Aynı sekmede yenileme sonrası **Stok sayımı** düğmesi önceki isteğin sonucunu kontrol etmeye yönlendirir. Başarılı kaydın tekrarı, stok sonradan değişmiş olsa da aynı belgeyi döndürür ve ikinci hareket oluşturmaz. CSRF gibi işlem öncesi hata önceki belirsiz isteğin anahtarını silmez. Otomatik yeniden deneme yapılmaz.

## API

`/api/v1/tenants/{tenantId}/products/{productId}/stock-counts` aktif **Owner** üyeliği gerektirir.

- `GET /state`: ürün bilgileri, `systemQuantity`, `expectedRevision`, `minimumDate`, `requiresUnitCost`. Tek PostgreSQL Repeatable Read snapshot’ından okunur, önbelleğe alınmaz.
- `GET /{id}`: yalnızca ilgili ürünün sayım belgesi. Sistem/sayılan miktar, fark, neden, tarih ve kullanıcı izi döner; fiyat/maliyet/istek özeti yoktur.
- `POST`: oturum cookie’si, güncel `X-CSRF-TOKEN` ve UUID `Idempotency-Key` gerekir.

```json
{
  "expectedQuantity": 9,
  "expectedRevision": 4,
  "countedQuantity": 8,
  "operationDate": "2026-10-19",
  "reason": "Kırık ürün",
  "initialUnitCost": null
}
```

`expectedQuantity` ve `expectedRevision` önce `/state` yanıtından alınmalıdır; istemci bunları stok güncellemesi için yetki olarak kullanamaz. `initialUnitCost` yalnız sıfır stoktan pozitif girişte verilir. Kullanıcı, sistem miktarı, fark ve maliyet sunucuda doğrulanır/hesaplanır.

Yeni kayıt 201 ve Location; aynı anahtar/içerik 200 ve aynı belge; farklı içerikle aynı anahtar 409; eski stok bilgisi 409 ve `code: "stock_changed"`; geçersiz miktar/tarih/maliyet/hizmet kartı 400; bulunamayan veya yabancı ürün 404; çalışan/üyeliksiz kullanıcı 403; girişsiz istek 401 alır.

## Veri güvenilirliği

`stock_counts`, `stock_count_outbox` ve `stock_movements.count_id` eklenir. Belge, fark hareketi ve `StockCountPosted.v1` outbox olayı tek transaction içinde yazılır. Satış/alış/iade ile aynı işletme advisory kilidi kullanılır; revizyon ve miktar kilit altında kontrol edilir. Outbox dağıtıcısı henüz yoktur.

Belgede özgün ürün kodu/adı/birimi, sistem ve sayılan miktar, fark, stok revizyonu, maliyet, neden, tarih, kullanıcı kimliği/adı ve UTC kayıt zamanı saklanır. Bileşik FK’ler işletme/ürün ve kullanıcı üyeliğini korur. Yeni tablolar EF işletme filtresi ve zorunlu PostgreSQL RLS kullanır. Runtime yetkisi SELECT/INSERT ile sınırlıdır. Kesinleşmiş sayım değiştirilemez/silinemez; yeni bir fiziksel sayım yeni belge oluşturur.

Gerçek PostgreSQL/API testleri eksik/fazla/farksız/sıfır sayım, başlangıç maliyeti, kuruş artığı, sonraki satış/iade maliyeti, eşzamanlı sayımlar/satış, miktarın eski değerine dönmesi, idempotency, outbox hatasında tam rollback, cari borcun korunması, yetki/RLS/CSRF ve maliyet gizliliğini kapsar. Chrome testi masaüstü/telefon, fark önizlemesi, kesinti sonrası güvenli tekrar, eski formun yenilenmesi, sıfır stokta maliyet ve çalışan sınırını doğrular.
