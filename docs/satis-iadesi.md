# Satış iadesi

Blazor’da `http://localhost:5289/sales` → **Detay → Ürün iadesi** açılır. İade edilebilir miktarlar güncel olarak okunur; satıştaki satır numarası aynı ürünün farklı satırlarını ayırır. Geçmiş ve sonucu belirsiz isteği aynı komutla kontrol etme desteklenir. İşletme sahibi veya kendi satışında iade izni olan kasiyer kullanır. Bu taşıma yeni migration gerektirmez.

Rider’da çalışan uygulamayı **Stop → Run** ile yeniden başlatın. Yeni veritabanlarında `python3 scripts/dev-db.py migrate` çalıştırılır; geliştirme veritabanına `AddSaleReturns` uygulanır.

1. **Satışlar → Detay → Ürün iadesi** açın.
2. Geri alınan satırların miktarını, iade tarihini ve nedenini girin. Seçilmeyen miktarlar sıfır kalır.
3. **İadeyi kaydet** sonrası stoklu ürünler stoğa eklenir; müşteri borcu KDV dahil iade tutarı kadar azalır. Hizmet satırı iade edilebilir, stok hareketi oluşturmaz.
4. Satış detayında iade edilen miktarlar, iade geçmişi, kalan borç ve **Müşteriye geri ödenecek** tutar görünür. **Cariler → Detay → Cari ekstre** içinde iade alacak hareketi olarak yer alır.

Örnek: 10 ürün girişinden 2 adet × 120 TL satış → stok 8, borç 240 TL. Bir ürün iadesi → stok 9, borç 120 TL. Önceden 240 TL tahsil edilmişse kalan borç 0, müşteriye geri ödenecek 120 TL olur. Para iadesi ayrı işlemdir; satış detayından [Para iadesi yap](para-iadesi.md) ile gerçekleşen geri ödeme kaydedilebilir. Ürün iadesi kaydı banka/kart iadesi başlatmaz. Tahsilat geçmişi korunur. Başka satışlarla veya tedarikçi borcuyla otomatik mahsup yapılmaz.

## Kurallar

- İade yalnızca özgün satış satırından yapılır. Aynı ürün farklı fiyatlarla satılmışsa ilgili satış satırı seçilir. Güncel ürün kartının fiyatı kullanılmaz; istemciden fiyat, KDV, müşteri veya maliyet alınmaz.
- Miktar pozitif, en fazla dört ondalıklı ve önceki iadeler düşüldükten sonra kalan satış miktarı kadar olmalıdır. Bir iade içinde aynı satış satırı tekrar edemez. En fazla 100 satır kabul edilir.
- Tarih satış tarihinden önce olamaz ve 2100 yılını aşamaz. İade nedeni zorunlu ve en fazla 500 karakterdir.
- Satışın net tutar, KDV ve maliyet toplamları kümülatif miktara göre iki ondalıkla paylaştırılır. Son iade kalan kuruşları da tersler; tam iade özgün toplamları tam olarak karşılar.
- Stoğa giriş özgün satışın maliyetiyle yapılır. Sonradan farklı maliyetle alış yapılması iadenin özgün maliyetini değiştirmez. Stok maliyeti mevcut hareketlerden, kayıt sırasına göre türetilir.
- İade belgesi `IA-yıl-sıra` numarası, kullanıcı ve UTC kayıt zamanı taşır. Özgün satış ve kesinleşmiş iade güncellenmez/silinmez.

## API

`/api/v1/tenants/{tenantId}/sales/{saleId}/returns` aktif **Owner** üyeliği gerektirir.

- `GET`: `returns` geçmişi ve `returnableLines` içinde `saleLineId`, `returnedQuantity`, `returnableQuantity` döner.
- `GET /{id}`: bu satışa ait tek iade; yoksa 404.
- `POST`: oturum, güncel `X-CSRF-TOKEN` ve UUID `Idempotency-Key` ister.

```json
{
  "operationDate": "2026-10-19",
  "reason": "Ambalaj hasarı",
  "lines": [{ "saleLineId": "SATIS_YANITINDAKI_LINES_ID", "quantity": 1 }]
}
```

Yeni kayıt 201 ve Location; aynı anahtar/içerik 200 ile aynı belgeyi döndürür. Satış tamamen iade edilmiş olsa da önceki başarılı istek tekrar doğrulanabilir. Farklı içerikle aynı anahtar 409; fazla miktar 409 ve `code: "return_exceeds_quantity"`; geçersiz satır/tarih/miktar 400; bulunamayan veya yabancı işletmenin satışı 404 döner. Çalışan 403, girişsiz istek 401 alır. Yanıtlarda maliyet alanları yoktur.

Satış liste/detay ve tahsilat özetleri `returnedAmount`, `adjustedTotalAmount`, `refundDueAmount`, `refundedAmount`, `netPaidAmount` alanlarını içerir:

```
adjustedTotalAmount = totalAmount - returnedAmount
netPaidAmount = paidAmount - refundedAmount
remainingAmount = max(0, adjustedTotalAmount - netPaidAmount)
refundDueAmount = max(0, netPaidAmount - adjustedTotalAmount)
```

Yeni tahsilat iade sonrası kalan borcu aşamaz. Müşteri bakiyesi satış + tahsilat + iade hareketlerinin işaretli toplamıdır; negatif değer müşteriye borcunuzu gösterir.

## Veri güvenilirliği ve doğrulama

Belge, satırlar, stok hareketleri, negatif cari hareketi ve `SaleReturned.v1` outbox olayı tek PostgreSQL transaction’ında yazılır. İade, satış, alış ve tahsilat ortak işletme kilidini kullanır; eşzamanlı iadeler kalan miktarı aşamaz. Outbox dağıtıcısı henüz yoktur. Üç yeni tabloda EF işletme filtresi ve zorunlu RLS vardır; uygulama rolü yalnızca SELECT/INSERT yapabilir. Bileşik FK’ler özgün satış, satır, ürün, müşteri ve işletme ilişkilerini korur.

Belirsiz yanıt durumunda arayüz anahtar/gövde/satış bilgisini aynı sekmenin sessionStorage alanında kullanıcı ve işletmeye göre saklar. Sayfa yenilense ve tüm ürünler iade edilmiş olsa da **İade sonucunu kontrol et** önceki komutu güvenle tekrarlar. Fazla miktar hatasında form yerine güncel satış detayı açılır. Otomatik yeniden deneme yapılmaz.

Gerçek PostgreSQL testleri kısmi/tam iade, kuruş/maliyet paylaştırma, aynı ürünün farklı fiyatlı satırları, yeni alış sonrası özgün maliyet, tahsilat sınırı/geri ödeme, eşzamanlı iade/tahsilat, outbox hatasında tam rollback, tenant RLS, yetki ve CSRF kontrollerini kapsar. Chrome testi masaüstü/telefon formu, fazla miktar, stok artışı, ekstre ve yanıt kaybından sonra tam iadenin güvenli tekrarını doğrular.

Yetki güncellemesi: Owner yanında, ilgili izni verilmiş Cashier kendi satışında bu işlemi yapabilir. Employee salt okunur kalır. Ayrıntılar: [Kasiyer yetkileri](kasiyer-yetkileri.md).
