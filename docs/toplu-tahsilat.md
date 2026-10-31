# Toplu tahsilat ve açık kalemlere dağıtım

**Cariler → cari detayı → Toplu tahsilat** üzerinden bir müşteriden alınan tek ödemeyi birden fazla satışa ve müşteri devir bakiyesine dağıtabilirsiniz. İşletme sahibi kullanır; kasiyerin kendi satışlarına erişim sınırı korunur. Genel Müşteri ve yalnız tedarikçi kartları bu akışta kullanılmaz.

Blazor arayüzünde de `http://localhost:5289/ui/parties` → **Detay → Toplu tahsilat** yoluyla kullanılabilir. Mevcut API ve ortak bekleyen işlem alanı kullanılır; UI geçişi için yeni migration gerekmez.

## Kullanım

1. **Toplu tahsilat** ekranını açın. Açık satışlar ve pozitif müşteri devri, belge tarihine göre eskiden yeniye listelenir.
2. **Toplam tahsilat**, yöntem, uygun kasa/POS/banka hesabı ve tahsilat tarihini girin.
3. Her kalemin **Bu kaleme ayrılan** tutarını yazın veya **Eskiden yeniye dağıt** düğmesiyle doldurun. Otomatik doldurma kayıt yapmaz; dağılımı kontrol edip değiştirebilirsiniz.
4. Dağıtılan toplam tahsilat tutarına eşit olmalıdır. Bir kaleme kalan borcundan fazlası ayrılamaz; tek tahsilatta 1–100 kalem seçilebilir. Tutarlar en fazla iki ondalıklıdır ve toplam en fazla 1.000.000.000 TL olabilir.
5. **Tahsilatı ve dağılımı kaydet** düğmesine basın. `TT-...` belgesi ve dağılım ayrıntıları açılır.

Nakit → kasa, kart → POS, banka → banka hesabı eşleşmesi uygulanır. Tarih, hesabın açılışından veya seçilen belgelerden önce olamaz. Bu işlem alınmış ödemeyi kaydeder; kart çekimi veya banka transferi başlatmaz. Birden fazla ödeme yöntemi gerekiyorsa her yöntem için kendi tutarında ayrı tahsilat kaydedilir.

Örnek: 500 TL devir ve iki adet 120 TL açık satış varsa toplam 740 TL’dir. 300 TL tahsilatı devre 200 TL, bir satışa 100 TL ayırırsanız devirde 300 TL, ilgili satışta 20 TL, diğer satışta 120 TL kalır. Hesaba yalnız **300 TL** girer.

Açık kalem toplamı, tahsil edilebilir satış ve pozitif müşteri devri toplamıdır. Negatif devir, müşteri avansı, müşteriye geri ödenecek tutar ve tedarikçi borcu otomatik mahsup edilmez. Bu nedenle cari ekstrenin net bakiyesi açık kalem toplamından farklı olabilir.

## Geçmiş, ekstre ve satışlar

- Aynı ekrandaki **Toplu tahsilat geçmişi → Dağılımı göster** ile belge, toplam, hesap, kullanıcı, zaman ve kalem payları görülür.
- Cari ekstrede tek **Toplu tahsilat** satırı bulunur. Kasada/bankada da tek toplam giriş hareketi oluşur.
- Satışa ayrılan pay, o satışın mevcut `TH-...` tahsilat geçmişine işlenir. Satışın kalan borcu, vade listesi ve güncel satış özeti bu payı dikkate alır. Payın API yanıtındaki `collectionId` alanı ana tahsilatı belirtir.
- Satış iadesi ve satıştan para iadesi mevcut satış detayından yapılır; toplu tahsilatla ödenen pay da geri ödenecek tutara dahildir.
- Devir için sabit hedef, ilk müşteri devir kaydının kimliğidir. Düzeltmeler bu kalemin toplamını değiştirir; ödenmiş tutarı sıfırlamaz. Devir, bu kaleme tahsil edilmiş toplamın altına indirilemez.

Tahsilat kesinleştikten sonra bu akışta değiştirilemez/silinemez. Açık kalemlere artan tutar bırakılmaz; tamamı dağıtılmalıdır. Devirden para iadesi/avans mahsubu ve tedarikçiye toplu ödeme ayrı geliştirme kapsamlarıdır.

## Güncel borç ve güvenli tekrar

