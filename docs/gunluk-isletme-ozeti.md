# Günlük işletme özeti

Durum: **A1 — Günlük işletme özeti tamamlandı; yerel teknik paket kabulü geçti.** Güncel tam test paketi 327/327 ve iki odaklı Chrome akışı başarılı. Sıradaki paket A2 müşteri bazlı güncel alacak yaşlandırmadır.

Bu belge [A1 takip listesindeki](../Islek.Tests/roadmap/README.md) günlük özetin hesaplama, API ve Blazor kullanımını tanımlar. Günlük özet mevcut Genel Bakış içinde yalnız işletme sahibine gösterilir.

## 1. Kart adları ve tutar sözleşmesi

İlk sürümde beş ana kart bulunur. Satış kartları KDV hariç; tahsilat ve para çıkışı kartları gerçekten kaydedilen ödeme tutarlarıdır. Her kartta bu esas açıkça görünür.

| Kart başlığı | API alanı | Hesaplama | Görünür açıklama |
| --- | --- | --- | --- |
| Bugünkü satış | `salesNetAmount` | Seçilen gündeki satış satırlarının `NetAmount` toplamı | KDV hariç · İskonto sonrası |
| Bugünkü satış iadesi | `returnsNetAmount` | Seçilen gündeki satış iadesi satırlarının `NetAmount` toplamı | KDV hariç · Ürün/hizmet iadesi |
| Bugünkü net satış | `netSalesAmount` | `salesNetAmount − returnsNetAmount` | KDV hariç · Satış eksi satış iadesi |
| Bugünkü müşteri tahsilatı | `customerCollectionAmount` | Bağımsız satış tahsilatları + toplu tahsilat belgeleri | Nakit + kart/POS + banka · Para iadeleri düşülmeden |
| Bugünkü para çıkışları | `moneyOutAmount` | Müşteriye para iadesi + tedarikçiye ödeme + ödenmiş işletme gideri + POS komisyonu | Transfer anaparası hariç · Kayıtlı ödeme/kesintiler |

Buradaki `NetAmount`, belgedeki iskonto sonrası **KDV hariç** tutardır. “Net satış” tahsil edilmiş satış veya kâr anlamına gelmez. Veresiye satış da satış kartına girer; tahsilat kartına yalnız ödeme kaydı oluştuğunda girer.

Tüm tutarlar TRY ve `decimal` esasıyla ele alınır. Kayıtlı kuruş tutarları toplanır; güncel ürün fiyatı, güncel KDV oranı veya güncel alış maliyetiyle geçmiş satış yeniden hesaplanmaz. Toplamı göstermek için tutar negatifse sıfıra yuvarlanmaz/kırpılmaz. Boş gün sıfır döndürür; veri yükleme hatası sıfır tutarmış gibi sunulmaz.

## 2. Satış ve satış iadesi

**Satış kaynağı:** `SaleLines`, bağlı `Sale.OperationDate` üzerinden gün filtresiyle. Hizmet satırları, Genel Müşteri ve isimli müşteri satışları dahildir. İskonto kayıtlı `NetAmount` içinde zaten uygulanmıştır; indirim ikinci kez düşülmez.

**Satış iadesi kaynağı:** `SaleReturnLines`, bağlı `SaleReturn.OperationDate` üzerinden gün filtresiyle. İade orijinal satışın gününden bağımsız olarak kendi gününde gösterilir. Geçmiş gün satışının bugün iadesi varsa bugün net satış negatif olabilir.

İade tutarı kartta pozitif gösterilir; net satış hesabında çıkarılır. `SaleRefund` para iadesidir ve bu satış iadesi toplamına eklenmez. Tedarikçiye ürün iadesi olan `PurchaseReturn` da satış iadesi değildir.

Kontrol için aşağıdaki yardımcı toplamlar sözleşmenin parçasıdır:

| Alan | Hesaplama |
| --- | --- |
| `salesTaxAmount` | Günün satış satırlarının kayıtlı `TaxAmount` toplamı |
| `returnsTaxAmount` | Günün satış iadesi satırlarının kayıtlı `TaxAmount` toplamı |
| `salesIncludingTaxAmount` | `salesNetAmount + salesTaxAmount` |
| `returnsIncludingTaxAmount` | `returnsNetAmount + returnsTaxAmount` |
| `netSalesIncludingTaxAmount` | `salesIncludingTaxAmount − returnsIncludingTaxAmount` |

Ana satış kartlarının KDV hariç esası [mevcut satış raporuyla](satis-raporu.md) aynıdır. Aynı gün için bu toplamlar raporla birebir mutabık olmalıdır. KDV dahil yardımcı tutarlar, ödeme rakamlarıyla aynı esas üzerinden karşılaştırma yapılmasını sağlar; ek bir satış veya gelir oluşturmaz.

## 3. Müşteri tahsilatı ve mükerrer sayımın önlenmesi

Seçilen gün için kesin formül:

`customerCollectionAmount = SUM(SalePayment.Amount WHERE CollectionId IS NULL) + SUM(CustomerCollection.Amount)`

Her iki kaynak kendi `OperationDate` alanıyla filtrelenir.

- Satış anındaki nakit, banka ve POS tahsilatları dahildir. Karma ödemede her gerçek ödeme parçası bir kez toplanır.
- Önceki günlerdeki satışın bugün yapılan tahsilatı bugüne dahildir.
- Toplu tahsilat belgesi bir kez sayılır. Bu belgenin ürettiği `SalePayment.CollectionId != null` alt kayıtları tekrar sayılmaz.
- `CollectionAllocation` tutarları ayrıca eklenmez. Devir borcuna ayrılan pay, toplu tahsilatın toplamında zaten vardır.
- Tahsilat tutarı KDV ayrıştırılarak küçültülmez; müşteriden alınan kayıtlı tutardır.
- Müşteriye para iadesi bu karttan düşülmez; para çıkışlarının alt kaleminde görünür.
- Tedarikçiden gelen para iadesi bu karta girmez; ayrı yardımcı toplamdır.
- Hesap açılışı, cari devir kaydı, hesaplar arası transfer ve sadece verilmiş ödeme sözü tahsilat değildir.

Tahsilatın ana kaynağı mali belgelerdir. Aynı tutarı hem belge hem `AccountMovement` üzerinden toplamak yasaktır. Hesap bağlantısı bulunmayan eski bir `SalePayment` mevcutsa tahsilat belgesi toplamda korunur; hesap hareketleriyle mutabakat farkı ayrıca araştırılır, kayıt sessizce dışlanmaz.

### 3.1 Kaynak seçimi ve tek sayım kuralları

| Kesinleşmiş kayıt | Toplama alınır mı? | Gerekçe |
| --- | --- | --- |
| Satış anı tek/karma ödeme `SalePayment`, `CollectionId == null` | Evet, her ödeme belgesi bir kez | Peşin satışta da gerçek ödeme kaynağı bu belgedir |
| Sonradan yapılan bağımsız `SalePayment`, `CollectionId == null` | Evet, kendi işlem gününde | Satışın günü veya `PaidAtCheckout` değeri bu ödemeyi dışlamaz |
| `CustomerCollection` ana belgesi | Evet, ana belge tutarı bir kez | Para girişi bütün dağılımların ortak kaynağıdır |
| Toplu tahsilatın ürettiği `SalePayment`, `CollectionId != null` | Hayır | Satışın kapanmasını izleyen alt kayıttır; para ana belgede sayılmıştır |
| `CollectionAllocation`, satış veya devir payı | Hayır | Dağılımdır; ilave para girişi değildir |
| Aynı tahsilatın `AccountMovement` veya `PartyMovement` kaydı | Hayır | Belgede sayılan paranın hesap/cari yansımasıdır |
| Satış tutarı, açık borç azalması veya tahsilat outbox olayı | Hayır | Ayrı ödeme belgesi yerine kullanılamaz |

Sorgu iki bağımsız toplam üretir: `CollectionId == null` olan satış ödemeleri ve toplu tahsilat ana belgeleri. Her toplam önce tenant ve seçili işlem günüyle filtrelenir, sonra `Amount` üzerinden toplanır; kayıt yoksa sıfırdır. Sonuç bu iki toplamın toplamıdır. Satış satırları, dağıtımlar veya hesap hareketleriyle bire-çok join yapıp ana belge tutarını çoğaltan sorgu kurulmaz.

