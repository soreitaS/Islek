# Mal girişi

Blazor’da `http://localhost:5289/receipts` → **Mal girişleri → Mal girişi** kullanılabilir. Liste, arama, çok satırlı form, belge detayı ve mevcut ödeme/iade geçmişleri taşındı. Menü ve URL işletme sahibine açıktır. Ürün/tedarikçi seçenekleri tüm sayfalardan yüklenir; alış fiyatı elle girilir. Kayıp yanıtta **Mal girişi sonucunu kontrol et** aynı işlem anahtarıyla devam eder. Bu taşıma yeni migration gerektirmez. Tedarikçi ödeme, alış iadesi ve tedarikçiden para iadesi formları da Blazor’dadır; alış işlemleri için eski arayüze geçiş gerekmez.

İşletme sahibi tedarikçiden aldığı stok ürünlerini çok satırlı kaydedebilir. Stok artışı, KDV dahil tedarikçi borcu ve olay kaydı tek PostgreSQL transaction’ında oluşur. Çalışan stok miktarını görebilir; alış fiyatına, mal girişlerine ve tedarikçi borcuna erişemez.

## Arayüzden deneme

Mevcut API’yi durdurup migration ve uygulamayı çalıştırın:

```sh
python3 scripts/dev-db.py start
python3 scripts/dev-db.py migrate
python3 scripts/dev-db.py run-api
```

