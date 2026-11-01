# Müşteriye para iadesi kaydı

Blazor’da da `http://localhost:5289/sales` → **Detay → Para iadesi yap** kullanılabilir. Güncel geri ödenecek tutar, en erken geri ödeme tarihi, yöntemle uyumlu hesap seçimi ve geri ödeme geçmişi desteklenir. Kayıp yanıtta aynı komutla **Kaydı kontrol et / tekrar dene** yapılır. İşletme sahibi veya kendi satışında geri ödeme izni olan kasiyer kullanır. Bu taşıma yeni migration gerektirmez.

İşletme sahibi müşteriye yaptığı geri ödemeyi **Satışlar → Detay → Para iadesi yap** yolundan kaydeder. Bu işlem banka transferi veya kart iadesi başlatmaz. Stok değişmez; ürün iadesi ayrı belgedir. Tahsilat ve ürün iadesi geçmişi korunur.

Yerel migration’lar `python3 scripts/dev-db.py migrate` ile uygulanır. Rider’da **İşlek API → Run**, çalışıyorsa **Stop → Run** kullanılır.

## Deneme

1. 240 TL’lik satışı tahsil edin ve ürünlerin tamamını iade alın. **Müşteriye geri ödenecek: 240 TL** görünür.
2. Satış detayından **Para iadesi yap** açın. 100 TL, nakit/kart/banka, tarih ve isteğe bağlı açıklamayı girin.
3. **Para iadesini kaydet** sonrası **Geri ödenen: 100 TL**, **Müşteriye geri ödenecek: 140 TL** görünür. Stok aynı kalır.
4. Kalan 140 TL geri ödemeyi kaydedince geri ödenecek tutar sıfır olur; normal ödeme düğmesi gizlenir. **Para iadesi geçmişi** korunur.
5. Cari ekstrede para iadesi **borç (+)** hareketidir; müşteriye borcunuzu azaltır. Sadece bu işlemleri olan müşteri bakiyesi sıfırlanır. Aynı carinin tedarikçi borcu otomatik mahsup edilmez.

Geri ödeme pozitif ve en fazla iki ondalıklı olmalıdır. İade sonrası fazla tahsilat oluşmamış satıştan geri ödeme yapılamaz. Tutar satışa ait geri ödenecek tutarı aşamaz; sessizce azaltılmaz. Tarih bu satıştaki en son tahsilat ve ürün iadesi tarihlerinden önce olamaz; üst sınır 2100-12-31’dir. Açıklama en fazla 200 karakterdir. Kesinleşmiş geri ödeme güncellenmez/silinmez. Kasa/banka hesapları, ödeme sağlayıcısıyla gerçek transfer ve geri ödeme ters kaydı sonraki kapsamdır.

## Bakiyeler

Satış liste/detay, tahsilat özeti ve geri ödeme geçmişi aynı türetilmiş alanları kullanır:

```
paidAmount = özgün tahsilatların toplamı
refundedAmount = kaydedilen geri ödemelerin toplamı
netPaidAmount = paidAmount - refundedAmount
adjustedTotalAmount = totalAmount - returnedAmount
remainingAmount = max(0, adjustedTotalAmount - netPaidAmount)
refundDueAmount = max(0, netPaidAmount - adjustedTotalAmount)
```

Geri ödeme sonrası yeni tahsilat sınırı da net tahsilata göre hesaplanır. Ürünlerin yarısı iade edilip doğan alacak kapatıldıktan sonra kalan ürünler iade edilirse sadece yeni doğan alacak geri ödenebilir. Eski tahsilat veya iade toplamları değiştirilmez. `/sales/customer-balances` satış + tahsilat + ürün iadesi + para iadesi hareketlerinin işaretli toplamıdır.

## API

`/api/v1/tenants/{tenantId}/sales/{saleId}/refunds` aktif **Owner** üyeliği gerektirir.