İki kaynağın satırları birleştirilecekse tutara göre `Distinct`/`SUM(DISTINCT Amount)` veya eşit tutarları düşüren birleştirme kullanılmaz. Aynı gün aynı müşteriden aynı hesap/yöntemle alınan iki ayrı 300 TL ödeme toplam **600 TL**'dir. Tekilleştirme ölçütü para tutarı değil kalıcı belge kimliğidir; kaynak tipleri ayrı kimlik alanları olarak değerlendirilir.

Sadece `SalePayment` toplamak devir paylarını kaçırır; bütün `SalePayment` kayıtlarını toplu tahsilatlarla birlikte toplamak ise satış paylarını iki kere sayar. Satışın `PaidAtCheckout` alanı tahsilat kaynağı olarak kullanılmaz; satış toplamı tahsilat kartına doğrudan eklenmez. Kısmi ödeme, kalan satış tutarıyla değil gerçekten kaydedilen ödeme tutarıyla alınır.

**Tekrar istek ve transaction:** Mevcut satış ve ödeme servisleri aynı işlem anahtarında önceki belgeyi döndürür; kayıp yanıt sonrası aynı isteğin kontrolü yeni tahsilat değildir. Toplu tahsilatın ana belgesi ve dağıtımları aynı transaction'da kesinleşir. Özet yalnız kesinleşmiş veriyi tutarlı görüntüden okuyacak; gönderilen HTTP isteği, tekrar deneme sayısı veya tarayıcı bildirimi toplamı artırmaz. Rollback olmuş işlem toplama girmez.

Dağıtım mutabakatında `SUM(CollectionAllocation.Amount) == CustomerCollection.Amount` ve satış paylarının ilgili `SalePayment.CollectionId` bağlantıları kontrol dayanağıdır. Alt kayıt/ana belge bağı bozuksa rapor otomatik bağımsız ödeme varsaymaz, ana belgeyi dağıtım tutarıyla değiştirmez ve veri onarımı yapmaz; tutarsızlık ayrıca araştırılır.

### 3.2 Sonraki API testlerinin tahsilat kabul örnekleri

Aşağıdaki satırlar bağımsız senaryolardır; belirtilmeyen ödeme yoktur:

| Senaryo | Beklenen `customerCollectionAmount` |
| --- | --- |
| Peşin satışta 600 TL nakit + 400 TL POS; iki bağımsız ödeme | 1.000 TL; satış toplamı ayrıca eklenmez |
| Eski satış için bugün 150 TL bağımsız kısmi ödeme | Bugün 150 TL; kalan borç veya eski satış tutarı eklenmez |
| 900 TL toplu tahsilat: iki satışa 200 ve 300 TL, devre 400 TL | 900 TL; 500 TL satış alt ödemesi ve 900 TL dağıtım toplamı tekrar eklenmez |
| Sadece devir borcuna 900 TL toplu tahsilat; satış alt ödemesi yok | 900 TL; satışla join gerektirmez |
| Aynı tutarlı iki farklı bağımsız ödeme: 300 ve 300 TL | 600 TL; tutara göre tekilleştirme yapılmaz |
| 900 TL toplu tahsilat isteği aynı işlem anahtarıyla tekrar kontrol edilir | 900 TL; ikinci ödeme oluşmaz |
| İşlem başarısız olup transaction geri alınır | 0 TL; taslak/istek/outbox denemesi sayılmaz |
| Bugün 500 TL tahsilat ve 100 TL müşteriye para iadesi | Tahsilat 500 TL; 100 TL ayrı para çıkışıdır |

Bu kaynak ayrımı günlük özet sorgusunda uygulanır. Bağımsız/karma ödeme, eşit tutarlı ayrı ödemeler, toplu tahsilatın satış/devir payları ve tekrar istek davranışı gerçek PostgreSQL testlerinde doğrulanır.

## 4. Para çıkışlarının alt kalemleri

| Alt kalem | API alanı | Kaynak |
| --- | --- | --- |
| Müşteriye para iadesi | `customerRefundAmount` | `SaleRefund.Amount` toplamı |
| Tedarikçiye ödeme | `supplierPaymentAmount` | `SupplierPayment.Amount` toplamı |
| Ödenmiş işletme gideri | `businessExpenseAmount` | `BusinessExpense.Amount` toplamı |
| POS komisyonu | `posCommissionAmount` | `PosCommissionExpense.Amount` toplamı |

Her kaynak kendi `OperationDate` alanıyla seçilen güne alınır. Bu tutarlar pozitif büyüklük olarak toplanır:

`moneyOutAmount = customerRefundAmount + supplierPaymentAmount + businessExpenseAmount + posCommissionAmount`

Bu kart kâr/zarar hesabı değildir. Örneğin mal alımına ilişkin tedarikçi ödemesi para çıkışıdır; aynı anda işletme gideri veya satılan mal maliyeti sayılmaz. İşletme giderinin kayıtlı tutarı kullanılır; mevcut gider modelinde ayrı KDV ayrıştırması bulunmaz.

**Transfer kuralı:** `AccountTransfer.Amount`, `TransferOut` ve `TransferIn` anaparası toplama eklenmez. POS'tan bankaya 1.000 TL aktarılıp 10 TL komisyon kesilirse para çıkışı katkısı yalnız 10 TL'dir. Bu komisyon zaten transferin brüt/net farkındadır; `PosCommissionExpense` üzerinden bir kez alınır. Transfer çıkışının tamamını veya brüt/net farkını ayrıca eklemek mükerrer sonuç üretir.

`AccountMovement.Amount < 0` olan tüm satırları toplamak bu kart için geçerli yöntem değildir; iç transfer anaparalarını da sayar. Kaynak belgeler ve komisyon gideri esas alınır. Aynı POS komisyonunun ayrıca manuel işletme gideri olarak girilmesi veri girişinde mükerrer giderdir; uygulama farklı kayıtları açıklamaya bakarak kendiliğinden birleştirmez.

### 4.1 Ödeme, ürün iadesi ve gider ayrımı

İşlem türü, belge sınıfı ve kaynak kimliğiyle belirlenir. Açıklama metnindeki “iade”, “ödeme” veya “gider” kelimeleri sınıflandırma amacıyla kullanılmaz. Aynı cari hem müşteri hem tedarikçi olsa da hareketler türlerini korur; taraf adına göre birleştirilmez veya birbirinden düşülmez.

| İşlem | Günlük özette sınıflandırma | Hesap hareketiyle eşleme | Ayrı tutulacak olay |
| --- | --- | --- | --- |
| Müşteriye para iadesi | `customerRefundAmount`; para çıkışına pozitif tutarla eklenir | `Source = SaleRefund`, `RefundId = SaleRefund.Id`; hareket eksi işaretlidir | Ürün iadesi `SaleReturn` satış iadesine girer; tek başına para çıkışı değildir |
| Tedarikçiye ödeme | `supplierPaymentAmount`; para çıkışına pozitif tutarla eklenir | `Source = SupplierPayment`, `SupplierPaymentId = SupplierPayment.Id`; hareket eksi işaretlidir | `GoodsReceipt` mal girişidir; borç/stok oluşturması ödeme yapıldığı anlamına gelmez |
| Ödenmiş işletme gideri | `businessExpenseAmount`; para çıkışına pozitif tutarla eklenir | `Source = BusinessExpense`, `ExpenseId = BusinessExpense.Id`; hareket eksi işaretlidir | Mal alımını veya tedarikçi ödemesini ikinci kez işletme gideri sayma |
| POS komisyonu | `posCommissionAmount`; para çıkışına pozitif tutarla eklenir | Bağlı transferin `TransferOutId`/`TransferInId` çifti toplamı `−CommissionAmount` verir; ayrı komisyon hesap hareketi beklenmez | Transferin anaparası ve komisyon kaydı ikinci kez eklenmez |
| Tedarikçiden para iadesi | `supplierRefundAmount`; ayrı para girişi | `Source = SupplierRefund`, `SupplierRefundId = SupplierRefund.Id`; hareket artı işaretlidir | `PurchaseReturn` ürünün tedarikçiye iadesidir; tek başına para girişi değildir |

