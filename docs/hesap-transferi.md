# Hesaplar arası transfer

Blazor’da **Kasa ve banka → Transfer yap** kullanılabilir. POS → banka komisyonu, net giriş, güncel hesaplar, açılış tarihleri ve güvenli tekrar aynı API kurallarıyla çalışır. Transfer belgesi ve hesap hareketleri Blazor içinde açılır. Yeni migration gerekmez.

İşletme sahibi **Kasa ve banka → Transfer yap** yolunu kullanır. Kaynak hesap, hedef hesap, tutar ve tarihi seçip açıklama girebilir. **Transferi kaydet** sonucunda transfer numarası ve iki hesap bilgisi gösterilir. Her iki hesabın **Detay → Hesap hareketleri → Transfer detayı** yolundan da aynı kayda ulaşılır.

Kasadan bankaya yatırma, bankadan kasaya çekme ve POS bakiyesini bankaya aktarma bu formdan kaydedilir. Komisyon sıfırsa kaynak tutarının tamamı hedefe girer. POS → banka yönünde [komisyon gideri](pos-komisyonu.md) girilebilir; hedefe komisyon sonrası net tutar geçer. Banka/POS işlemi başlatmaz; gerçekleşmiş aktarımın kaydıdır.

## Kurallar

- İki farklı hesap aynı işletmede ve aynı para biriminde olmalıdır. Şimdilik TRY kullanılır.
- Tutar pozitif, en fazla 1.000.000.000 TL ve iki ondalıklıdır.
- Tarih iki hesabın açılışından önce olamaz; üst sınır 2100-12-31’dir.
- Transfer, kaynak hesabın **işlem tarihine kadar** oluşmuş bakiyesini aşamaz. Banka/POS ödemelerinde eksi bakiyeye izin verilmesi, transfer yoluyla ilave eksi bakiye oluşturma izni değildir.
- Kaynak nakit kasaysa, sonraki günlerin kapanış bakiyeleri de eksiye düşmemelidir. Aynı gün için gün sonu toplamı esas alınır.
- Kaynak ve hedefte sırasıyla eksi/artı iki hareket, transfer belgesi ve outbox olayı tek işlemde kaydedilir. Herhangi bir kayıt başarısızsa tamamı geri alınır.
- Komisyon sıfırsa toplam hesap bakiyesi değişmez; komisyon varsa o tutar kadar azalır ve ayrı gider kaydı oluşur. Cari, stok, satış ve brüt kâr etkilenmez.
- Transfer kesinleştikten sonra bu aşamada düzenleme/silme yoktur. Kaydeden kullanıcı ve kayıt zamanı saklanır.

Hesap seçimleri bütün hesap sayfalarından yüklenir; ilk 50/100 hesapla sınırlanmaz. Aynı hesabın hedef olarak seçilmesi engellenir. Bir istek sonuçlanmadan bağlantı kesilirse anahtarı ve içeriği kullanıcı/işletme bazında oturum depolamasına kaydedilir. Sayfa yenilendikten sonra **Transfer yap → Kaydı kontrol et / tekrar dene** aynı aktarımın sonucunu doğrular. Kaynak bakiye bu ilk işlemle sıfırlanmış olsa da tekrar gönderim ikinci hareket oluşturmaz.

## API

`POST /api/v1/tenants/{tenantId}/account-transfers`

```json
{
  "sourceAccountId": "11111111-1111-1111-1111-111111111111",
  "targetAccountId": "22222222-2222-2222-2222-222222222222",
  "amount": 100,
  "operationDate": "2026-10-19",
  "description": "Kasadan bankaya yatırılan"
}
```

Owner üyeliği, oturum, CSRF başlığı ve UUID `Idempotency-Key` zorunludur. Yeni kayıt 201; aynı anahtar/içerik 200. Hesap, tutar, tarih veya açıklaması farklı bir içerikle aynı anahtar kullanılırsa 409 döner. Açıklama boşsa “Hesaplar arası transfer” olur; en fazla 500 karakterdir. Ondalık tutar hash için normalize edilir.

Yetersiz kaynak bakiyesi 409 `insufficient_transfer_balance`; sonraki gün nakit açığı 409 `insufficient_cash`; alan, hesap veya tarih hatası 400. Başka işletmenin hesabı kullanılamaz. `GET /api/v1/tenants/{tenantId}/account-transfers/{id}` transferi ve kullanıcı izini döndürür; başka işletmenin transferi 404, çalışan erişimi 403’tür. GET yanıtı no-store’dur.

Hesap hareketlerinde kaynak `TransferOut`/`TransferIn`, tutar eksi/artı ve `transferId` ortak belge kimliğidir. Mevcut hesap hareketi sayfalaması transferleri de kapsar. Belge numarası işletme/yıl bazında `HF-2026-000001` biçimindedir.

## Veri ve testler

`AddAccountTransfers`: `account_transfers`, `transfer_outbox` ve mevcut hesap hareketine iki kaynak FK alanı ekler. Yeni tablolarda işletme filtresi, FORCE RLS ve yalnızca SELECT/INSERT çalışma yetkisi vardır. Hareketlerin belge/kaynak veya hedef hesap eşleşmesi bileşik FK ile, tekillikleri indekslerle, yönleri kaynak/işaret kısıtıyla korunur. Tüm finansal işlemler aynı işletme işlem kilidini kullanır.

`python3 scripts/dev-db.py test --filter AccountTransfer`: kasa/banka/POS yönleri, toplam bakiyenin korunması, tekrar, iki eşzamanlı transfer, geçmiş tarih bakiyesi, sonraki gün kasa açığı, rollback, yanlış hesap FK’si, yetki/CSRF, işletme izolasyonu ve geçersiz tutarlar. Chrome testi komisyonsuz aktarım, iki hesapta aynı belge, kullanıcı izi, mobil görünüm ve kayıp yanıt sonrası tekrar gönderimi doğrular. Test verileri geçici veritabanında tutulur.