[http://localhost:5289](http://localhost:5289) adresinde işletmenizi açın:

1. **Ürünler** bölümünde stok türünde ürün oluşturun. Karttaki fiyat satış fiyatıdır; mal girişi alış fiyatını değiştirmez.
2. **Cariler** bölümünde **Tedarikçi** işaretli cari oluşturun.
3. **Mal girişleri → Mal girişi** açın, tedarikçi ve ürünü seçin.
4. Miktarı **10**, birim alış fiyatını **100**, KDV’yi **20**, fiyat tercihini **KDV hariç** bırakın. İşlem tarihi ve isteğe bağlı belge numarasını girin. Gerekiyorsa satır ekleyin.
5. Kaydedin. Kayıt detayında net **1.000 TL**, KDV **200 TL**, toplam borç **1.200 TL** görünür. Ürün listesinde stok **10**, cari detayında tedarikçiye borcunuz **1.200 TL** olur (öncesinde hareket yoksa).
6. Yenileyin: stok/borç korunur. İkinci gerçek mal girişi farklı belge olarak eklenir.

Bu adım tüm alışları veresiye kaydeder. Mal girişi detayından [kısmi/tam tedarikçi ödemesi](tedarikci-odemesi.md) kaydedilebilir. Vade ve alış iadesi/ters kayıt sonraki geliştirmelerdir. [Cariye satış](satis.md) ve stok düşümü artık hazır. Kesinleşmiş kayıt için düzenleme/silme arayüzü yoktur. Kayıt resmi fatura/e-belge oluşturmaz.

## HTTP sözleşmesi

Tüm yollar `/api/v1/tenants/{tenantId}/goods-receipts` altında, aktif **Owner** üyeliğiyle çalışır.

- `GET ?limit=100`: son kayıtlar ve satırları, limit 1–100.
- `GET /{id}`: kayıt detayı ve güncel `paidAmount`/`remainingAmount`; mevcut işletmede yoksa 404.
- `GET /supplier-balances`: `{ partyId, payable }` listesi. Pozitif tutar işletmenin tedarikçiye borcudur. Hareketi olmayan cari listede yoktur; borcu sıfırdır.
- `POST`: cookie + güncel `X-CSRF-TOKEN` + UUID biçiminde `Idempotency-Key` başlığı gerektirir.

```json
{
  "supplierId": "tedarikçi-uuid",
  "operationDate": "2026-10-18",
  "reference": "IRS-001",
  "lines": [
    { "productId": "ürün-uuid", "quantity": 10, "unitPrice": 100,
      "taxRate": 20, "priceMode": "TaxExclusive" }
  ]
}
```

Yeni kayıt 201 ve Location döner. Aynı işletmede aynı anahtar ve aynı içerik 200 ile aynı belgeyi döndürür; `paidAmount`/`remainingAmount` güncel hesaplanır. Anahtar farklı içerikle kullanılırsa 409 döner. Ondalıkların sonda sıfır farkları aynı kabul edilir; satır sırası içerik parçasıdır. İstemci aynı komut için anahtarı değiştirmemelidir. Başka işletme aynı UUID’yi bağımsız kullanabilir.

Miktar 0’dan büyük ve en fazla 1.000.000, alış fiyatı 0–1.000.000.000; ikisi en fazla dört ondalıktır. KDV 0–100 ve en fazla iki ondalıktır. 1–100 satır ve 2000–2100 işlem tarihi kabul edilir. Hizmet, başka işletmeye ait ürün/tedarikçi ve müşteri rolüyle sınırlı cari reddedilir. Aynı ürün birden fazla satırda farklı fiyatlarla bulunabilir.

## Kayıt ve hesaplama

- TRY kullanılır. Satır bazında iki ondalık, AwayFromZero yuvarlama uygulanır; belge toplamları yuvarlanmış satırların toplamıdır. Dahil fiyatın toplamı korunur.
- Tedarikçi adı/kodu, ürün adı/kodu/birimi, alış fiyatı, miktar ve KDV kayıt anında saklanır. Kart adının/satış fiyatının sonraki değişikliği geçmiş belgeyi değiştirmez.
- Stok miktarı `stock_movements.quantity` toplamıdır; ürün listesi/tek kart API’sinde `stockQuantity` olarak döner. Hizmette null’dır. `net_cost` indirilebilir KDV hariç giriş bedelidir. Satışta negatif miktar ve negatif maliyet hareketi eklenir; stok ve değer bu hareketler dahil hesaplanır.
- Cari hareketinde negatif tutar işletmenin cariye borcunu ifade eder; alış kaynaklı tedarikçi borcu, mal girişi ve tedarikçi ödeme hareketleri toplamının ters işaretidir; satış kaynaklı müşteri borcu ayrı gösterilir. Satışa bağlı [müşteri tahsilatı](tahsilat.md) hazırdır; [tedarikçiye ödeme](tedarikci-odemesi.md) da hazırdır.
- `MG-yıl-sıra` numarası işletme/yıl bazında, aynı işletmenin mal girişlerini sıralayan transaction advisory lock altında tahsis edilir. Eşzamanlı tekrarlar ikinci belge/hareket üretmez. Geri alınan işlem numara tüketmez.
- Transaction içinde `GoodsReceived.v1` olayı outbox tablosuna eklenir. Haricî gönderim veya arka plan dağıtıcısı henüz yoktur.
- Başlık, satırlar ve hareketler eklenebilir; uygulama rolü bunları güncelleyemez/silemez. Finansal düzeltmeler için bağlantılı ters belge ayrıca geliştirilecektir.

Arayüz belirsiz bağlantı/sunucu hatasında anahtarı ve gövdeyi bellekte/sessionStorage’da kullanıcı ve işletmeye göre tutar. Tekrar kaydetme, pencereyi yeniden açma veya aynı sekmeyi yenileme aynı komutu kullanır. İstek otomatik tekrarlanmaz. Aynı sekmede ikinci eşzamanlı mal girişi açılmaz; önce önceki sonucun doğrulanması gerekir. Bilinen doğrulama hatasından sonra alanlar düzeltilebilir. Formdaki toplam tahmindir; kesin hesap sunucuda yapılır. Listeler/seçiciler ilk 100 kartla sınırlıdır.

## Doğrulama

```sh
python3 scripts/dev-db.py test
python3 scripts/dev-db.py check-model
.local/browser-venv/bin/python scripts/browser/smoke-ui.py
```

Testler geçici veritabanlarında gerçek RLS ve uygulama rolüyle çalışır. Tekrarlı/eşzamanlı kayıt, benzersiz numara, çoklu fiyat, borç/stok toplamları, snapshot, hassasiyet, tenant sınırı, maliyet yetkisi ve cari hareketine enjekte edilen hata sonrası tüm transaction’ın geri alınması kapsanır. Chrome testi masaüstü/telefon mal girişi, detay, stok ve borç görünümünü doğrular.