Kaynak belgede tutar pozitiftir; hesap hareketinin eksi işareti kart tutarına kopyalanmaz. Geçmişte hesap bağlantısı olmadan oluşturulmuş ödeme/para iadesi belgesi varsa belge tutarı raporda kalır; mutabakat farkı araştırılır. Rapor eksik hesap bağlantısını kendiliğinden düzeltmez veya yeni mali hareket oluşturmaz.

**Müşteriye iade:** Ürün iadesi borcu azaltabilir; müşteriye gerçekten para verildiyse ayrıca `SaleRefund` oluşur. Satış iadesinin tutarından para iadesi tahmin edilmez. Para iadesi bugün yapıldıysa eski günün satışını/tahsilatını yeniden yazmaz; bugünkü para çıkışına girer.

**Tedarikçi işlemleri:** Ödeme ilgili mal girişine bağlı `SupplierPayment` belgesinden alınır. Önceki gün alınan malın bugün ödenmesi bugünün para çıkışıdır. Alış iadesi borcu azaltabilir; `SupplierRefund` oluşmadıkça tedarikçiden para alınmış sayılmaz. Tedarikçi para iadesi, aynı günkü tedarikçi ödemesinden düşülerek gizlenmez.

**Gider:** İlk sürüm mevcut ödenmiş `BusinessExpense` kayıtlarını kapsar. Ödenmemiş gider faturası/tahakkuk mevcut modelde olmadığı için bu özete varsayımsal borç veya gider olarak eklenmez. Kategori adının `Other` olması kaydı dışlamaz; bütün tanımlı kategoriler toplama dahildir. Kategori dağılımı sunulursa toplamı `businessExpenseAmount` ile eşit olmalıdır.

**Komisyon:** `PosCommissionExpense` işletme giderinden ayrı alt kalemdir. Gider ayrıntısında “İşletme giderleri” ve “POS komisyonu” ayrı gösterilir; genel gider adı altında birleştirilip üstüne yeniden komisyon eklenmez. Kârlılıkta kullanılan bu iki gider türü, günlük özette tedarikçi ödemesi ve müşteri para iadesiyle birlikte para çıkışı oluşturur; bu nedenle para çıkışı toplamı dönem raporunun toplam giderine eşit olmak zorunda değildir.

### 4.2 Ayrıntı gösterimi ve kabul örnekleri

Para çıkışları ayrıntısı dört satırı aynı adlarla gösterir: **Müşteriye para iadesi, Tedarikçiye ödeme, Ödenmiş işletme gideri, POS komisyonu**. Kayıt olmayan alt kalem sıfır görünür. Tedarikçiden para iadesi bu dört satıra veya negatif bir gider satırına konmaz; ayrı **Tedarikçiden para iadesi** para girişi olarak gösterilir. İlk sürümde bu tutar beş ana karta ek altıncı kart gerektirmez.

İlgili kayıtlar mevcut satış, mal girişi, gider ve POS aktarım ayrıntılarıyla ilişkilendirilir. Kullanıcı bir kayda geçtiğinde kaynak belge kimliği kullanılır; cari adı veya açıklamadan belge bulunmaz. Filtreli gezinme/ekran uygulaması sonraki Blazor görevinde yapılır; bu görev yeni bir ayrıntı endpoint'i oluşturmaz.

Aşağıdaki örnekler birbirinden bağımsızdır; her satırda yalnız belirtilen kayıtlar bulunur:

| Örnek | Beklenen sınıflandırma |
| --- | --- |
| 240 TL KDV dahil ürün iadesi, para iadesi yok; kayıtlı net iade 200 TL | Satış iadesi 200 TL; müşteri para iadesi ve para çıkışı 0 TL |
| Önceki iade için bugün müşteriye 100 TL ödenmesi | Müşteriye para iadesi 100 TL; para çıkışı 100 TL; bugünkü satış iadesi ve müşteri tahsilatı 0 TL |
| 1.200 TL mal girişi, ödeme yok | Tedarikçi ödemesi ve para çıkışı 0 TL; işletme gideri oluşmaz |
| Önceki mal girişi için bugün tedarikçiye 300 TL ödeme | Tedarikçiye ödeme ve para çıkışı 300 TL; işletme gideri 0 TL |
| Tedarikçiye ürün iadesi, para alınmadı | Tedarikçiden para iadesi 0 TL; günlük satış ve müşteri tahsilatına etkisi yok |
| Bugün tedarikçiye 300 TL ödeme ve aynı tedarikçiden 80 TL para iadesi | Tedarikçi ödemesi 300 TL, tedarikçi para iadesi 80 TL; para çıkışı 300 TL, net hesap etkisi −220 TL |
| 50 TL işletme gideri ve 10 TL POS komisyonu | Gider alt kalemi 50 TL, komisyon 10 TL, para çıkışı 60 TL |

Bu örnekler sorgu ve API için kabul kurallarıdır. Ödeme/iade/gider ayrımları birleşik PostgreSQL senaryosunda doğrulanır. Para çıkışları ayrıntı listesi dört türü ayrı işlem etiketleriyle gösterir.

## 5. Yardımcı para girişi ve mutabakat

`supplierRefundAmount = SUM(SupplierRefund.Amount)` seçilen gündeki tedarikçiden para iadelerini gösterir. Bu tutar satış, müşteri tahsilatı veya negatif para çıkışı olarak sınıflandırılmaz; para girişleri ayrıntısında ayrı gösterilecek.

Kontrol amaçlı işletme genelindeki net hareket:

`netOperatingAccountChangeAmount = customerCollectionAmount + supplierRefundAmount − moneyOutAmount`

Bu alan ilk beş karttan biri değildir; hesap hareketleriyle mutabakat için yardımcı ölçüdür. Kâr, dönem sonu bakiyesi veya fiziksel nakit kasa bakiyesi değildir. Açılışlar ve transfer anaparaları hariçtir; POS alacak hesabı da kapsandığından banka hesabına fiilen ulaşmış para anlamına gelmez.

Belge ve hesap kayıtları eksiksiz bağlandığında, günün tüm hesap hareketleri toplamından `Opening` hareketleri çıkarılması aynı sonucu vermelidir. İç transfer çiftleri anaparada birbirini götürür; komisyon net fark olarak kalır. Hesap türü bazında veya tek hesapta bu eşitlik doğrudan uygulanmaz; bu kapsamda transferler ayrıca dikkate alınır.

### 5.1 Transfer anaparası ve komisyonun sorguda ayrılması

Bir transferin brüt tutarı `A = AccountTransfer.Amount`, komisyonu `C = CommissionAmount`, net tutarı `N = A − C` olsun. Mevcut kayıt akışı aynı transaction'da şu hareketleri üretir:

| Kayıt | Tutar | Günlük özetin davranışı |
| --- | --- | --- |
| Kaynak hesap, `TransferOutId = transfer.Id` | `−A` | Müşteri tahsilatına veya para çıkışına doğrudan eklenmez |
| Hedef hesap, `TransferInId = transfer.Id` | `+N` | Müşteri tahsilatı veya tedarikçi para iadesi sayılmaz |
| `PosCommissionExpense`, `TransferId = transfer.Id` | `+C`, yalnız komisyon pozitifse | `posCommissionAmount` üzerinden para çıkışına bir kez eklenir |

İki hesap bacağının işletme genelindeki etkisi `−A + N = −C`'dir. Komisyonsuz transferde bu toplam sıfırdır; sıfır komisyon için ayrıca gider belgesi beklenmez. Komisyonlu transferde hesap hareketlerinde zaten `−C` net etki oluştuğu için mutabakat toplamından bir kez daha komisyon çıkarılmaz.

Günlük özet sorgusu transfer belgelerini tahsilat veya ödeme kaynaklarına eklemez. Komisyonu yalnız seçili gündeki `PosCommissionExpense.Amount` toplamından alır; `AccountTransfer.CommissionAmount`, transfer brüt/net farkı veya hesap hareketleri üzerinden ikinci bir komisyon toplamı oluşturmaz. Transfer ve hareket kayıtları ancak kontrol veya ayrıntıya geçiş için kullanılır.

