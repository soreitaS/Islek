# Satışa bağlı tahsilat ve kısmi ödeme

Blazor’da da `http://localhost:5289/sales` → **Detay → Tahsilat al** yolundan kullanılabilir. Yönteme uygun hesap seçimi, tahsilat geçmişi ve kayıp yanıt sonrası **Kaydı kontrol et / tekrar dene** aynı API ve işlem anahtarını kullanır. İlgili izni olan kasiyer yalnız kendi satışlarında işlem yapar. Bu taşıma yeni migration gerektirmez.

İşletme sahibi satış detayından nakit, kart veya banka yöntemiyle alınmış ödemeyi kaydeder. Bu kayıt banka transferi veya kart çekimi başlatmaz. Satışın toplamı sabit kalır; tahsil edilen tutar ve kalan borç hareketlerden türetilir. Stok değişmez.

## Arayüz

Yerel migration’ları `python3 scripts/dev-db.py migrate` ile uygulayın. Rider’da **İşlek API → Run** ile başlatın; önceden çalışıyorsa Stop → Run yapın.

1. **Satışlar → Detay → Tahsilat al** açın.
2. Tutarı, nakit/kart/banka yöntemini, tarihi ve isteğe bağlı açıklamayı girin.
3. **Tahsilatı kaydet** ile satış detayına dönersiniz. Tahsil edilen, kalan borç ve ödeme geçmişi görünür.
4. 240 TL’lik satışta 100 TL tahsilat → **100 TL tahsil edilen / 140 TL kalan**. Ürün stoğu 8 ise 8 kalır.
5. Kalan 140 TL’yi kaydedince borç sıfır olur; normal tahsilat düğmesi gizlenir. Geçmiş korunur.

Tutar pozitif ve en fazla iki ondalık olmalıdır. Kalan borcu aşan ödeme reddedilir; tutar sessizce azaltılmaz. Ürün iadesi sonrası müşteriye [geri ödeme kaydı](para-iadesi.md) hazırdır. Avans, toplu ödeme dağıtımı, hatalı tahsilatın ters kaydı ve kasa/banka hesap seçimi sonraki kapsamdır. [Cari ekstre](cari-ekstre.md) artık hazırdır. Tahsilat düzenleme/silme yoktur. Müşteri ve tedarikçi olan aynı caride alış borcu otomatik mahsup edilmez.

## API

`/api/v1/tenants/{tenantId}/sales/{saleId}/payments` aktif **Owner** üyeliği gerektirir.

- `GET`: `{ saleId, totalAmount, paidAmount, returnedAmount, adjustedTotalAmount, remainingAmount, refundDueAmount, refundedAmount, netPaidAmount, payments }` döner. Geçmiş işlem tarihi ve kayıt zamanına göre yeniden eskiye sıralıdır.
- `GET /{id}`: yalnızca o satışın tahsilat kaydı; yoksa 404.
- `POST`: oturum cookie’si, güncel `X-CSRF-TOKEN` ve UUID `Idempotency-Key` ister.

```json
{
  "accountId": "11111111-1111-1111-1111-111111111111",
  "amount": 100,
  "method": "Cash",
  "operationDate": "2026-10-19",
  "reference": "İlk ödeme"
}
```

Yöntem `Cash`, `Card`, `Bank` değerlerinden biridir. Tarih satış tarihinden önce ve 2100 yılından sonra olamaz. Açıklama en fazla 200 karakterdir. Müşteri ve satış numarası satış belgesinden alınır; istemci bu alanları gönderemez.

Yeni tahsilat 201 ve Location; aynı anahtar ve içerik 200 ile aynı tahsilatı döndürür. Aynı anahtar farklı satış/tutar/yöntem/tarih/açıklama ile gelirse 409’dur. Tahsilat anahtarı işletmenin tüm tahsilatlarında benzersizdir. Kalan borcu aşan ödeme 409 ve `code: "payment_exceeds_remaining"` döner; arayüz kalan borcu yenileyerek formu düzeltmeye izin verir. Geçersiz tutar/tarih/yöntem 400, yabancı/bulunamayan satış 404’tür.

Satış liste/detay yanıtlarında `paidAmount`, `returnedAmount`, `adjustedTotalAmount`, `remainingAmount` ve `refundDueAmount` güncel olarak hesaplanır. Satış oluşturma isteğinin eski anahtarla tekrarı aynı satışın güncel ödeme özetini döndürür; stok/cari satış hareketini tekrar oluşturmaz. `/sales/customer-balances`, satış, tahsilat ve iadelerin işaretli toplamını verir. [Satış iadesi](satis-iadesi.md) sonrası kalan borç azalır; fazla tahsilat geri ödenecek tutar olarak gösterilir.

## Veri güvenilirliği

- Ödeme, negatif cari hareketi ve `SalePaymentReceived.v1` outbox olayı tek transaction’dadır. Outbox dağıtıcısı henüz yoktur.
- Satış/alış/tahsilat/ürün iadesi/para iadesi ortak işletme kilidini kullanır. İki eşzamanlı tahsilat kalan borcu aşamaz. Başarısız işlem belge numarası tüketmez.
- `TH-yıl-sıra` numarası, satış/müşteri adı, tutar, yöntem, işlem tarihi, UTC kayıt zamanı ve kullanıcı izi saklanır. Kesinleşmiş belge ve hareket güncellenemez/silinemez; runtime rolünde yalnızca SELECT/INSERT vardır.
- Tüm yeni tablolar işletme filtresi ve zorunlu PostgreSQL RLS kullanır. Çalışan tahsilat yazamaz/okuyamaz.
- Yanıt kaybolduğunda arayüz anahtar, satış ve gövdeyi kullanıcı/işletmeye bağlı sessionStorage’da korur. Aynı sekmede yenileme ve yeniden deneme aynı komutu kullanır. Tam ödeme sonrasında bile **Tahsilat sonucunu kontrol et** düğmesi bu isteğin sonucunu doğrulayabilir. Otomatik yeniden deneme yoktur.

## Doğrulama

```sh
python3 scripts/dev-db.py test
python3 scripts/dev-db.py check-model
.local/browser-venv/bin/python scripts/browser/smoke-ui.py
```

Gerçek PostgreSQL testleri kısmi/tam ödeme, aynı istek, farklı içerik, fazla ödeme, eşzamanlı tahsilatlar, hassasiyet/tarih, stok sabitliği, outbox hatasında rollback, tenant RLS ve Owner/CSRF sınırlarını kapsar. Chrome testi 240 → 100 ödeme → 140 kalan → tam kapatma; yanıt kaybı/yenileme/güvenli tekrar ve telefon düzenini doğrular.

Yeni kayıtlarda `accountId` zorunludur. Ödeme yöntemine uygun kasa/banka/POS hesabı seçilir; hesap hareketi ve cari belge aynı işlemde kaydedilir. [Hesap bağlantısı ve geçiş kuralları](kasa-banka.md).

Yetki güncellemesi: Owner yanında, ilgili izni verilmiş Cashier kendi satışında bu işlemi yapabilir. Employee salt okunur kalır. Ayrıntılar: [Kasiyer yetkileri](kasiyer-yetkileri.md).

## Toplu tahsilat

[Toplu tahsilat](toplu-tahsilat.md), bir ödemeyi müşteri satışlarına ve devir kalemine dağıtır. Cari ekstre ve hesapta toplam bir kez görünür; satış tahsilat geçmişinde yalnız o satışa ayrılan pay yer alır.
