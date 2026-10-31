# Cari devir bakiyesi

**Cariler → cari detayını aç → Devir bakiyesi** yolundan, uygulamaya geçmeden önceki müşteri/tedarikçi bakiyesini kaydedebilirsiniz. İşletme sahibi kullanır. Genel Müşteri kartına devir girilemez.

Blazor arayüzünde de `http://localhost:5289/ui/parties` → **Detay → Devir bakiyesi** üzerinden kullanılır. Mevcut API ve aynı bekleyen işlem alanı kullanılır; UI geçişi için yeni migration gerekmez.

## Kullanım

1. **Devir türü** olarak Müşteri veya Tedarikçi seçin. Yalnız cari kartında bulunan roller gösterilir.
2. **Bakiye yönü** seçin: müşteriden alacağımız / müşteriye borcumuz veya tedarikçiye borcumuz / tedarikçideki alacağımız. Avanslar ters yönde taşınabilir.
3. Pozitif **Devir tutarı**, **Devir tarihi** ve zorunlu açıklama girin.
4. **Devri kaydet** düğmesine basın. Müşteri ve tedarikçi bakiyeleri ile cari ekstre güncellenir.

Yalnız daha önce uygulamaya kaydedilmemiş geçmiş tutarı taşıyın. Devre dahil eski satış/alış belgelerini ayrıca kaydetmek bakiyeyi iki kez oluşturur. İlk devir tarihi, ilgili roldeki ilk kayıtlı işlem tarihinden sonra olamaz; aynı gün olabilir. Gelecek tarih kabul edilmez. Tarihler İstanbul saatine göre doğrulanır.

Devir bir satış, alış veya tahsilat değildir. Ciro, KDV, kâr, stok ve kasa/banka bakiyeleri değişmez. Aynı cari hem müşteri hem tedarikçiyse iki devir ayrı tutulur; kendiliğinden mahsup veya ödeme oluşturulmaz. Cari ekstre iki tarafın hareketlerini birlikte ve net bakiye olarak gösterir; bu görünüm bir mahsup işlemi değildir.

Örnek: müşteriden 1.000 TL alacak ve aynı cariye tedarikçi olarak 600 TL borç taşırsanız, müşteri bakiyesi 1.000 TL ve tedarikçi bakiyesi 600 TL olur. Birleşik ekstre neti +400 TL’dir; iki açık tutar birbirine ödenmiş sayılmaz.

## Düzeltme ve geçmiş

Devir ekranında mevcut tutarı yeni toplam tutarla değiştirin, gerekçeyi yazın ve kaydedin. İlk devir tarihi korunur; düzeltme o tarihe yalnız fark hareketi ekler. Önceki belge değişmez/silinmez. Örneğin 1.000 TL yerine 750 TL olması gerekiyorsa **750** girilir; ekstreye −250 TL yazılır. **0**, önceki devri sıfırlayan bir düzeltmedir; ilk devir sıfır olamaz. Aynı tutarı yeniden kaydetmek reddedilir.

Düzeltmeler cari rolü başına sürümlenir. Ekran açıkken başka oturum aynı rolün devrini değiştirirse eski sürüm reddedilir, güncel kayıt yeniden açılır. Devir geçmişinde belge numarası, rol, tutar, ekstreye fark, devir tarihi, gerekçe, kaydeden ve kayıt zamanı görünür. İlk devir tarihi bu akıştan değiştirilemez.

Cari ekstrede belgeler **Cari devir / düzeltme** olarak görünür. Aynı gündeki devir hareketleri normal işlemlerden önce sıralanır. Dönem filtresi devir tarihinden sonra başlıyorsa devir tutarı dönem başı bakiyesine dahildir.

Ağ hatasında **Kaydı kontrol et / tekrar dene** kullanılır. Sayfa yenilense de Cariler ekranındaki **Devir sonucunu kontrol et** düğmesi aynı komutu açar. Aynı UUID ile tekrar bakiyeyi ikinci kez eklemez.

## API

Kök: `/api/v1/tenants/{tenantId}/parties/{partyId}/opening-balances`.

| İstek | İşlev |
| --- | --- |
| `GET ?offset=0&limit=25` | Her rolün son devri ve sayfalı geçmiş; limit üst sınırı 100 |
| `POST` | İlk devir veya gerekçeli düzeltme; CSRF, cookie ve `Idempotency-Key` UUID gerektirir |

```json
{
  "side": "Customer",
  "balance": 1000,
  "operationDate": "2026-10-01",
  "expectedRevision": 0,
  "reason": "Eski defterden müşteri alacağı devri"
}
```

`Customer` için pozitif `balance` müşteriden alacağımız, negatif müşteriye borcumuzdur. `Supplier` için pozitif tedarikçiye borcumuz, negatif tedarikçideki alacağımızdır. Tutar ±1.000.000.000 TL arasında ve en fazla iki ondalıklı; açıklama en fazla 500 karakterdir. İlk kayıtta `expectedRevision: 0`; düzeltmede GET yanıtındaki ilgili rolün `revision` değeri kullanılır. Düzeltme tutarı mevcut devirden farklı olmalıdır.

Başarı ilk komutta `201`, aynı komut tekrarında `200`; eski sürüm `409 party_opening_changed`, aynı anahtarla farklı komut `409 party_opening_conflict`, geçersiz veri/rol/tarih `400`, yetki dışı istek `403`, başka işletmenin/olmayan carisi `404` döner. Employee ve Cashier erişemez.

`party_opening_balances`, ilgili `party_movements` fark hareketi ve `party_opening_outbox` aynı transaction içinde yazılır. Ortak işletme kilidi, rol başına sürüm ve belge numarası eşzamanlı kayıtları korur. Outbox başarısızsa hepsi geri alınır. Kayıtlar değiştirilemez; tenant filtreleri, FORCE RLS ve uygulamada yalnız SELECT/INSERT izinleri uygulanır. Satış ve alış raporları devir belgelerini ciroya/maliyete katmaz.

Migration: `AddPartyOpeningBalances`. `python3 scripts/dev-db.py migrate` ardından API yeniden başlatılır. Test: `python3 scripts/dev-db.py test`; arayüz: `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --party-openings-only`.

Müşteri devir kalemine tahsilat, [Toplu tahsilat](toplu-tahsilat.md) ekranından bağlanabilir. Devir, tahsil edilmiş toplamın altına indirilemez. Tedarikçi devrine ödeme ve avans mahsubu ayrı kapsamdır; mevcut tedarikçi ödemesi alış belgesine bağlı çalışmaya devam eder.

Blazor tarayıcı testi: `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --blazor-only`. Devir formu, düzeltme/sıfırlama/avans, rol ayrımı, sürüm çakışması, depolama hatası, kayıp yanıt sonrası yenileme ve aynı komutla tekrar, işletme izolasyonu, geçmiş sayfalama ve mobil görünüm bu akışa dahildir.