Kontrol sırasında komisyon belgesinin tutarı/tarihi, bağlı transferin komisyon tutarı/işlem tarihiyle eşleşmeli; kaynak ve hedef hareketler aynı transfer kimliğine bağlanmalıdır. Eksik kayıtta alternatif kaynaktan sessiz tutar üretme veya rapor okurken veri tamamlama yapılmaz. Aynı tutarlı farklı transferler kimliklerine göre ayrı işlemdir; tutara göre tekilleştirme yapılmaz.

**Gün ayrımı:** POS tahsilatı, `SalePayment` veya `CustomerCollection` işlem gününde müşteri tahsilatıdır. POS bakiyesinin daha sonra bankaya aktarılması o sonraki gün yeni müşteri tahsilatı oluşturmaz. Komisyon aktarımın işlem günündedir. İlk özet gerçek banka valörü veya ayrı banka masrafı tahmini üretmez; kayıtlı işlem tarihlerini kullanır.

**Kapsam:** Bu kurallar işletmenin bütün hesapları birlikte ele alındığında geçerlidir. Tek hesap ekstresinde kaynak çıkışı ve hedef girişi mevcut haliyle görünmeye devam eder; günlük özet için hariç tutulmaları hesap hareketlerini silmez/değiştirmez. Banka/nakit/POS bakiyeleri veya fiziksel kasa sayımı bu kartlardan türetilmez.

### 5.2 Sonraki API testlerinin transfer kabul örnekleri

| Bağımsız senaryo | Tahsilat katkısı | Para çıkışı katkısı | İşletme hesap hareketi katkısı |
| --- | --- | --- | --- |
| Nakit kasadan bankaya 1.000 TL, komisyonsuz | 0 TL | 0 TL | 0 TL |
| POS'tan bankaya 1.000 TL brüt, 990 TL net, 10 TL komisyon | 0 TL | 10 TL | −10 TL |
| Aynı gün iki ayrı 1.000 TL transfer, her birinde 10 TL komisyon | 0 TL | 20 TL | −20 TL |
| Aynı komisyonlu transfer aynı işlem anahtarıyla yeniden kontrol edilir | 0 TL | Yalnız ilk 10 TL | Yalnız ilk −10 TL |
| Dün 1.000 TL POS tahsilatı; bugün 10 TL komisyonla bankaya aktarım | Dün 1.000 TL, bugün 0 TL | Dün 0 TL, bugün 10 TL | Dün +1.000 TL, bugün −10 TL |

Bu senaryolar özet dışındaki başka işlem olmadığı varsayımıyla verilmiştir. Transfer anaparası satış/net satış tutarlarını da değiştirmez. Mevcut model pozitif komisyona yalnız POS → banka aktarımında izin verir; günlük rapor yeni bir transfer türü veya masraf modeli eklemez. Sorgu yalnız komisyon giderini alır; transferin tekrar kontrolü ve hesap hareketleriyle mutabakat otomatik testlerde doğrulanır.

## 6. Gün, kapsam ve veri tutarlılığı

- Varsayılan gün sunucuda `Europe/Istanbul` saat diliminden belirlenir; tarayıcı saati esas alınmaz.
- Filtre işlem belgesinin `OperationDate` alanına uygulanır; sisteme giriş zamanı `CreatedAtUtc` kullanılmaz. Sonradan geçmiş tarihli kaydedilen işlem, o geçmiş günün özetini değiştirir; günlük özet dondurulmuş kapanış değildir.
- Yalnız seçili işletmenin kesinleşmiş kayıtları alınır. Sepet, taslak, bekleyen/başarısız komut veya outbox satırı mali toplam değildir.
- Arşivlenmiş ürünlerin ve pasif carilerin geçmiş kesinleşmiş işlemleri dışlanmaz.
- Tutarlar liste sayfalamasından ve ilk 100 ürün/cari sınırından bağımsız hesaplanır.
- Beş kart ve yardımcı toplamlar aynı Repeatable Read transaction'ındaki tutarlı veritabanı görüntüsünden okunur. Mevcut Owner, tenant/RLS ve `no-store` korumaları günlük endpoint'e de uygulanır.

### 6.1 Alan bazında KDV ve tarih eşlemesi

| Toplam | Tutar esası | Gün filtresinde kullanılacak tarih |
| --- | --- | --- |
| `salesNetAmount`, `salesTaxAmount` | Satış satırındaki kayıtlı `NetAmount` ve `TaxAmount` | Bağlı `Sale.OperationDate` |
| `returnsNetAmount`, `returnsTaxAmount` | İade satırındaki kayıtlı `NetAmount` ve `TaxAmount` | Bağlı `SaleReturn.OperationDate` |
| `netSalesAmount`, KDV dahil satış/iade yardımcı toplamları | Yukarıdaki toplamların formülleri; ek vergi hesabı yapılmaz | Bileşenleri aynı seçili günden alınır |
| Bağımsız satış tahsilatı | `SalePayment.Amount`; KDV ayrıştırılmaz | `SalePayment.OperationDate` |
| Toplu müşteri tahsilatı | `CustomerCollection.Amount`; KDV ayrıştırılmaz | `CustomerCollection.OperationDate` |
| `customerRefundAmount` | `SaleRefund.Amount`; KDV ayrıştırılmaz | `SaleRefund.OperationDate` |
| `supplierPaymentAmount` | `SupplierPayment.Amount`; KDV ayrıştırılmaz | `SupplierPayment.OperationDate` |
| `businessExpenseAmount` | `BusinessExpense.Amount`; kayıtlı toplam, ayrı KDV alanı yok | `BusinessExpense.OperationDate` |
| `posCommissionAmount` | `PosCommissionExpense.Amount`; kayıtlı kesinti, ayrı KDV alanı yok | `PosCommissionExpense.OperationDate`, bağlı transferin işlem tarihi |
| `supplierRefundAmount` | `SupplierRefund.Amount`; KDV ayrıştırılmaz | `SupplierRefund.OperationDate` |
| `moneyOutAmount`, `netOperatingAccountChangeAmount` | Bileşen toplamlarının formülleri | Bileşenleri aynı seçili günden alınır |

Fiyatın karta KDV dahil veya hariç girilmiş olması raporun esasını değiştirmez. Örneğin %20 KDV varsayılan örnek bir satışta kayıtlı net 100 TL, KDV 20 TL ve toplam 120 TL ise satış kartı 100 TL, KDV dahil yardımcı alan 120 TL gösterir. Tamamı ödenirse tahsilat 120 TL olur. Bu fark hata değildir; kartlar farklı büyüklükleri gösterir.

Karışık KDV oranlarında tek bir oranla toplamdan vergi çıkarılmaz. Satırların kayıtlı kuruş tutarları ayrı ayrı toplanır; iskontonun KDV etkisi yeniden uygulanmaz. Para çıkışları için sonradan varsayımsal KDV düşülmez. Günlük özet ayrıca KDV beyannamesi veya indirilecek/ödenecek KDV hesabı üretmez.

### 6.2 Tek gün seçimi ve varsayılan gün

Özet sorgusunda `date` isteğe bağlıdır ve yalnız `yyyy-MM-dd` biçiminde bir takvim günü kabul eder. Tarih aralığı, saat veya istemcinin UTC ofseti alınmaz. Genel Bakış kartları parametre göndermeyerek bugünü ister. Ayrıntı geçişinde ise kartın yanıtındaki gün açıkça gönderilir; geçiş sırasında gün yeniden hesaplanmaz.

1. İstek başında enjekte edilen `TimeProvider` üzerinden UTC anı **bir kez** alınır.
2. Bu an `TimeZoneInfo` ile `Europe/Istanbul` bölgesine çevrilir; buradan `today` türetilir. Sunucunun işletim sistemi yerel saati ve tarayıcı saati kullanılmaz; ofset kodda sabitlenmez.
3. `date` gönderilmemişse seçili gün `today` olur. Gönderilmişse doğrulanan gün kullanılır.
4. Bütün sorgular aynı seçili günü kullanır; istek gece yarısını geçse de kartlardan biri başka güne kaymaz.