Sunucu kayıt anında kalan borcu yeniden hesaplar. Başka bir ödeme, iade veya devir düzeltmesi seçilen kalemi kapatmış ya da yetersiz bırakmışsa **tahsilatın tamamı** reddedilir; güncel liste yüklenir. Kısmen kaydedilmiş dağıtım bırakılmaz. Doğrudan satış tahsilatı ve toplu tahsilat aynı kilidi kullanır; eşzamanlı istekler borcu iki kez tahsil edemez.

Ağ hatasında **Kaydı kontrol et / tekrar dene** kullanılır. Sayfa yenilense de Cariler ekranında **Toplu tahsilat sonucunu kontrol et** düğmesi bulunur. Aynı UUID ve aynı komutla tekrar, ikinci bir belge veya hesap girişi oluşturmaz. Kalemlerin istek sırasının değişmesi tek başına farklı komut sayılmaz.

## API

Kök: `/api/v1/tenants/{tenantId}/parties/{customerId}/collections`.

| İstek | İşlev |
| --- | --- |
| `GET /open-items?offset=0&limit=100` | Açık kalemler, toplam borç ve sayfalama; limit en fazla 100 |
| `GET ?offset=0&limit=25` | Toplu tahsilat geçmişi; limit en fazla 100 |
| `GET /{id}` | Ana belge ve dağıtım ayrıntıları |
| `POST` | Atomik tahsilat; cookie, CSRF ve `Idempotency-Key` UUID gerektirir |

```json
{
  "accountId": "00000000-0000-0000-0000-000000000001",
  "amount": 300,
  "method": "Cash",
  "operationDate": "2026-10-26",
  "reference": "Müşteriden alınan ödeme",
  "allocations": [
    { "kind": "Opening", "id": "00000000-0000-0000-0000-000000000002", "amount": 200 },
    { "kind": "Sale", "id": "00000000-0000-0000-0000-000000000003", "amount": 100 }
  ]
}
```

Örnekteki UUID’leri hesap ve açık kalem yanıtlarındaki gerçek kimliklerle değiştirin. Aynı kalem tekrarlanamaz. Açıklama en fazla 200 karakterdir. API tutarı açık kalemlerden ve mevcut hesaplardan doğrular; istemciden kalan bakiye veya kullanıcı bilgisi kabul etmez.

Başarı ilk kayıtta `201`, aynı komut tekrarında `200`; değişmiş/kapalı/başka müşteriye ait kalem `409 collection_items_changed`, aynı anahtarla farklı komut `409 collection_conflict`, hatalı toplam/hassasiyet/tarih/hesap `400`, yetkisiz istek `403`, olmayan/başka işletmenin müşterisi veya belgesi `404` döner.

`customer_collections`, `collection_allocations`, satış payları, tek cari hareket, tek hesap hareketi ve outbox kayıtları ortak transaction içinde yazılır. Satış payları ayrı `sale_payments` kayıtlarıdır; bu paylar ayrıca cari/hesap hareketi oluşturmaz. Ana tahsilatın outbox olayı `CustomerCollectionReceived.v1`, satış paylarının olayları `SalePaymentReceived.v1` olarak saklanır. Bu ayrım ekstre/hesapta çift sayımı önler. Tenant filtresi, FORCE RLS, yalnız SELECT/INSERT izinleri ve değiştirilemez belge koruması uygulanır.

Migration: `AddCustomerCollections`. `python3 scripts/dev-db.py migrate` ardından API yeniden başlatılır. Test: `python3 scripts/dev-db.py test`; arayüz: `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --collections-only`.

Bu adımla cari devir ve toplu tahsilat paketi tamamlandı. Geliştirme sırasındaki sonraki paket **müşteriye son satış fiyatını gösterme ve geçmiş satıştan yeni sepet oluşturma**, ardından fiyat kontrolü/önerisidir.

Blazor doğrulaması: `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --blazor-only`. Kısmi satış/devir dağılımı, hesap/yöntem eşleştirmesi, değişmiş borcun atomik reddi, kesinti sonrası aynı komutla kurtarma, geçmiş ve 100 kalem sınırı bu akışta kontrol edilir. Dağıtım satırındaki **Satışı aç** Blazor satış ayrıntısını açar. Satış sonrası tahsilat/iade ve paylaşım işlemleri mevcut Satışlar arayüzündedir.
