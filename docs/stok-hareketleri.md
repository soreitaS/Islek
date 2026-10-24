# Stok hareketleri

İşletme sahibi **Ürünler → Detay → Stok hareketleri** yolundan ürünün mal girişi, satış, satış iadesi ve stok sayımı satırlarını görebilir. Tarih, belge numarası, müşteri/tedarikçi, açıklama, giriş, çıkış ve hareket sonrası kalan miktar gösterilir. Ekran mevcut hareketleri okur; stok veya belge oluşturmaz. Hareket ekranı için ek migration gerekmez; sayım kayıtları için `AddStockCounts` uygulanmış olmalıdır; çalışan uygulamayı Rider’da **Stop → Run** ile yeniden başlatın.

## Kullanım

- **Ürün** seçicisinden stok kartını seçip **Göster** ile geçiş yapın. Seçici yüklenen ilk 100 kart içindeki stok ürünlerini listeler; hizmet kartları gösterilmez.
- Başlangıç ve bitiş tarihleri dahildir; biri boş bırakılabilir. **Tüm tarihler** seçilen ürünün tarih filtresini temizler.
- **Dönem başı stok**, başlangıç tarihinden önceki hareketlerin toplamıdır. **Dönem giriş** pozitif miktarlar, **dönem çıkış** negatif miktarların mutlak toplamıdır. **Dönem sonu stok = dönem başı + giriş − çıkış**.
- **Güncel stok**, tarih filtresinden bağımsız bütün hareketlerin toplamıdır; ürün kartındaki stokla aynı kaynaktan hesaplanır. Geçmiş bir tarih aralığının dönem sonu stoğundan farklı olabilir.
- Her stok satırı ayrı gösterilir. Aynı ürün bir belgenin iki satırında varsa belgede iki stok hareketi bulunur. Satış iadesinde özgün satış numarası da görünür.
- Liste işlem tarihi, UTC kayıt zamanı ve hareket UUID’siyle eskiden yeniye sıralanır. Sonradan geçmiş tarihli belge girilirse tarih içindeki yerine yerleşir. Bu yüzden tarihsel ara stok negatif görünebilir; gerçek satıştaki stok kontrolü ve maliyet hesabı kayıt sırasını kullanmaya devam eder.
- Sayfalar 50 hareket gösterir. **Önceki/Sonraki** ile devam edilir; önceki sayfanın stok miktarı sonraki sayfaya devreder. Dönem toplamları bütün dönemi kapsar; ilk 100 hareketle sınırlanmaz.
- Tarih aralığında hareket yoksa dönem başından devreden miktar korunur. Hiç hareketi olmayan stok kartında miktarlar sıfırdır.

Örnek: **10 adet giriş → 2 adet satış → 1 adet iade**, kalan stok **9 adet**. Yalnız satış gününü seçerseniz dönem başı 10, çıkış 2 ve dönem sonu 8 olur; iade daha sonraki gündeyse güncel stok yine 9 görünür. Tahsilat, müşteriye para iadesi ve tedarikçi ödemesi stok hareketi oluşturmaz.

Belge/cari bilgileri mevcut finansal erişim sınırları nedeniyle yalnızca **Owner** üyeliğine açıktır. Çalışan ürün kartındaki mevcut stok miktarını görebilir; hareket geçmişini okuyamaz. Hizmet kartında stok hareketleri düğmesi bulunmaz. Fiyat, maliyet ve vergi tutarı bu ekran/API sözleşmesinde yer almaz.

## HTTP sözleşmesi

`GET /api/v1/tenants/{tenantId}/products/{id}/stock-movements`

Aktif Owner üyeliği ve oturum gerekir. GET veri değiştirmez; CSRF ve Idempotency-Key istemez, yanıt önbelleğe alınmaz.

| Parametre | Açıklama |
| --- | --- |
| `from` | İsteğe bağlı başlangıç, `YYYY-MM-DD` |
| `to` | İsteğe bağlı bitiş, `YYYY-MM-DD` |
| `offset` | Atlanacak hareket sayısı; varsayılan 0, negatif olamaz |
| `limit` | Sayfa uzunluğu; varsayılan 50, en fazla 100 |

Yanıt ürün kimliği/kodu/adı/birimi; `openingQuantity`, `incomingTotal`, `outgoingTotal`, `closingQuantity`, `currentQuantity`, `pageOpeningQuantity`; `totalCount`, `offset`, `limit`, `hasMore` ve `entries` içerir.

Her hareket `movementId`, `documentId`, `documentLineId`, `documentNumber`, `type` (`GoodsReceipt`, `Sale`, `SaleReturn`, `StockCount`), `operationDate`, `recordedAtUtc`, isteğe bağlı `partyId`/`partyName`, `createdByUserId`, sayımda `recordedBy`, `reference`, `relatedSaleNumber`, işaretli `quantity`, pozitif `incoming`/`outgoing` ve birikimli `balance` taşır. Miktarlar ürün biriminde, en fazla dört ondalıktır. Müşteri/tedarikçi adı ve açıklama kaynak belge snapshot’ından alınır.

Geçersiz tarih/sayfalama veya hizmet kartı 400; bulunamayan/yabancı ürün 404; çalışan veya üyeliği olmayan kullanıcı 403; girişsiz istek 401 alır.

## Veri güvenilirliği ve doğrulama

Ürün, açılış, dönem toplamları, güncel stok ve sayfa aynı PostgreSQL Repeatable Read snapshot’ından okunur. Hareketler mevcut stok kayıtları üzerinden özgün mal girişi/satış/iade satırlarına işletme bileşik anahtarlarıyla bağlanır. EF filtreleri ve RLS bütün kaynaklarda uygulanır. Yeni tablo veya değişken stok alanı eklenmez; fiyat/maliyet alanları sorgu sonucuna alınmaz.

Gerçek PostgreSQL/API testleri çok satırlı giriş/satış/iade, giriş/çıkış/bakiye mutabakatı, ödeme hareketlerinin hariç tutulması, dahil tarih sınırları, boş dönem devri, güncel/tarihsel stok ayrımı, geçmiş tarihli belge, 100’den fazla hareket, eşit zaman damgasında kararlı sayfalama, hizmet kartı, tenant/Owner erişimi ve maliyet gizliliğini kapsar. Chrome testi masaüstü/telefon düzeni, ürün/tarih filtresi, boş ürün/dönem, geçersiz tarih, sunucu hatasından sonra yeniden deneme ve çalışan sınırını doğrular.

[Stok sayımı](stok-sayimi.md) cari bağlantısı olmayan pozitif/negatif/sıfır hareket oluşturur. Kaydeden ad ve gerekçe görünür. Sıfır fark sayımı da geçmişte yer alır; dönem giriş/çıkış toplamlarını değiştirmez.