Yanıt `date` (seçili gün), `today` (istek başlangıcındaki Türkiye günü), `timeZone` (`Europe/Istanbul`) ve `requestedAtUtc` (istek başlangıcı, ISO 8601 UTC) içerir. `requestedAtUtc` veritabanı snapshot zamanı veya günün kapanış zamanı değildir; veri sorgusu isteğin devamında okunur. Blazor uygulamasında arayüz başlığı yanıttaki `date` değerine dayanacak; bugün dışındaki sorguda “Bugünkü” yerine seçili tarih görünecek.

Bu yaklaşım mevcut [vade sorgusundaki](../Islek.Infrastructure/Sales/SaleReceivablesQuery.cs) `TimeProvider` ve Türkiye günü yaklaşımıyla uyumludur. Gece yarısından sonra yenileme veya yeni istek yeni günü alır. Ekran açık kaldığı için kendiliğinden gün değişmiş varsayılmaz; ekrandaki tarih her zaman gösterilir.

### 6.3 Tarih doğrulama ve filtre

- Geçerli aralık mevcut işlem/rapor sınırlarıyla uyumlu olarak **2000-01-01–2100-12-31**, iki uç dahil.
- Eksik `date` bugündür. Gönderilmiş fakat boş/yalnız boşluk olan değer, yanlış biçim, olmayan gün ve aralık dışı tarih `400 Problem Details` üretmelidir; sessizce bugüne dönülmez.
- Örneğin `2026-02-30`, `01.11.2026`, `2026-11-01T00:00:00Z` ve `1999-12-31` geçersizdir. Tarih parametresinin birden fazla verilmesi de reddedilir; ilk/son değerden biri rastgele seçilmez.
- Bugünden sonraki fakat izinli aralıktaki tarih geçerlidir. Mevcut kesinleşmiş ileri tarihli kayıtlar varsa kendi günlerinde görünür; yoksa sıfır toplam döner. Günlük rapor mevcut belge tarihi kurallarını değiştirmez.
- Kaynak alanlar `DateOnly` olduğundan filtre **`OperationDate == date`** biçimindedir. İşlem tarihi tekrar UTC'ye çevrilmez, tarih bir gün kaydırılmaz ve sorguda `CreatedAtUtc` filtresi eklenmez.
- UTC anından gün türetme yalnız varsayılan `today` için gerekir. Kaynak belge tarihi sisteme kaydetme anından bağımsızdır; tahsilatta asıl satışın tarihi, iadede asıl satış/mal giriş tarihi kullanılmaz.

### 6.4 Sonraki API testlerinin kabul örnekleri

| Durum | Beklenen |
| --- | --- |
| Sabit saat `2026-11-01T20:59:59Z`, `date` yok | `today = date = 2026-11-01` |
| Sabit saat `2026-11-01T21:00:00Z`, `date` yok | `today = date = 2026-11-02` |
| İstek gece yarısından önce başlar, sorgu sonra biter | Bütün kartlar istek başında seçilen aynı güne aittir |
| İstemci başka saat diliminde; sunucu yerel bölgesi UTC | Varsayılan gün yine `Europe/Istanbul` üzerinden hesaplanır |
| 1 Kasım satışı, 2 Kasım tahsilatı, 3 Kasım ürün iadesi, 4 Kasım para iadesi | Her olay kendi `OperationDate` gününde kendi toplamına girer |
| 5 Kasım'da kaydedilen, işlem tarihi 1 Kasım olan satış | 1 Kasım özetine girer; 5 Kasım satışına girmez |
| `date=2028-02-29` | Geçerli artık gün; kayıt yoksa sıfır toplam |
| `date=2026-02-29`, boş değer veya yinelenen `date` | `400 Problem Details`; bugüne otomatik dönüş yok |
| İzin verilen en küçük/en büyük gün | Kabul; bir önceki/bir sonraki gün reddedilir |

Tarih biçimi/aralık/tekrar parametre kontrolleri API testlerinde; Türkiye gece yarısı ve tek saat okuması sabit saatli sorgu testlerinde doğrulanır. Geçmiş işlem tarihiyle bugünkü kayıt zamanının ayrımı kaynak `OperationDate` filtresine dayanır.

## 7. Örnek kabul hesabı

Seçilen gündeki örnek kayıtlar:

| Kayıt | Tutar |
| --- | --- |
| Satış, iskonto sonrası KDV hariç | 1.000 TL |
| Satış KDV'si | 200 TL |
| Satış iadesi, KDV hariç | 200 TL |
| Satış iadesi KDV'si | 40 TL |
| Bağımsız satış tahsilatları | 900 TL |
| Toplu tahsilat belgesi | 300 TL |
| Toplu tahsilat dağılımı | 200 TL satış + 100 TL devir borcu |
| Müşteriye para iadesi | 100 TL |
| Tedarikçiye ödeme | 200 TL |
| Ödenmiş işletme gideri | 50 TL |
| POS'tan bankaya transfer | 1.000 TL brüt, 990 TL net, 10 TL komisyon |
| Tedarikçiden para iadesi | 40 TL |

Beklenen kartlar: **satış 1.000 TL, satış iadesi 200 TL, net satış 800 TL, müşteri tahsilatı 1.200 TL, para çıkışları 360 TL**. KDV dahil net satış 960 TL'dir. Net işletme hesap hareketi `1.200 + 40 − 360 = 880 TL` olur. Satış tahsilatları eski satışları da kapsayabilir; aynı günün satışına eşit olmak zorunda değildir.

300 TL toplu tahsilatın 200 TL satış payı ikinci kez eklenmez. 1.000 TL transfer anaparası para çıkışı sayılmaz. 200 TL satış iadesi ile 100 TL para iadesi ayrı olaylardır ve farklı kartlara gider.

Bu birleşik örnek `DailyOverviewTests` içinde gerçek servislerle oluşturulup PostgreSQL sorgusuyla doğrulanır. Toplamlar mevcut satış/kârlılık raporları ve hesap hareketleriyle de karşılaştırılır.

## 8. API ve doğrulama

`GET /api/v1/tenants/{tenantId}/reports/daily`

`GET /api/v1/tenants/{tenantId}/reports/daily?date=2026-11-01`

API çalışırken işletme sahibi olarak giriş yapılmış tarayıcıda, ilgili işletme kimliğiyle bu adres açılarak JSON yanıtı görülebilir. Parametresiz istek Türkiye gününü, tarihli istek seçili günü raporlar. Aktif Owner yetkisi gerekir; anonim istek 401, çalışan/yetkisiz işletme isteği 403 alır. Yanıt `Cache-Control: no-store, no-cache` ve `Pragma: no-cache` alır; üyelik/yetki kontrolünde MVC'ye ulaşmadan dönen yanıtlar da kapsanır.

Yanıt yukarıdaki bütün tutar alanlarını ve dört tarih/saat metadata alanını içerir. Tutarlar JSON sayısıdır; para birimi TRY'dir. Sunucuda liste sayfası veya ilk 100 kayıt sınırı yoktur. Veri modeli değişmedi; yeni migration gerekmez. Blazor günlük kartları bu endpoint'in tutarlarını gösterir.

Uygulama: [DailyOverviewQuery](../Islek.Infrastructure/Reports/DailyOverviewQuery.cs), [ReportsController](../İşlek.Api/Modules/Reports/ReportsController.cs).

Doğrulama komutları:

```sh
python3 scripts/dev-db.py test --filter DailyOverviewTests
python3 scripts/dev-db.py test --filter 'FullyQualifiedName~DailyOverview'
python3 scripts/dev-db.py test --filter 'FullyQualifiedName~Islek.Tests.Reports'
```

[DailyOverviewTests](../Islek.Tests/Reports/DailyOverviewTests.cs) günlük özet ve tarihli hareket listelerini doğrular: birleşik mali hareketler, karma KDV/iskonto ve geçmiş tutarların korunması, peşin karma ödeme/devir tahsilatı, 101 kayıt/boş gün/tenant izolasyonu, Türkiye gece yarısı, eşzamanlı yazmada snapshot tutarlılığı ve API sözleşmesi/yetki/tarih doğrulaması. Liste testleri 101 tahsilat ve 404 para çıkışında sayfalama/toplam tutarlılığını da kapsar. Snapshot testinde toplam okunduktan sonra başka bağlantıda gider kesinleşir; mevcut özet/liste bu gideri görmez, bir sonraki okuma görür. Testler geçici veritabanlarını kullanır.

