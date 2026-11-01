# İşletme giderlerini kaydetmek

Blazor’da `http://localhost:5289/expenses` → **Giderler** kullanılabilir. Liste/filtre, gider kaydı, formdan hesap açılışı, detay, POS komisyonları ve dönem özeti Blazor içindedir. Yeni migration gerekmez; yalnız işletme sahibine açıktır.

Rider’da İşlek API’yi Run ile açın. İşletme sahibi sol menüden **Giderler → Gider ekle** yolunu kullanır. Kategori, açıklama, ödemenin çıktığı kasa/banka hesabı, ödenen tutar ve ödeme tarihi girilir. Belge/referans isteğe bağlıdır. **Gideri kaydet** sonrasında belge numarası, hesap, tutar ve kaydeden kullanıcı görünür.

Kategoriler: Kira, Elektrik, Su, İnternet, Kargo, Personel, Bakım, Diğer. Bu aşamada kategoriler sabittir. Hesap seçimleri bütün hesap sayfalarından yüklenir; POS hesapları seçime dahil edilmez. Hesap yoksa Hesap oluştur düğmesi kullanılabilir.

## Davranış

- Bu aşama **ödenmiş giderler** içindir. Gider ve ödeme tarihi aynıdır; bekleyen fatura/borç, taksit ve ayrı ödeme planı oluşturulmaz.
- Tutar pozitif, en fazla 1.000.000.000 TL ve iki ondalıklıdır. Para birimi TRY’dir. Ödenen toplam tutar kaydedilir; KDV ayrıştırılmaz.
- Tarih hesabın açılışından önce olamaz; üst sınır 2100-12-31’dir.
- Tutar seçilen hesaptan tek eksi hareketle düşer. Nakit kasada güncel veya herhangi bir sonraki günün kapanış bakiyesi eksiye düşemez. Aynı gün için gün sonu toplamı esas alınır. Banka eksi bakiyeye geçebilir; mevcut banka ödemesi politikası korunur.
- Gider belgesi, hesap hareketi ve outbox olayı tek işlemde kesinleşir. Herhangi bir kayıt hatası tamamını geri alır. Kesinleşmiş giderler bu aşamada düzenlenemez/silinemez.
- Gider numarası işletme/yıl bazında `GD-2026-000001` biçimindedir. Açıklama, hesap adı/kodu, referans, kaydeden ve kayıt zamanı saklanır.
- Cari ve stok hareketi oluşmaz. Mevcut satış/brüt kâr raporu değişmez; giderleri içeren dönemsel kârlılık özeti ayrı adımdır.

POS komisyonları kendi ekranında otomatik kaydedilir. **Giderler** listesi elle kaydedilen işletme giderlerini gösterir; POS kesintilerini tekrar buraya girmeyin. Üstteki POS komisyonları düğmesi ilgili gider ekranını açar.

## Liste ve tekrar gönderim

Giderler ilk açılışta ay başı–bugün aralığıyla listelenir. Tarih ve kategori seçip Göster’e basın. **Tüm kayıtlar** tarih/kategori sınırlarını kaldırır. Liste 50’şer kayıtla sayfalanır; gösterilen toplam tüm filtrelenmiş kayıtları kapsar. Yeni gider detayından veya **Kasa ve banka → hesap Detay → Hesap hareketleri → Gider detayı** yolundan belge açılır.

Bağlantı sonucu belirsizse tutar ve işlem anahtarı kullanıcı/işletme bazında oturum depolamasında saklanır. Sayfa yenilenip **Gider ekle → Kaydı kontrol et / tekrar dene** ile aynı işlemin sonucu doğrulanır. İlk kayıt kasayı boşaltmış olsa da aynı istek ikinci kez düşülmez. Yetersiz bakiye reddinde kayıt oluşmaz; form güncellenip yeni istek gönderilebilir.

## API

- `GET /api/v1/tenants/{tenantId}/business-expenses?from=2026-10-01&to=2026-10-31&category=Rent&offset=0&limit=50`
- `GET /api/v1/tenants/{tenantId}/business-expenses/{id}`
- `POST /api/v1/tenants/{tenantId}/business-expenses`

```json
{
  "accountId": "11111111-1111-1111-1111-111111111111",
  "category": "Rent",
  "amount": 5000,
  "operationDate": "2026-10-20",
  "description": "Ekim ayı mağaza kirası",
  "reference": "KIRA-2026-10"
}
```

Kategori değerleri `Rent`, `Electricity`, `Water`, `Internet`, `Shipping`, `Personnel`, `Maintenance`, `Other`. Açıklama 500, referans 200 karakterle sınırlıdır. POST oturum, Owner üyeliği, CSRF ve UUID `Idempotency-Key` gerektirir. Yeni kayıt 201; aynı anahtar/içerik 200; aynı anahtar farklı içerik 409. Tutar hash için normalize edilir; açıklama/referans kenar boşlukları temizlenir. Geçersiz alan/hesap/tarih 400; yetersiz kasa 409 `insufficient_cash` döndürür.

Liste tarihleri isteğe bağlı ve dahildir (2000–2100); kategori isteğe bağlıdır. `offset >= 0`, `limit` 1–100 (varsayılan 50). Yanıt: `from`, `to`, `category`, `totalAmount`, `totalCount`, `offset`, `limit`, `hasMore`, `entries`. Boş dönemde toplam sıfırdır. Sayfa ve toplam aynı Repeatable Read görüntüsünden okunur. Yanıtlar no-store’dur; çalışan listeye, detaya veya yazmaya erişemez. Başka işletmenin gideri 404’tür.

## Veri ve doğrulama

`AddBusinessExpenses`, `business_expenses` ve `expense_outbox` tablolarını, hesap hareketine `expense_id` alanını ekler. Yeni tablolarda işletme filtresi, FORCE RLS, SELECT/INSERT yetkisi vardır. Hesap/gider/işletme bileşik FK’si yanlış hesaba hareket yazılmasını; tekil gider hareketi indeksi mükerrer düşümü; kaynak/işaret kısıtı eksi gider hareketini korur. Tüm finansal işlemler aynı işletme işlem kilidini kullanır.

`python3 scripts/dev-db.py test --filter BusinessExpense`: tutar/kategori/tarih/hesap kuralları, nakit geçmiş bakiye kontrolü, banka eksi bakiye, güvenli tekrar, eşzamanlılık, rollback, FK, RLS, yetki/CSRF ve 120 giderle tarih/kategori sayfalaması. Chrome testi kasa/banka gideri, kayıp yanıt sonrası yenileyip doğrulama, filtre/toplamlar, hesap hareketinden detay, XSS metni ve masaüstü/telefon görünümünü kapsar. Örnek senaryo tarihi tarayıcı testinde sabitlenir; gerçek veriler geçici veritabanında tutulur.
