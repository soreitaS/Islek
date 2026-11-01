# Dönemsel kârlılık özeti

Blazor’da **Giderler → Dönem özeti** üzerinden aynı rapor açılır. Tarih filtresi, kategori dağılımı ve tüm tutarlar mevcut API’den gelir. Yeni migration gerekmez. **Genel bakış → Dönem özeti** de aynı Blazor bileşenini açar.

İşletme sahibi **Genel bakış → Dönem özeti** veya **Giderler → Dönem özeti** ile açar. İlk görünüm bu ayın ilk günü–bugün aralığıdır. Başlangıç/bitiş tarihini değiştirip **Göster** düğmesine basın; **Tüm tarihler** sınırları kaldırır. Çalışan ekranı veya API’yi kullanamaz.

## Hesaplama

- Net satış = KDV hariç satış − KDV hariç ürün iadesi.
- Net satış maliyeti = satışlarda saklanan maliyet − iadelerle geri alınan özgün maliyet.
- Brüt kâr = net satış − net satış maliyeti.
- Toplam gider = ödenmiş işletme giderleri + POS komisyonları.
- Alış iadesi maliyet farkı = KDV hariç alış iadesi tutarı − stoktan çıkan ortalama maliyet.
- Dönem sonucu = brüt kâr + alış iadesi maliyet farkı − toplam gider.

Pozitif, negatif ve başa baş sonuç ayrı gösterilir. Dönem sonucu / net satış yüzdesi iki ondalığa yuvarlanır; net satış sıfır veya negatifse hesaplanmaz. Giderler kategori bazında tutar ve kayıt sayısıyla gösterilir. Toplamlar tüm dönem kayıtlarını kapsar; liste sayfası veya ilk 100 kayıt sınırı yoktur.

Örnek: 250 TL KDV hariç satış, 140 TL kayıtlı maliyet, 10 TL işletme gideri ve 2 TL POS komisyonu → 110 TL brüt kâr, 98 TL dönem sonucu (%39,20).

**Hesaplama esası:** Satışlar KDV hariçtir. İşletme giderleri ve POS komisyonları kayıtlı toplamlarıyla düşülür; bunların KDV’si ayrıca ayrıştırılmamıştır. Bu, mevcut kayıtlara dayalı operasyonel özettir; vergi sonrası net kâr veya resmî gelir tablosu değildir. Hizmetlerde kayıtlı satış maliyeti sıfırdır; kaydedilmemiş emek/giderler hesaplanmaz.

Tarih sınırları dahildir. Satış ve iadeler kendi işlem tarihleriyle, işletme giderleri ödeme tarihleriyle, komisyonlar POS aktarım tarihleriyle, alış iadesi farkları kendi iade tarihleriyle alınır. Kaydı sisteme girme zamanı kullanılmaz. Önceki dönemde satılan ürünün iadesi bu dönemde net satış ve maliyeti negatif yapabilir. Sonraki alışlar veya kart fiyatı değişiklikleri geçmiş satış maliyetini değiştirmez.

Tahsilat, müşteriye para iadesi, tedarikçi ödemesi, hesap açılışı, stok sayımı ve transfer anaparası ayrıca gelir/gider sayılmaz. Mal alımı doğrudan dönem gideri değildir; satılan ürünün kayıtlı maliyeti kullanılır. POS komisyonu kendi gider tablosundan bir kez alınır; transferdeki net banka girişi nedeniyle tekrar düşülmez. Ödenmiş işletme giderlerine aynı komisyon ayrıca elle girilmemelidir.

## API ve güvenlik

`GET /api/v1/tenants/{tenantId}/reports/profitability?from=2026-10-01&to=2026-10-31`

İki tarih de isteğe bağlıdır (2000–2100); ters aralık ve geçersiz tarihler 400 döndürür. Yanıt: `from`, `to`, `sales`, `businessExpenseAmount`, `businessExpenseCount`, `posCommissionAmount`, `posCommissionCount`, `expenseCategories`, `purchaseReturnAdjustment`, `totalExpenses`, `periodResult`, `periodResultMarginPercent`, `status` (`Profit`, `Loss`, `BreakEven`). `sales` mevcut satış raporunun mali toplamlarıyla aynı hesaplamayı kullanır. Boş dönemde tutarlar ve sayılar sıfır, kategoriler boş, oran null, durum `BreakEven` olur.

Aktif Owner üyeliği, EF işletme filtreleri ve PostgreSQL RLS uygulanır; yanıt `no-store` ile sunulur. Tüm bileşenler aynı Repeatable Read veritabanı görüntüsünden okunur. Rapor kayıt değiştirmez. Alış iadesi maliyet farkı için AddPurchaseReturns migration’ı uygulanmış olmalıdır.

## Doğrulama

`python3 scripts/dev-db.py test --filter ProfitabilityTests`: özgün satış/iade maliyeti, tarih sınırları, hizmet, farklı dönem iadesi, pozitif/negatif/boş sonuç, nakit hareketlerinin dışlanması, komisyonun tek sayılması, 120 satış/gider/komisyonla eksiksiz toplamlar, tenant izolasyonu ve API yetkileri.

`scripts/browser/smoke-ui.py`: Chrome masaüstü/telefon görünümü, aylık ve tüm tarih özeti, ayrı gün filtreleri, ters tarih düzeltme, boş dönem, hata sonrası tekrar deneme ve çalışandan gizleme. Testler geçici veritabanı kullanır.