1 Kasım 2026 ilk API teslimi doğrulaması: rapor testleri **14/14**, o aşamadaki tam test paketi **318/318** başarılı. Güvenlik adımının güncel sonucu aşağıdadır. Bu adımda Blazor değişikliği veya tarayıcı testi yapılmadı.

### 8.1 Yetki, izolasyon ve önbellek kabulü

[DailyOverviewSecurityTests](../Islek.Tests/Reports/DailyOverviewSecurityTests.cs) üç ek gerçek PostgreSQL/API testi içerir. İlk güvenlik tesliminde günlük özet testleri **11/11**, tam paket **321/321** başarılıydı. Tarihli hareket listesi eklendikten sonraki güncel doğrulama: günlük özet/hareket/güvenlik testleri **13/13**, `python3 scripts/dev-db.py test` ile tam paket **323 başarılı, 0 başarısız, 0 atlanan**.

- Yalnız aktif Owner erişir. Employee, bütün satış izinleri açık Cashier, başka işletmenin sahibi ve anonim kullanıcı finansal toplam alamaz.
- Aynı oturumdaki rol ve aktif üyelik her istekte veritabanından yeniden doğrulanır. Testte idari DB değişikliğiyle Owner rolü kaldırılır veya üyelik pasif yapılır; eski cookie erişimi korumaz. Bu test işletme sahibini düşürmek için yeni bir uygulama akışı eklemez.
- İşletme kimliği route ve doğrulanmış üyelikten gelir; `X-Tenant-Id` veya query içindeki başka bir `tenantId` erişim sağlamaz.
- Aynı kullanıcının iki işletmesindeki farklı satış/tahsilat/gider toplamları, aynı bağlantı havuzunda A → B → A geçişlerinde karışmaz. EF filtreleri kapatılarak yapılan ek kontrol, PostgreSQL RLS'nin işletme dışı veriyi ve bağlamsız okumayı engellediğini doğrular.
- `TenantAccess` işaretli endpoint'ler için önbellek başlıkları routing sonrasında ve kimlik/üyelik kontrolünden önce kaydedilir. Başarılı yanıtlar yanında 400, 401 ve 403 yanıtları da `no-store, no-cache` alır; reddedilen yanıtta finansal alanlar bulunmaz. Bu koruma diğer işletme endpoint'lerini de kapsar, statik dosyaların önbellek politikasını değiştirmez.
- Koşullu GET başlıklarıyla finansal yanıt için 304 dönülmez; yetki yeniden değerlendirilir ve yetkili kullanıcı güncel JSON alır. Endpoint ETag üretmez.

Tarayıcının daha önce göstermiş olduğu veriyi `no-store` geriye dönük silmez. Blazor bileşeni işletme değişimi, çıkış ve erişim kaybında ekrandaki özeti temizler; geç gelen eski yanıtın yeniden görünmesini engeller.

### 8.2 Blazor Genel Bakış kartları

İşletme sahibi olarak **Genel bakış → Günlük işletme özeti** bölümünü açın. Bugünkü satış, satış iadesi, net satış, müşteri tahsilatı ve para çıkışları gösterilir. Üstteki tarih API'den gelir; Türkiye günüdür. **Verileri yenile** düğmesi günlük özeti de yeniler. Para tutarları Türkçe biçimde gösterilir; negatif net satış eksi işaretini korur.

Mevcut beyaz kartlar, ikonlar, renkler ve kenarlıklar kullanılır. Stok/vade kartları ve rapor düğmeleri yerinde kalır. Ürün/müşteri/tedarikçi kart adetleri sunucuda tüm kayıtlar üzerinden sayılır; ürün önizlemesi yalnız beş ürün yükler. Günlük para kartları adet göstermez.

Günlük özet ayrı yüklendiği için bu isteğin hatası stok/vade bölümünü engellemez. Yüklemede tutar yerine durum mesajı, hatada **Yeniden dene** gösterilir; önceki tutarlar veya hata yerine sıfır gösterilmez. Kayıtsız günde beş tutar sıfırdır. Employee/Cashier için bölüm render edilmez ve günlük rapor isteği gönderilmez. İşletme değişimi ve çıkışta veriler temizlenir; iptal edilen/geciken yanıtlar eski işletmenin tutarlarını geri getiremez.

Dosyalar: [DailyOverviewCards](../Islek.Web/Components/DailyOverviewCards.razor), [OverviewDashboard](../Islek.Web/Components/OverviewDashboard.razor), [ReportModels](../Islek.Web/Models/ReportModels.cs), [ortak CSS](../Islek.Web/wwwroot/assets/app.css).

Odaklı tarayıcı kontrolü:

```sh
.local/browser-venv/bin/python scripts/browser/smoke-ui.py --blazor-daily-overview-only
```

[Tarayıcı senaryosu](../scripts/browser/blazor_daily_overview.py) gerçek Chrome ve geçici PostgreSQL/API kullanır. Boş gün, gerçek verilerle 50 TL satış/100 TL iade/−50 TL net satış/60 TL tahsilat/89 TL para çıkışı; karma ödeme ve POS komisyonu; 1440/390/320 px taşma kontrolü; bağımsız hata/yeniden deneme; bekleyen yanıtla işletme değişimi; Employee ve bütün satış izinleri açık Cashier için istek/kart yokluğu; 403'te veri temizliği ve çıkış doğrulandı. Test sonunda kendi sunucusu ve veritabanı temizlenir. Ekran görüntüleri `.local/ui-artifacts/blazor-daily-overview-{1440,390,320}.png` altındadır.

Blazor teslimi doğrulaması: proje derlemesi **0 uyarı / 0 hata**; `--blazor-daily-overview-only` ve mevcut `--blazor-reports-only` Chrome akışları başarılı. İkinci akış satış raporu, dönem özeti, stok/vade bağlantıları ve mevcut Genel Bakış davranışını da doğrular. Bu teslimde sunucu iş kuralları veya veritabanı şeması değiştirilmedi.

### 8.3 Kartlardan tarihli ayrıntıya geçiş

Kartın içindeki **Ayrıntıları gör** düğmesini kullanın:

| Kart | Açılan ekran | Başlangıç filtresi |
| --- | --- | --- |
| Bugünkü satış | Mevcut satış ve brüt kâr raporu; satış tutarı vurgulanır | Başlangıç = bitiş = kartın gösterdiği gün |
| Bugünkü satış iadesi | Aynı rapor; iade tutarı vurgulanır | Başlangıç = bitiş = kartın gösterdiği gün |
| Bugünkü net satış | Aynı rapor; net satış tutarı vurgulanır | Başlangıç = bitiş = kartın gösterdiği gün |
| Bugünkü müşteri tahsilatı | Müşteri tahsilatları belge listesi | İşlem tarihi = kartın gösterdiği gün |
| Bugünkü para çıkışları | Para çıkışları belge listesi | İşlem tarihi = kartın gösterdiği gün |

Rapor ve listelerde filtre değiştirilebilir. Normal **Satış raporu** düğmesinin ay başı–bugün davranışı korunur; günlük kart geçişi başlangıç filtresini ayrıca verir. Böylece tarayıcı saati veya geçiş sırasında gece yarısının aşılması seçili günü değiştirmez.

Para hareketleri belgenin numarasını, türünü, işlem tarihini, varsa cari/hesap kodunu, yöntemini ve tutarını gösterir. Toplu tahsilat tek satırdır; satış alt ödemeleri ve devir dağılımları yeniden listelenmez. Para çıkışları müşteri para iadesi, tedarikçi ödemesi, işletme gideri ve POS komisyonunu kapsar. Tedarikçiden para iadesi ve iç transfer anaparası bu iki listeye eklenmez.

Her liste 50'lik sayfalama kullanır; toplam tutar ve kayıt adedi bütün güne aittir. **Önceki/Sonraki** toplamı değiştirmez. Kayıtsız gün, yükleme, hata ve yeniden deneme durumları vardır. Ayrıntı yeni bir okuma yapar; arada işlem eklenmişse son kart okumasından farklı bir tutar görülebilir. Pencere kapanınca kartlar yenilenir.