- `GET`: satışın ödeme özeti, `minimumRefundDate` ve `refunds` geçmişi. Geçmiş işlem tarihi/kayıt zamanı sırasıyla yeniden eskiye gösterilir; yanıt aynı PostgreSQL snapshot’ından okunur.
- `GET /{id}`: yalnızca o satışın geri ödeme belgesi; yoksa 404.
- `POST`: oturum cookie’si, güncel `X-CSRF-TOKEN` ve UUID `Idempotency-Key` ister.

```json
{
  "accountId": "11111111-1111-1111-1111-111111111111",
  "amount": 100,
  "method": "Bank",
  "operationDate": "2026-10-19",
  "reference": "Havale ile geri ödendi"
}
```

Yöntem `Cash`, `Card` veya `Bank` olmalıdır. Müşteri/satış bilgileri özgün satıştan alınır; istemci bunları gövdede gönderemez. Yanıtta maliyet veya istek özeti yoktur.

Yeni kayıt 201 ve Location döndürür. Aynı anahtar ve içerik, borç tamamen kapansa bile 200 ile aynı belgeyi döndürür. Farklı içerikle aynı anahtar 409; fazla tutar 409 ve `code: "refund_exceeds_due"`; geçersiz tutar/tarih/yöntem 400; yabancı veya bulunamayan satış 404 döner. Çalışan 403, girişsiz istek 401 alır.

## Veri güvenilirliği

Geri ödeme, pozitif cari hareketi ve `SaleRefundRecorded.v1` outbox olayı tek PostgreSQL transaction’ında oluşur. Stok hareketi oluşturulmaz. `PO-yıl-sıra` numarası, müşteri/satış adı, kullanıcı ve UTC kayıt zamanı saklanır. Outbox dağıtıcısı henüz yoktur.

Satış, alış, tahsilat, ürün iadesi ve para iadesi aynı işletme transaction kilidini kullanır. Eşzamanlı geri ödemeler mevcut alacağı aşamaz. `sale_refunds` ve `refund_outbox` tablolarında EF işletme filtresi, zorunlu PostgreSQL RLS ve SELECT/INSERT runtime yetkisi vardır. Bileşik FK’ler işletme/satış/müşteri ve kullanıcı üyeliğini korur. Migration eski belgeleri değiştirmez.

Yanıt kaybolduğunda arayüz anahtar, satış ve gövdeyi kullanıcı/işletmeye bağlı sessionStorage’da korur. Sayfa yenilense ve geri ödenecek tutar sıfırlansa bile **Para iadesi sonucunu kontrol et** önceki komutu tekrar doğrular. Önceden belirsiz olan isteğin tekrarında CSRF gibi işlem öncesi bir hata alınması anahtarı silmez. İş kuralı hatasıyla fazla ödeme reddedildiğinde güncel satış detayı açılır. Otomatik tekrar yapılmaz.

Gerçek PostgreSQL/API testleri kısmi/tam kapatma, yeni ürün iadesi sonrası ek alacak, tahsilatsız/iadesiz satışın reddi, eşzamanlı geri ödemeler, idempotency, outbox hatasında tam rollback, stok sabitliği, tarih/hassasiyet, cari ekstre, tenant RLS, CSRF ve Owner sınırlarını doğrular. Chrome testi masaüstü/telefon formu, fazla tutar ve yanıt kaybı/yenileme/işlem öncesi hata sonrası güvenli tekrarı kapsar.

Yeni kayıtlarda `accountId` zorunludur. Ödeme yöntemine uygun kasa/banka/POS hesabı seçilir; hesap hareketi ve cari belge aynı işlemde kaydedilir. [Hesap bağlantısı ve geçiş kuralları](kasa-banka.md).

Yetki güncellemesi: Owner yanında, ilgili izni verilmiş Cashier kendi satışında bu işlemi yapabilir. Employee salt okunur kalır. Ayrıntılar: [Kasiyer yetkileri](kasiyer-yetkileri.md).