Liste API'si:

```text
GET /api/v1/tenants/{tenantId}/reports/daily/movements?date=2026-11-01&kind=Collections&offset=0&limit=50
GET /api/v1/tenants/{tenantId}/reports/daily/movements?date=2026-11-01&kind=Outflows&offset=0&limit=50
```

`date` zorunlu tek bir ISO gündür; özetle aynı tarih aralığı geçerlidir. `kind` yalnız `Collections` veya `Outflows`; `offset >= 0`, `limit` 1–100. Eksik/yinelenen tarih veya tür, geçersiz tarih/tür/sayfalama 400 döndürür. Yanıt `date`, `kind`, `totalAmount`, `totalCount`, `offset`, `limit`, `hasMore`, `entries` içerir. Toplamlar ve sayfa aynı Repeatable Read transaction'ından gelir. Aktif Owner, tenant filtreleri/RLS ve `no-store` uygulanır; kayıt değiştirmez ve migration gerektirmez.

Dosyalar: [DailyMoneyMovementQuery](../Islek.Infrastructure/Reports/DailyMoneyMovementQuery.cs), [DailyMoneyMovementsDialog](../Islek.Web/Components/DailyMoneyMovementsDialog.razor), [başlangıç tarihi/metrik parametreli satış raporu](../Islek.Web/Components/SalesReportDialog.razor).

Doğrulama: `--blazor-daily-overview-only` beş kartı açıp günlük filtreleri ve seçili satış metriğini kontrol eder; tahsilatta önceki gün/boş güne geçiş, para çıkışında 51 kayıtla iki sayfa, değişmeyen toplam, hata/yeniden deneme ve 390/320 px görünüm doğrulanır. `--blazor-reports-only` mevcut rapor/Genel Bakış akışlarının korunduğunu doğrular. Her iki Chrome akışı başarılı; tam .NET/PostgreSQL paketi **323/323**, başarısız/atlanan yok. Test sunucuları kapatılmış ve geçici veritabanları kaldırılmıştır.

### 8.4 Ürün ve cari kartlarının tam sayımı

**Genel bakış → Kart özeti** artık **Ürün kartları**, **Müşteri kartları** ve **Tedarikçi kartları** başlıklarıyla tüm kayıtlı adetleri gösterir. Liste uzunluğu veya ilk 100 kayıt sınırı bu sayıları etkilemez. Ürünleriniz önizlemesi ilk beş ürünü gösterir; hazırlık adımları da sunucu sayımlarıyla belirlenir.

Sayım kapsamı mevcut ürün/cari kataloglarıyla aynıdır:

- Stok ve hizmet ürünleri, arşivlenmiş ürünler dahil sayılır. Adet ürün kartı sayısıdır; stok miktarı değildir.
- Müşteri ve tedarikçi sayıları cari rollerine göre hesaplanır; çift rollü bir cari iki grupta da sayılır.
- Genel Müşteri mevcutsa müşteri sayısına dahildir. Pasif cari kayıtları da katalog kapsamından çıkarılmaz.
- `partyCount` tekil cari sayısıdır; müşteri ve tedarikçi toplamı yerine kurulum ilerlemesinde kullanılır.
- Yüklemede veya hatada eski/sıfır tutar yerine “—” gösterilir; hata sonrası **Yeniden dene** tüm kart verilerini yeniler. İşletme değişiminde eski sayım yanıtı uygulanmaz.

```text
GET /api/v1/tenants/{tenantId}/overview/card-counts
```

Yanıt yalnız `productCount`, `partyCount`, `customerCount`, `supplierCount` alanlarını içerir. Ürün ve cari sayımları aynı Repeatable Read görüntüsünden alınır. Mevcut katalogları okuyabilen aktif Owner/Employee/Cashier erişebilir; finansal tutar veya kişisel bilgi içermez. Anonim istek 401, üyelik olmayan/pasif işletme isteği 403; yanıtlar `no-store` politikasındadır. Günlük mali raporların Owner şartı korunur. Yeni tablo veya migration yoktur.

Dosyalar: [OverviewCardCountsQuery](../Islek.Infrastructure/Reports/OverviewCardCountsQuery.cs), [OverviewController](../İşlek.Api/Modules/Overview/OverviewController.cs), [OverviewDashboard](../Islek.Web/Components/OverviewDashboard.razor).

[OverviewCardCountsTests](../Islek.Tests/Reports/OverviewCardCountsTests.cs) üç gerçek PostgreSQL testiyle 121 ürün/122 tekil cari, çift roller, arşiv/Genel Müşteri, boş işletme, tenant geçişi, aynı snapshot ve rol/aktif üyelik erişimini doğrular. Chrome `--blazor-reports-only` akışı 113 ürün, 102 müşteri ve 101 tedarikçiyle tüm kartların 100 sınırını aştığını; sayım isteği hatası/yeniden denemeyi ve geciken sayım yanıtıyla işletme değişimini doğrular.

Tam sayım teslimi sonucu: tam .NET/PostgreSQL paketi **326 başarılı, 0 başarısız, 0 atlanan**. Chrome `--blazor-reports-only` ve `--blazor-daily-overview-only` başarılı; günlük kartlar ile çalışan/kasiyer ekranları korunuyor. Geçici sunucular kapatıldı ve test veritabanları kaldırıldı.

### 8.5 Gün sınırı ve farklı işlem tarihleri kabulü

Bu kabul adımı uygulama iş kurallarını değiştirmeden mevcut PostgreSQL testlerini güçlendirir. Kanıtlar [DailyOverviewTests](../Islek.Tests/Reports/DailyOverviewTests.cs) içindedir:

| Kabul | Test ve doğrulama |
| --- | --- |
| Türkiye gece yarısı | `Default_day_uses_one_clock_read_and_Istanbul_midnight`: 1 ve 2 Kasım için farklı satış/tahsilat/gider kayıtlarıyla UTC 20:59:59 ve 21:00:00 sınırları kontrol edilir. Türkiye günü sırasıyla 1 ve 2 Kasım olur; yalnız seçilen günün tutarları gelir |
| İstek içinde tek gün | Aynı testte ikinci saat okuması gece yarısını aşacak şekilde saat sağlayıcısı ilerler; sorgunun saati yalnız bir kez okuduğu doğrulanır |
| Açık tarih varsayılan günü geçersiz kılar | Türkiye'de 2 Kasım olduğunda açıkça 1 Kasım istenir; `today` 2 Kasım kalır, `date` ve tutarlar 1 Kasım'dır |
| Peşin karma ödeme | `Checkout_split_and_opening_only_collection_are_counted_without_sale_or_allocation_duplicates`: 600 TL nakit + 400 TL POS ve 900 TL devir tahsilatı toplam 1.900 TL; aynı satış isteğinin tekrarı yeni ödeme üretmez |
| Ayrı işlem günleri | `Sale_split_payment_bulk_collection_product_return_and_cash_refund_belong_to_their_own_days`: satış, nakit+banka tahsilatı, toplu tahsilat, ürün iadesi ve para iadesi beş ayrı günde kontrol edilir |
| Toplu tahsilatın satış/devir payları | Aynı senaryoda 90 TL ana tahsilat iki satışa 40/20 TL ve devre 30 TL dağılır. İki satış alt ödemesi ve üç dağıtım olmasına rağmen günlük liste bir adet 90 TL belge gösterir |
| Tekrar istek ve mutabakat | Bağımsız ödeme, toplu tahsilat ve para iadesi aynı anahtarla tekrar kontrol edilir; tutar artmaz. Günlük özet, tarihli para hareketi listesi, satış raporu ve hesap hareketleri her gün karşılaştırılır |

Beş günlük senaryonun bağımsız beklenen tutarları:

| İşlem günü | Satış, KDV hariç | Ürün iadesi, KDV hariç | Müşteri tahsilatı | Müşteriye para iadesi / para çıkışı |
| --- | --- | --- | --- | --- |
| 1 Kasım | 150 TL | 0 TL | 0 TL | 0 TL |
| 2 Kasım | 0 TL | 0 TL | 60 TL: 40 nakit + 20 banka | 0 TL |
| 3 Kasım | 0 TL | 0 TL | 90 TL: iki satış + devir | 0 TL |
| 4 Kasım | 0 TL | 50 TL | 0 TL | 0 TL |
| 5 Kasım | 0 TL | 0 TL | 0 TL | 40 TL |
| 6 Kasım, boş gün | 0 TL | 0 TL | 0 TL | 0 TL |

Ürün iadesi günü net satış −50 TL olur; para çıkışı henüz oluşmaz. Ertesi gün para iadesi 40 TL çıkış oluşturur ve önceki günün satış/iade toplamını değiştirmez. Dönem boyunca bu olayların hesaplara net etkisi `60 + 90 − 40 = 110 TL`'dir. Tarihler test verisidir; gerçek işletme verisine kayıt eklenmez.

Doğrulama komutu:

```sh
python3 scripts/dev-db.py test --filter 'FullyQualifiedName~Islek.Tests.Reports'
```

Sonuç: **23 başarılı, 0 başarısız, 0 atlanan** rapor testi. Bu adımda yalnız testler ve dokümantasyon değişti; UI/API iş kuralları ve veritabanı şeması değişmedi. Önceki 326 testlik tam paket sonucu tam sayım teslimine aittir; bu adımda rapor testleri çalıştırıldı.

### 8.6 100 üzeri mali kayıt ve rapor mutabakatı

`Totals_include_every_record_and_isolate_tenants_and_dates_including_empty_days` testi gerçek kayıt servisleriyle aynı gün için aşağıdaki belgeleri oluşturur. Beklenen tutarlar sorgu sonucundan türetilmeden ayrıca doğrulanır:

| Kaynak | Kayıt sayısı | Beklenen toplam |
| --- | --- | --- |
| Satış | 101 | KDV hariç 1.010 TL; KDV 202 TL |
| Kısmi satış iadesi | 101 | KDV hariç 505 TL; KDV 101 TL |
| Müşteri tahsilatı | 101 | 1.212 TL |
| Müşteriye para iadesi | 101 | 606 TL |
| Tedarikçiye ödeme | 101 | 202 TL |
| İşletme gideri | 101 | 101 TL |
| POS komisyonu | 101 | 10,10 TL |
| Tedarikçiden para iadesi | 101 | 101 TL, ayrı para girişi |

Bu veride net satış **505 TL**, KDV dahil net satış **606 TL**, para çıkışı **919,10 TL**, işletme hesaplarına net etki **393,90 TL**'dir. Mal girişi ve alış iadesi de gerçek kayıtlarla oluşturulur; bunlar tahsilat/para çıkışı belgesi olarak tekrar sayılmaz. Tedarikçiden para iadeleri para çıkışı veya müşteri tahsilatı listesine eklenmez.

Kontroller:

- Tahsilat listesinin 101, para çıkışı listesinin **404** kaydı vardır. Para çıkışının dört kaynak türünün her biri 101 kayıt içerir; tür bazında adet/tutarlar günlük kartın alt toplamlarıyla karşılaştırılır.
- Listeler hem **50** hem **100** satırlık sayfalarla sonuna kadar okunur. Her sayfada genel toplam/adet aynı kalır; dönen bütün satırlar ayrıca toplanarak genel tutarla karşılaştırılır. Böylece yalnız başlıktaki toplamın doğruluğuyla yetinilmez.
- `(Source, Id)` kimliklerinde tekrar veya eksik yoktur; aynı sayfa tekrar okununca sıra değişmez. Son sayfanın satır sayısı, `hasMore`, son sayfa ötesi boş sonuç ve boş gün kontrol edilir. Sayfa dışına çıkıldığında genel toplam kaybolmaz.
- Satış/iade/KDV ve KDV dahil net toplamlar mevcut **satış raporuyla** karşılaştırılır.
- Gider/komisyon tutarları ve 101'er belge adedi **kârlılık raporuyla** karşılaştırılır. `Para çıkışı − müşteri para iadesi − tedarikçi ödemesi = kârlılık raporunun toplam gideri` bu kapsamda doğrulanır.
- Günlük net para hareketi, açılışlar hariç **hesap hareketleri toplamıyla** eşittir. Transfer anaparasının iki bacağı birbirini götürür; komisyon bir kez kalır.
- Başka işletme ve işletme bağlamı olmayan sorgularda bu veriler görünmez.

Doğrulama: `python3 scripts/dev-db.py test --filter 'FullyQualifiedName~Islek.Tests.Reports'` → **23 başarılı, 0 başarısız, 0 atlanan**. Mevcut hacim testi genişletildi; yeni üretim kodu, UI veya migration eklenmedi. Bu işlevsel bir mutabakat kontrolüdür; eşzamanlı yoğun kullanım için performans ölçümü değildir.

### 8.7 A1 son paket kabulü

1 Kasım 2026 son halinde bütün A1 alt görevleri gözden geçirildi ve doğrulamalar yeniden çalıştırıldı:

| Kontrol | Sonuç | Kapsam |
| --- | --- | --- |
| `python3 scripts/dev-db.py test` | **327 başarılı, 0 başarısız, 0 atlanan** | Güncel tüm .NET/PostgreSQL testleri; A1 rapor, güvenlik, sayım ve hacim senaryoları dahil |
| `smoke-ui.py --blazor-daily-overview-only` | **Başarılı** | Beş kart, sunucu tarihi, doğru tutarlar, tarihli rapor/liste, sayfalama, boş gün, hata/yeniden deneme, 1440/390/320 px, rol/işletme değişimi ve çıkış |
| `smoke-ui.py --blazor-reports-only` | **Başarılı** | Mevcut satış/kârlılık raporları, stok/vade geçişleri, 113 ürün/102 müşteri/101 tedarikçi, sayım hatası/yeniden deneme ve geciken yanıt |
| Doküman ve takip listesi | **Tamamlandı** | Hesaplama sözleşmeleri, kullanım, sınırlar, test kanıtları, A1 checkbox'ları ve A2 geçişi |

Chrome komutları `.local/browser-venv/bin/python scripts/browser/smoke-ui.py` üzerinden çalıştırıldı. Testler geçici veritabanlarını kullandı; tarayıcı testlerinin kendi API süreçleri kapatıldı ve veritabanları kaldırıldı. `git diff --check` ve yerel doküman bağlantıları kontrol edildi.

**Kabul kararı:** günlük kartlar doğru mali toplamlarla mevcut Genel Bakış'ta çalışıyor; stok/vade kartları ve mevcut rapor akışları korunuyor. A1 takip listesinin bütün maddeleri tamamlandı. Bu kabul yerel geliştirme/test kapsamındadır; kalıcı HTTPS/Linux yayını ve pilot hazırlığı A0 kapsamında izlenmeye devam eder. Bu adımda yeni özellik, migration veya commit/push yapılmadı.

## 9. Sonraki görev ve mevcut kod dayanakları

Sıradaki paket: **A2 — Müşteri bazlı güncel alacak yaşlandırma**. İlk checkbox: **İlk sürümün bugünkü borcu raporladığını açıkça tanımla.** Mevcut satış bazlı vade takibi üzerine müşteri toplamı ve açık satış/devir kalemleri kapsamı belirlenecek; geçmiş tarih itibarıyla yaşlandırma sonraki ayrı teslimdir. A2 bu kabul adımında uygulanmadı.

- [Satış raporu sorgusu](../Islek.Infrastructure/Reports/SalesReportQuery.cs): kayıtlı satır net/KDV tutarları, işlem tarihi ve mevcut toplamlar.
- [Toplu tahsilat servisi](../Islek.Infrastructure/Payments/CustomerCollectionService.cs): ana belge, dağıtımlar ve satış ödeme alt kayıtları.
- [Satış ödemesi modeli](../Islek.Domain/Payments/SalePayment.cs): `CollectionId` ile bağımsız/dağıtım ödemesi ayrımı.
- [Hesap hareketleri](../Islek.Domain/Finance/FinancialAccount.cs): kaynak tipleri, işaretler ve transferin net girişi.
- [Transfer ve komisyon modelleri](../Islek.Domain/Finance/AccountTransfer.cs): komisyon gideri ve brüt/net tutarlar.
- [Dönemsel kârlılık rehberi](donemsel-karlilik.md): para çıkışı ile gider/kâr ayrımı.
