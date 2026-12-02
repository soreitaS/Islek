# Müşteri bazlı güncel alacak yaşlandırma

Tarih: **4 Kasım 2026**. Durum: **A2 tamamlandı ve paket kabulü geçti: 336/336 .NET/PostgreSQL testi, iki A2 Chrome akışı başarılı.** Takip: [A2 görev listesi](../Islek.Tests/roadmap/README.md#2-a2--müşteri-bazlı-güncel-alacak-yaşlandırma). Önceki sözleşme adımlarındaki uygulama durumu notları o adımların tarihçesidir; güncel uygulama bölüm 13–15, [son kabul](#16-a2-senaryoları-ve-paket-kabulü) bölüm 16 altında izlenir.

## 1. İlk sürümde bugünkü borç ne demek?

**Bugünkü borç, rapor okunurken seçili işletmenin kesinleşmiş kayıtlarında müşteriden tahsil edilebilir durumda olan pozitif açık satış ve müşteri devir kalemlerinin toplamıdır.** Bu tanım gün içindeki yeni satış, tahsilat, iade veya devir düzeltmesi kesinleştikçe değişir. Müşterinin toplamı, kendisine ait açık kalemlerin toplamıdır.

Raporun önerilen adı **Müşteri alacak yaşlandırma**; tarih açıklaması **Türkiye günü · Güncel kayıtlı açık borç** olacaktır. Görünen gün sunucudan gelir. “Bugünkü” ifadesi yalnız bugün yapılan satışları veya yalnız bugün vadesi gelenleri ifade etmez; önceki günlerden kalan borçlar ve vadesi henüz gelmeyen açık kalemler de kapsamdadır.

İlk sürümde tarih seçimi bulunmaz. Güncel veri, isteğin tutarlı veritabanı görüntüsünden okunur. Bir önceki günün kapanış bakiyesini ya da istenen geçmiş bir tarihin bakiyesini yeniden kurma, takip listesindeki **A2.1** kapsamındadır.

## 2. Raporun günü ve kayıt kapsamı

- İstek başlangıcında `TimeProvider` ile UTC anı bir kez alınır; `Europe/Istanbul` üzerinden `today` belirlenir. Tarayıcı veya sunucunun yerel saat dilimi esas alınmaz.
- `today`, vadenin gecikmiş/bugün/gelecek olarak değerlendirilmesinin referansıdır. Dilim sınırları bölüm 6'da tanımlıdır.
- Özet, müşteri satırları ve açık kalem ayrıntıları aynı okumada tutarlı olmalıdır. Sayfalama tüm kapsamın toplamını değiştirmez.
- İlk sürüm mevcut açık kalem hesapları gibi **tüm kesinleşmiş kayıtları** kullanır; `OperationDate <= today` şeklinde yeni bir kesim uygulanmaz. Sisteme ileri işlem tarihiyle kesinleştirilmiş satış, tahsilat veya iade varsa güncel kalan tutarı etkiler. Bu nedenle rapor bir tarih sonu kapanışı olarak sunulmaz; arayüzde **İleri işlem tarihli kesinleşmiş kayıtlar güncel bakiyeye dahildir** açıklaması yer almalıdır.
- `CreatedAtUtc` de mali tutarı süzmek için kullanılmaz. Sisteme bugün girilen geçmiş tarihli kayıt kesinleştikten sonra güncel açık borcu etkiler.
- Satışın vadesi değiştirilmişse mevcut en son geçerli vade kullanılır. Eski bir vade veya eski devir revizyonu bugünkü borcu temsil etmek üzere seçilmez.
- İstek sırasında gün değişse bile aynı yanıtın tüm gruplarında istek başlangıcında belirlenen tek `today` kullanılır. Yenileme yeni gün/veri görüntüsü alır.

API yanıtında `today`, `timeZone` ve `requestedAtUtc` bilgileri bulunur. `requestedAtUtc` sorgu başlangıcıdır; kesin bir muhasebe kapanış anı veya veritabanı snapshot zamanı olarak adlandırılmaz.

## 3. Hangi borçlar kapsama girer?

| Kaynak / durum | İlk sürüm kapsamı |
| --- | --- |
| Önceki günlerdeki veya bugünkü açık satış | Güncel pozitif kalan tutarıyla dahil |
| Kısmi tahsil edilmiş satış | Sadece kalan borcu dahil |
| Ürün iadesi veya müşteriye para iadesi bulunan satış | Mevcut satış kapama hesaplarıyla bulunan güncel kalan tutarı esas alınır; ayrıntılı formül sonraki görevde tanımlanır |
| Müşteri tarafındaki pozitif devir borcu | Güncel devir revizyonu ve bu devre dağıtılmış tahsilatlar dikkate alınarak kalan kısmı dahil |
| Vadesi gelmemiş veya vadesiz açık kalem | Toplam açık borca dahil; uygun grupta gösterilecek |
| Kapanmış veya sıfır kalan kalem | Pozitif açık borç toplamına eklenmez |
| Aynı carinin tedarikçi tarafı | Müşteri alacağına otomatik mahsup edilmez |
| Negatif müşteri devri / müşteriye geri ödeme yükümlülüğü | Pozitif açık kalemlerden otomatik düşülmez; ayrı gösterim kuralı ilgili A2 görevinde belirlenecek |
| Sepet, taslak, bekleyen veya başarısız komut | Kesinleşmiş borç/tahsilat sayılmaz |
| Ödeme sözü, görüşme veya hazırlanmış WhatsApp mesajı | Borcu kapatmaz; tahsilat belgesi gerekir |

Tutarlar **TRY ve KDV dahil kayıtlı borç tutarlarıdır**. A1 satış kartının KDV hariç cirosuyla aynı büyüklük değildir. Güncel ürün fiyatı, KDV oranı veya maliyet üzerinden eski belge yeniden hesaplanmaz.

Müşteri rolündeki cariler, pozitif açık kalemleri varsa rapora girer. Aynı cari hem müşteri hem tedarikçi olabilir; müşteri tarafı izlenir. Pasif cari veya arşivlenmiş ürün, geçmişten kalan borcu gizlemek için filtrelenmez. Pasif cariye yeni tahsilat girişinde mevcut aktiflik kuralları geçerli kalır; raporda görünmesi yeni işlem yetkisi vermez.

Genel Müşteri'nin mevcut peşin satış kuralı açık borç bırakmaz; sıfır açık kalem nedeniyle normalde bu raporda satır oluşturmaz. Yeni bir cari/rol veya avans modeli bu ilk kapsam göreviyle eklenmez.

## 4. Mutabakatın sınırı

Hedef eşitlik **müşterinin pozitif açık borcu = açık satış kalanları + pozitif müşteri devir kalanları**dır. Toplu tahsilatın satış/devir dağıtımları aynı paranın iki kez düşülmesine neden olmamalıdır. Detay formülleri ve mutabakat sorguları sonraki A2 görevleridir.

Birleşik cari ekstre neti müşteri ve tedarikçi hareketlerini birlikte gösterebilir. Bu net değer doğrudan müşteri yaşlandırma toplamı diye kullanılmaz. Örneğin müşteriden 1.000 TL alacak ve aynı cariye tedarikçi olarak 600 TL borç varsa yaşlandırılacak müşteri alacağı **1.000 TL**'dir; birleşik ekstre neti **400 TL** olabilir. Aradaki fark ilgili tarafların ayrımıyla açıklanmalıdır.

İlk erişim kapsamı işletme sahibidir; başka işletmelerin kalemleri ve kasiyerin finansal toplam erişimi kapsam dışındadır. Owner/tenant/RLS ve önbellek kontrolleri ilgili A2 geliştirme görevinde uygulanıp doğrulanacaktır.

## 5. Kapsam kabul örnekleri

| Örnek | Beklenen yorum |
| --- | --- |
| Geçen ayki 1.000 TL satışa bugün 300 TL tahsilat | Güncel açık satış borcu 700 TL; yalnız bugünün satışlarına bakılmaz |
| Aynı müşterinin iki satışında 700 ve 200 TL, devirde 100 TL açık | Müşteri toplamı 1.000 TL; belge sayfalaması toplamı değiştirmez |
| Borcun vadesi gelecek hafta | Açık borca dahil; gecikmiş diye gösterilmez |
| Devir borcunda vade yok | Açık borca dahil; yaşını tahmin etmek için devir tarihi vade yerine kullanılmaz |
| 700 TL açık satışa, gelecek işlem tarihli 100 TL tahsilat şimdi kesinleştirilir | Mevcut güncel kayıt yaklaşımında açık tutar 600 TL olur; ilk sürüm bugünün sonuna göre tarih kesimi uygulamaz |
| Sonradan geçmiş tarihli satış veya devir düzeltmesi kesinleşir | Yeni okumada güncel bakiye değişir; eski rapor yeniden oluşturulmuş sayılmaz |
| Gün içinde borç tamamen tahsil edilir | Yenilemede pozitif açık kalem kapanır; eski tutar saklanmış kapanış bakiyesi gibi gösterilmez |

Bu örnekler kapsam kararlarıdır. Yeni A2 sorgusunun otomatik testleri ve ekran kabulü ilgili geliştirme görevlerinde eklenecek; bu turda test çalıştırılmasını gerektiren uygulama kodu değiştirilmedi.

## 6. Vade ve gecikme grupları

Gruplama birimi **pozitif kalan tutarı olan açık kalemdir**. Her kalem yalnız bir gruba girer; müşterinin farklı kalemleri farklı gruplarda bulunabilir. Dağıtılan tutar orijinal satış toplamı değil güncel açık kalanın KDV dahil tutarıdır. Kapanmış/sıfır kalemler bu gruplara eklenmez.

`T`, isteğin başlangıcında belirlenen Türkiye günü; `V`, kalemin güncel geçerli vadesidir. Vade varsa gecikme farkı `d = T.DayNumber − V.DayNumber` olarak takvim günü üzerinden tanımlanır. Saat farkı veya 24 saatlik süre yuvarlaması kullanılmaz. Vade yoksa `d` boş kalır; sıfır gün gecikmiş varsayılmaz.

| Görünen grup | Önerilen sözleşme anahtarı | Kesin koşul |
| --- | --- | --- |
| Vadesi gelmemiş | `NotDue` | Vade var ve `d < 0`, yani `V > T` |
| Bugün vadeli | `DueToday` | Vade var ve `d = 0`, yani `V = T` |
| 1–30 gün gecikmiş | `Overdue1To30` | `1 <= d <= 30` |
| 31–60 gün gecikmiş | `Overdue31To60` | `31 <= d <= 60` |
| 61–90 gün gecikmiş | `Overdue61To90` | `61 <= d <= 90` |
| 90+ gün gecikmiş | `OverdueOver90` | `d > 90`, yani **91 gün ve üzeri** |
| Vadesiz | `Unscheduled` | Güncel vade yok; `V = null` |

“90+” etiketi bu sözleşmede **90 günü aşan** demektir. Tam 90 gün geciken tutar **61–90** grubundadır; iki kez sayılmaz. Ekrandaki açıklamada “91 gün ve üzeri” gösterilmelidir. Aynı şekilde 30 ve 60 gün kendi alt dilimlerinde kalır; sonraki dilim 31 ve 61'de başlar.

Vadesi gelmemiş grup gelecekteki bütün vadeleri kapsar. Mevcut satış bazlı vade ekranındaki “Önümüzdeki 7 gün” ve daha sonraki gelecek vadeler, A2'de bu tek grubun kapsamındadır. Mevcut ekranın enum veya filtre sözleşmesi bu doküman göreviyle değiştirilmez.

Vadesiz kaleme satış/devir tarihi kullanılarak vade tahmin edilmez. İlk sürümde devir modelinin vade alanı bulunmadığı için müşteri devir açık kalanı **Vadesiz** grubundadır. Güncel vadesi kaldırılmış bir satış da aynı gruba girer. Ödeme sözü ayrı bir takip bilgisidir; satışın vadesi yerine geçirilmez.

### 6.1 Grup toplamları ve müşteri satırı

Müşteri için yedi grubun tutarı, o müşterinin ilgili gruba giren açık kalemlerinin toplamıdır:

`Müşteri toplam açık borcu = Vadesi gelmemiş + Bugün vadeli + 1–30 + 31–60 + 61–90 + 90+ + Vadesiz`

**Geciken toplam**, yalnız dört gecikme diliminin toplamıdır: `1–30 + 31–60 + 61–90 + 90+`. Bugün vadeli ve vadesiz tutarlar bu toplamda yer almaz. **Tüm açık borç** yedi grubun toplamıdır. “Tümü” ve “Geciken” birer birleşik görünüm/filtre olabilir; sekizinci/dokuzuncu bağımsız grup gibi toplamın üzerine eklenmez.

Müşterinin tamamı en eski borcunun grubuna taşınmaz. Örneğin aynı müşterinin 700 TL gecikmiş, 200 TL bugün vadeli ve 100 TL vadesiz kalemi varsa toplamı 1.000 TL; geciken toplamı yalnız 700 TL'dir.

Açık kalem adedi gruplar arasında toplanabilir; her kalem bir kez sayılır. Müşteri adedi ise ilgili kapsamdaki tekil cari sayısıdır. Aynı müşteri birden fazla grupta olabileceğinden grup müşteri adetleri genel müşteri adedini bulmak için toplanmaz.

### 6.2 Sınır ve yenileme kabul örnekleri

Türkiye günü **4 Kasım 2026** ve her satırda pozitif açık tutar olduğu varsayımıyla:

| Güncel vade | Gün farkı `d` | Beklenen grup |
| --- | --- | --- |
| 5 Kasım 2026 | −1 | Vadesi gelmemiş |
| 4 Kasım 2026 | 0 | Bugün vadeli |
| 3 Kasım 2026 | 1 | 1–30 gün gecikmiş |
| 5 Ekim 2026 | 30 | 1–30 gün gecikmiş |
| 4 Ekim 2026 | 31 | 31–60 gün gecikmiş |
| 5 Eylül 2026 | 60 | 31–60 gün gecikmiş |
| 4 Eylül 2026 | 61 | 61–90 gün gecikmiş |
| 6 Ağustos 2026 | 90 | 61–90 gün gecikmiş |
| 5 Ağustos 2026 | 91 | 90+ gün gecikmiş |
| Yok | Boş | Vadesiz |

Her sınır satırına 100 TL açık tutar verilirse tüm açık borç 1.000 TL; vadesi gelmemiş 100 TL, bugün vadeli 100 TL, 1–30/31–60/61–90 grupları ayrı ayrı 200 TL, 90+ ve vadesiz ayrı ayrı 100 TL olur. Geciken toplam **700 TL**'dir.

Yeni Türkiye gününde rapor yenilenince bugün vadeli kalem 1 gün gecikmiş olur; tam 30 gün 31'e, 60 gün 61'e ve 90 gün 91'e geçer. Açık kalan değişmediyse bu geçişler toplam borcu değiştirmez. Vadesiz kalem yalnız gün değişti diye gecikmiş gruba taşınmaz. Aynı yanıt içinde gece yarısı geçişi grupları farklı günlere göre hesaplatmaz.

Bu tablo ve eşitlikler sorgu/ekran geliştirmesinin kabul sözleşmesidir. Şu aşamada API alanı veya çalışan gruplama sorgusu eklenmedi; sözleşme anahtarları önerilen adlardır. Tarih farkları ve örnek toplamları doküman kontrolünde doğrulandı; gerçek A2 sorgu testleri ilgili geliştirme adımında yazılacak.

## 7. Güncel vadenin seçimi ve değişikliklerin etkisi

Gecikme **satışın güncel vadesinden** hesaplanır. Satış/ödeme/iade tarihi, vade değişikliğinin kayıt zamanı ve ödeme sözü gecikmenin başlangıcı olarak kullanılmaz.

### 7.1 Geçerli vade kaynağı

Her satış için aynı işletme/satışa ait kesinleşmiş `SaleDueDateChange` kayıtları incelenir:

1. Hiç değişiklik kaydı yoksa `Sale.DueDate` kullanılır. Bu ilk vade boşsa kalem vadesizdir.
2. Değişiklik varsa **en büyük `Revision`** değerine sahip kaydın `DueDate` alanı kullanılır.
3. Son kaydın `DueDate = null` olması vadeyi kaldırır. İlk satış vadesine veya önceki dolu vadeye geri dönülmez.

Seçim mantığı mevcut vade servisiyle aynı olmalıdır:

```csharp
var latestChange = changes.OrderByDescending(x => x.Revision).FirstOrDefault();
var effectiveDueDate = latestChange is null ? sale.DueDate : latestChange.DueDate;
```

Bu, sözleşmeyi açıklayan örnektir; yeni A2 sorgu uygulaması değildir. `latestChange?.DueDate ?? sale.DueDate` kullanımı uygun değildir: son değişiklik vadeyi kaldırmışsa eski vadeyi yanlışlıkla geri getirir. En ileri/en erken vade tarihi, en büyük belge UUID'si veya en yeni `CreatedAtUtc` seçimin ölçütü değildir; sürüm sırası esas alınır.

Vade geçmişindeki `PreviousDueDate` önceki değeri/audit izini anlatır; güncel değer olarak kullanılmaz. `SaleDueDateChange.OperationDate` mevcut modelde satışın işlem tarihidir; vadenin yürürlüğe giriş tarihi olarak yorumlanmaz. Güncel A2, okuma görüntüsünde kesinleşmiş son revizyonu kullanır; vade geçmişine ayrıca tarih kesimi uygulanmaz.

Sorgu geçmişi satışla birleştirirken her revizyon için yeni bir açık kalem üretmez. Her satışın bir güncel vadesi ve bir açık kalan tutarı vardır. Tenant/satış eşlemesi ile vade, tutar ve özetin aynı veri görüntüsünden okunması sonraki sorgu görevinin koşuludur.

### 7.2 Gecikme hesabı ve yeniden gruplama

Güncel vade varsa `d = today.DayNumber − effectiveDueDate.DayNumber`; bölüm 6'daki koşullar bu değere uygulanır. Güncel vade yoksa gün farkı boş ve grup **Vadesiz** olur.

- Vadeyi ileri almak açık kalemi daha düşük gecikme dilimine, bugün vadeli veya vadesi gelmemiş gruba taşıyabilir.
- Vadeyi geri almak kalemi gecikmiş gruba taşıyabilir. Geçmiş bir tarih, mevcut kurallar içinde geçerli bir vade olabilir; bugün öncesi diye kendiliğinden reddedilmez.
- Vadeyi kaldırmak açık tutarı Vadesiz grubuna taşır. Yeniden vade atamak yeni revizyon oluşturur; kalem yeni tarihe göre gruplandırılır.
- Vade değişikliği tek başına açık tutarı, müşteri toplam borcunu, stok veya para hareketlerini değiştirmez. Aynı kalan tutar eski gruptan çıkarılıp yeni gruba alınır.
- Kısmi tahsilat sonrası kalan tutarın tamamı o satışın tek güncel vadesine bağlıdır; eski/yeni vadeye dağıtılmaz. Taksit planı bu kapsamda yoktur.
- Kapanmış satışta vade değişse de pozitif açık tutar oluşmadıkça yaşlandırma listesine geri girmez. Mevcut peşin satışta vade değiştirme engeli korunur.
- Bir ödeme sözü kaydetmek vade revizyonu oluşturmaz ve yaşlandırmayı değiştirmez.

Mevcut vade işlemlerinde yeni vade satış tarihinden önce veya 2100-12-31'den sonra olamaz; gerekçe ve beklenen revizyon gerekir. Bu görev bu yazma kurallarını değiştirmez. Eşzamanlı eski sürüm, farklı gövdeli aynı anahtar veya başarısız/geri alınmış komut yeni bir geçerli vade oluşturmaz.

Aynı işlem anahtarıyla tekrar edilen başarılı komut önceki yanıtını döndürebilir. Bu sırada daha yüksek revizyon oluşmuşsa tekrar yanıtındaki eski vade güncel kabul edilmez; A2 her zaman okuduğu son revizyonu kullanır. Yenileme yeni bir okuma yapar; açık ekrandaki eski gruplar değiştirilmiş vadenin güncel sonucu gibi sunulmaz.

### 7.3 Vade değişikliği kabul örneği

Türkiye günü **4 Kasım 2026**, satış tarihi **1 Eylül 2026**, açık kalan **700 TL** olsun. Aşağıdaki adımlarda yalnız vade değişir:

| Adım | Seçilen güncel vade | Gecikme | Beklenen grup / tutar |
| --- | --- | --- | --- |
| İlk satış; değişiklik yok | 5 Ekim 2026 | 30 gün | 1–30 gün gecikmiş / 700 TL |
| Revizyon 1: vade ileri alınır | 14 Kasım 2026 | −10 gün | Vadesi gelmemiş / 700 TL |
| Revizyon 2: vade kaldırılır | Boş | Boş | Vadesiz / 700 TL; ilk satıştaki 5 Ekim kullanılmaz |
| Revizyon 3: yeniden geçmiş vade verilir | 4 Ekim 2026 | 31 gün | 31–60 gün gecikmiş / 700 TL |
| Revizyon 1 komutu aynı anahtarla tekrar kontrol edilir | Hâlâ revizyon 3: 4 Ekim | 31 gün | 31–60 gün gecikmiş / 700 TL; revizyon 1 yanıtı güncel durumu geriye almaz |

Bütün adımlarda toplam açık borç 700 TL'dir; her okumada tek grup bu tutarı taşır. Satış tarihi 1 Eylül'e göre bulunan 64 gün gecikme hesabında kullanılmaz. İlk vadesi boş olan ve hiç değişiklik kaydı olmayan bir satış için sonuç daima Vadesizdir; ödeme/iade tarihinden vade üretilmez.

Kısmi/tam tahsilatın kalan tutarı nasıl değiştirdiği bir sonraki A2 görevinin kapsamıdır. Buradaki örnekler doküman kabulüdür; yeni A2 API/UI veya hesaplayıcı eklenmedi.

## 8. Kısmi tahsilat ve iadeler sonrası açık satış hesabı

Her satışın hesabı mevcut `SaleSettlementQuery` sözleşmesiyle yapılır. Aşağıdaki kaynaklar aynı işletme ve **aynı satış kimliğiyle** alınır; güncel kapsam gereği işlem tarihine göre yeni bir kesim uygulanmaz. Kaydı olmayan toplam sıfırdır.

| Sembol | Kaynak | Anlamı |
| --- | --- | --- |
| `S` | `Sale.TotalAmount` | Satış anındaki iskonto sonrası, KDV dahil toplam |
| `R` | `SUM(SaleReturn.TotalAmount)` | Bu satışa ait kesinleşmiş ürün/hizmet iadelerinin KDV dahil toplamı |
| `P` | `SUM(SalePayment.Amount)` | Satış anı, sonradan doğrudan veya toplu tahsilat dağılımıyla oluşmuş bütün satış ödeme kayıtları |
| `F` | `SUM(SaleRefund.Amount)` | Bu satış için müşteriye gerçekten geri ödenen para |

```text
İadeler sonrası satış tutarı = S − R
Net ödenmiş tutar            = P − F
İşaretli kalan               = S − R − P + F
Açık satış borcu             = max(0, S − R − P + F)
Geri ödenecek tutar          = max(0, P − F − (S − R))
```

Yaşlandırma gruplarına yalnız **Açık satış borcu > 0** olan kalemler, bu kalan tutarla girer. Geri ödenecek tutar ayrıca korunur; müşterinin başka satışına veya tedarikçi borcuna kendiliğinden mahsup edilmez. Bu görünümün ayrıntılı sunumu ilgili A2 görevinde belirlenecek.

### 8.1 Tahsilatın bir kez düşülmesi

`P` bütün `SalePayment` kayıtlarını içerir; **`CollectionId != null` olan satış payları da dahildir**. A1'in para girişi toplamında toplu tahsilat ana belgesi sayılıyordu; burada ölçülen şey bu satışın ödenmiş payıdır.

- Karma ödemede nakit/kart/banka parçaları aynı satışın ayrı ödeme kayıtlarıdır; hepsi bir kez toplanır.
- Toplu tahsilatın bu satışa ayrılan payı mevcut `SalePayment` alt kaydında bulunur. `CustomerCollection.Amount` ve aynı payın `CollectionAllocation.Amount` alanı ayrıca eklenmez/düşülmez.
- Başka satışa veya müşteri devrine ayrılan pay bu satışın `P` tutarına girmez.
- Aynı tutarlı farklı ödeme belgeleri ayrı ayrı sayılır. Tutar üzerinden `Distinct` uygulanmaz; ödeme kaydının kimliği esas alınır.
- Kayıp yanıt sonrası aynı işlem anahtarının tekrar kontrol edilmesi yeni ödeme/iade oluşturmaz. Bekleyen, başarısız veya geri alınmış transaction hesaba girmez.

Örnek: 1.000 TL satışa 300 TL bağımsız tahsilat ve 200 TL toplu tahsilat payı uygulanmış; ayrıca 100 TL ürün iadesi olsun. `P = 500`, açık satış borcu `1.000 − 100 − 500 = 400 TL` olur. Toplu tahsilat ana belgesi toplam 1.000 TL olsa ve diğer payları başka satış/devirlere ayrılsa bile bu satıştan yalnız **200 TL** düşülür.

### 8.2 Ürün iadesi ve para iadesinin etkisi

Ürün iadesi `R`'yi artırarak satış yükümlülüğünü azaltır. Müşteriye para iadesi ise `F`'yi artırarak önceden alınmış net ödemeyi azaltır. Aynı işaretle iki kez satış iadesi olarak düşülmezler.

Mevcut servis yalnız geri ödenecek tutar kadar para iadesine izin verir. Bu nedenle geçerli bir para iadesi, negatif işaretli kalanı sıfıra yaklaştırır; kapalı satışı kendiliğinden yeniden borçlandırmaz. A2 raporu para iadesi veya otomatik mahsup kaydı oluşturmaz.

Negatif işaretli kalan **satış bazında** sıfıra sınırlandırılır; önce bütün satışları netleyip sonra müşteri toplamına `max(0, ...)` uygulanmaz. Örneğin bir satışta 200 TL geri ödeme yükümlülüğü, başka satışta 300 TL açık borç varsa yaşlandırılacak satış borcu **300 TL**'dir. 200 TL ayrı yükümlülüktür; otomatik olarak 100 TL net borca dönüştürülmez.

Kayıtlı `TotalAmount` ve ödeme tutarları TRY/kuruş esasındadır. Ürün kartının güncel fiyatı, maliyeti veya KDV oranıyla eski belge yeniden hesaplanmaz. Kısmi iade tutarı mevcut iade belgesindeki özgün satış/iskonto/KDV dağılımından alınır; miktara göre yeni bir tutar tahmini yapılmaz. Kalan tutar, satışın bölüm 7'de belirlenen güncel vadesine göre tek gruba atanır.

### 8.3 Hesap kabul örnekleri

Satırlar birbirinden bağımsızdır; bütün tutarlar KDV dahildir:

| Durum | `S` | `R` | `P` | `F` | Açık satış borcu | Geri ödenecek |
| --- | --- | --- | --- | --- | --- | --- |
| Tahsilat/iade yok | 1.000 | 0 | 0 | 0 | 1.000 | 0 |
| 300 TL kısmi tahsilat | 1.000 | 0 | 300 | 0 | 700 | 0 |
| 300 TL tahsilat ve 200 TL ürün iadesi | 1.000 | 200 | 300 | 0 | 500 | 0 |
| 800 TL tahsil edilmiş; 400 TL ürün iadesi | 1.000 | 400 | 800 | 0 | 0 | 200 |
| Aynı rakamlarda müşteriye 100 TL geri ödenmiş | 1.000 | 400 | 800 | 100 | 0 | 100 |
| 200 TL geri ödemenin tamamı yapılmış | 1.000 | 400 | 800 | 200 | 0 | 0 |
| Tam ürün iadesi; önceden 300 TL alınmış | 1.000 | 1.000 | 300 | 0 | 0 | 300 |
| Tam ürün iadesinin ardından 300 TL geri ödenmiş | 1.000 | 1.000 | 300 | 300 | 0 | 0 |
| 300 doğrudan + 200 toplu tahsilat payı; 100 TL ürün iadesi | 1.000 | 100 | 500 | 0 | 400 | 0 |

Her satırda `işaretli kalan = açık satış borcu − geri ödenecek tutar` eşitliği sağlanır. Açık borç ve geri ödenecek tutar aynı satış için aynı anda pozitif olmaz.

Bu görev hesap sözleşmesini mevcut kodla karşılaştırarak kesinleştirir. Yeni A2 sorgusunda formüllerin uygulanması, snapshot/tenant koruması ve gerçek kayıtlarla otomatik doğrulama ilgili geliştirme görevlerindedir. Bu adımda uygulama kodu değiştirilmedi; tablo ve tutar eşitlikleri doküman kontrolünde doğrulandı.

## 9. Müşteri devir açık kalemi ve vadesiz grup

Müşteri tarafı devri `PartyOpeningBalance.Side = Customer` olan kayıtlarla hesaplanır. Aynı carinin tedarikçi devri bu kaleme katılmaz. Mevcut modelde müşteri tarafında tek bir devir revizyon zinciri bulunur; her düzeltme ayrı bir açık borç olarak listelenmez.

### 9.1 Sabit kalem kimliği ve son bakiye

| Bilgi | Kullanılacak kaynak |
| --- | --- |
| Açık kalem kimliği | Aynı işletme/cari ve Customer tarafındaki **`Revision = 1` kaydının `Id`** değeri |
| Kalem türü | `Opening`; satış kimliğiyle karışmaması için tür ve kimlik birlikte kullanılır |
| Belge numarası ve devir tarihi | İlk kaydın `Number` ve `OperationDate` değerleri; mevcut toplu tahsilat sözleşmesiyle aynı |
| Güncel devir bakiyesi `B` | Aynı işletme/cari ve Customer tarafındaki en yüksek `Revision` kaydının **`Balance`** değeri |
| Devre tahsil edilmiş tutar `C` | `CollectionAllocation.OpeningBalanceId` ilk devir `Id` değerine eşit olan kesinleşmiş payların toplamı |
| Güncel revizyon | Son bakiyeyi veren kaydın `Revision` değeri; düzeltme geçmişi için saklanır |

İlk kayıt başlangıçta negatif bakiye taşımış olsa bile kalem kimliği değişmez; sonraki geçerli pozitif revizyon aynı ilk kimlikle izlenir. Yalnız ilk revizyonun pozitif bakiyeli olması şartı aranmaz. Son revizyonun belge kimliğine geçmek, geçmiş tahsilat paylarının kaybolmasına neden olacağından kullanılmaz.

`Balance` o revizyondaki **yeni toplam devir tutarıdır**. Bütün revizyonların `Balance` değerleri toplanmaz. `MovementAmount` ekstreye yazılan düzeltme farkıdır; güncel toplam bakiye yerine son fark kullanılmaz. Revizyon seçimi tarih veya belge numarası sıralamasıyla yapılmaz.

### 9.2 Açık devir tutarı

```text
B = Son Customer revizyonunun Balance değeri
C = İlk devir kimliğine bağlı CollectionAllocation.Amount toplamı
Açık müşteri devir borcu = max(0, B − C)
```

Devir kaydı yoksa açık devir sıfırdır ve kalem oluşturulmaz. Tahsilat payı yoksa `C = 0` kabul edilir. Yalnız pozitif açık kalan listeye ve toplamlara alınır; sıfır/negatif bakiyenin ayrı gösterimi sonraki A2 görevidir. Kaynaklar aynı tutarlı veri görüntüsünden, işletme/cari/taraf eşleşmesiyle okunmalıdır.

Devre ayrılan tahsilat için ayrıca `SalePayment` üretilmez; bu pay `CollectionAllocation` üzerinden izlenir. Toplu tahsilat ana belgesinin bütün tutarı, satışlara ayrılmış paylar veya aynı para girişinin cari/hesap hareketi `C`'ye tekrar eklenmez. Aynı tutarlı farklı dağıtımlar ayrı kayıttır; tutar üzerinden tekilleştirme yapılmaz.

Mevcut devir düzeltme servisi, bu kaleme tahsilat varsa yeni `Balance` değerinin tahsil edilmiş `C` toplamının altına indirilmesini engeller. Örneğin `C = 300` iken `B = 200` isteği reddedilir; geçerli son revizyon korunur. Rapor bu durumu yeni bir para iadesi veya mahsup kaydı üreterek çözmez. Aynı anahtarla kontrol edilen eski bir düzeltme güncel bakiyeyi geriye almaz; okuma yine en yüksek revizyonu kullanır.

### 9.3 Vadesiz grupta gösterim

Devir modelinde vade alanı yoktur. Açık devir kaleminin vadesi ve gecikme günü **boştur**; grubu `Unscheduled` olur. İlk devir tarihi, son düzeltmenin kayıt tarihi ve ödeme sözü vade yerine kullanılmaz. Eski tarihli devir sırf zaman geçtiği için gecikme dilimine taşınmaz.

Müşteri ayrıntısında kalem **Müşteri devri** türüyle, ilk devir numarası/tarihi ve güncel açık tutarıyla gösterilmelidir. Kayıt zamanı ve revizyon geçmişi, kaynak devir ayrıntısına ait bilgilerdir. Düzeltme satırları yeni borç satırları gibi eklenmez.

```text
Müşterinin Vadesiz toplamı = Vadesiz açık satışlar + Açık müşteri devir borcu
Müşterinin toplam açık borcu = Bütün açık satışlar + Açık müşteri devir borcu
```

Örneğin vadesiz satış 200 TL, vadeli satış 100 TL ve devir kalanı 700 TL ise Vadesiz **900 TL**, müşteri toplamı **1.000 TL** olur. Devir ayrı bir sekizinci vade grubu olarak tekrar eklenmez. Sonrasında 400 TL toplu tahsilatın 300 TL'si devre, 100 TL'si vadesiz satışa ayrılırsa Vadesiz **500 TL**, müşteri toplamı **600 TL** olur.

### 9.4 Devir düzeltmesi ve tahsilat kabul örnekleri

Aşağıdaki zincirde bütün tahsilat payları aynı ilk devir kimliğine bağlıdır:

| Adım | Geçerli `B` | Tahsil edilmiş `C` | Açık devir / Vadesiz katkısı |
| --- | --- | --- | --- |
| İlk revizyon | 1.000 TL | 0 TL | 1.000 TL |
| 300 TL tahsilat | 1.000 TL | 300 TL | 700 TL |
| Revizyon 2: toplam devir 1.200 TL yapılır | 1.200 TL | 300 TL | 900 TL |
| Revizyon 3: toplam devir 800 TL yapılır | 800 TL | 300 TL | 500 TL |
| Revizyon 4: toplam devir 300 TL yapılır | 300 TL | 300 TL | 0 TL; açık listeden çıkar |
| 200 TL'ye düzeltme isteği | 300 TL korunur | 300 TL | İstek reddedilir; açık tutar 0 TL kalır |
| Sonraki geçerli revizyon 5: toplam devir 600 TL yapılır | 600 TL | 300 TL | 300 TL; aynı kimlikle yeniden açık hale gelir |

Örnekte revizyon 2'nin ekstre farkı +200 TL iken yaşlandırmada kullanılan yeni toplam `B = 1.200 TL`'dir. Düzeltme tek başına tahsilat, kasa hareketi veya ciro oluşturmaz. Negatif müşteri devri, tedarikçi tarafı ve otomatik mahsup sınırlarının ayrı gösterimi bölüm 10'dadır.

Bu görev [mevcut açık kalem hesabı](../Islek.Infrastructure/Payments/CustomerCollectionService.cs) ve [devir servisi](../Islek.Infrastructure/Parties/PartyOpeningService.cs) üzerinden sözleşmeyi kesinleştirir. Yeni A2 sorgu/UI uygulaması eklenmedi; formül, revizyon örnekleri ve grup toplamları doküman kontrolünde doğrulandı. Gerçek A2 sorgusu için otomatik kabul testleri geliştirme adımında eklenecek.

## 10. Ters bakiye, avans ve tedarikçi tarafının ayrı gösterimi

A2 aynı carinin farklı yönlerdeki yükümlülüklerini **dört ayrı, sıfır veya pozitif tutarla** açıklar. Bir yöndeki tutar diğerinden otomatik düşülmez. Hesap bütün kesinleşmiş güncel kayıtları ve TRY/KDV dahil tutar esasını kullanır.

| Etiket | İçerik | Yaşlandırma gruplarına etkisi |
| --- | --- | --- |
| **Müşteriden açık alacak** (`A`) | Pozitif açık satış borçları + pozitif müşteri devir kalanı | Yedi grubun toplamını oluşturur |
| **Müşteri lehine tutar** (`C`) | Satışlardan müşteriye geri ödenecek toplam + müşteri lehine ters devir kalanı | Alacaktan düşülmez; gecikme/vadesiz gruplarına eklenmez |
| **Tedarikçiye açık borç** (`D`) | Alış belgelerinin pozitif kalan borçları + son Supplier devrinin pozitif bakiyesi | Müşteri alacağından düşülmez; ayrı bilgi olarak gösterilir |
| **Tedarikçiden alacak** (`E`) | Alışlardan tedarikçinin geri ödemesi gereken toplam + son Supplier devrinin negatif bakiyesinin büyüklüğü | Müşteri alacağına eklenmez; ayrı bilgi olarak gösterilir |

### 10.1 Ters tutarların kaynakları

Müşteri satışlarında bölüm 8'deki `Geri ödenecek tutar` kullanılır; her satışın pozitif alacağı ve geri ödeme yükümlülüğü ayrı hesaplanır. Bir satışın negatif kalanı başka satışın pozitif kalanıyla netlenmez.

Müşteri devri için bölüm 9'daki `B` son toplam bakiye, `C_devir` ilk devir kimliğine bağlanmış tahsilatlardır:

```text
İşaretli müşteri devir kalanı = B − C_devir
Pozitif devir alacağı        = max(0, B − C_devir)
Müşteri lehine devir tutarı  = max(0, C_devir − B)
```

Mevcut yazma kuralları tahsil edilmiş devrin bu tutarın altına düşürülmesini engeller. Geçerli negatif müşteri devrinde normalde `C_devir = 0` olur; örneğin −200 TL devir **200 TL müşteri lehine tutar** olarak gösterilir. Bu tutar ayrıca 200 TL “avans” adıyla ikinci kez toplanmaz.

Negatif devir avans gibi geçmişten taşınmış bir durumu temsil edebilir; kayıt türü bunun nedenini tek başına kanıtlamaz. Ekranda kaynak **Müşteri lehine devir** olarak gösterilir; açıklaması ayrıntıda okunabilir. İlk sürüm yeni bir avans hesabı, avans harcama veya otomatik mahsup hareketi oluşturmaz.

Tedarikçi alışlarında mevcut `ReceiptSettlementQuery` esas alınır: `Alış − alış iadesi − tedarikçi ödemesi + tedarikçiden para iadesi` işaretli kalanının pozitif kısmı `D`'ye, negatif kısmının büyüklüğü `E`'ye gider. Supplier devirde son revizyonun `Balance` değeri kullanılır. Mevcut tedarikçi ödeme kayıtları alış belgesine bağlıdır; bu ödemeler ayrıca Supplier devrinden düşülmez. Tedarikçi devrine ödeme/avans mahsubu için henüz bulunmayan bir dağıtım varsayılmaz.

### 10.2 Ekran ve liste kapsamı

- Ana **Açık alacaklar** görünümünde `A > 0` olan müşteriler bulunur. Satırdaki ana tutar ve vade grupları `A`'yı gösterir; `C`, `D` veya `E` nedeniyle daha küçük bir net tutar yazılmaz.
- Müşteri ayrıntısında **Diğer bakiyeler** alanı dört yönü ayrı etiketleriyle gösterir. Müşteri lehine tutar ayrıca **Satıştan geri ödenecek** ve **Müşteri lehine devir** kaynaklarına ayrılır; tedarikçi yönlerinde de alış/devir ayrımı korunur.
- `A = 0` ve `C`, `D` veya `E` değerlerinden en az biri pozitif olan müşteri için **Diğer bakiyeler** görünümü bulunmalıdır. Bu müşteriler kaybolmaz; bu görünüm pozitif alacak ve geciken toplamını artırmaz. Ana listeyle aynı müşteriyi iki kez toplamaya neden olacak birleşik sayaç kullanılmaz.
- Yalnız tedarikçi rolündeki cariler müşteri yaşlandırma listesine taşınmaz; mevcut cari/tedarikçi ekranlarında izlenir. Çift rollü müşteri için tedarikçi bilgisi ayrıca açıklanır. Pasiflik, mevcut bakiyeyi saklamak için kullanılmaz.
- Müşteri lehine tutar **Vadesiz** diye yaşlandırılmaz. Vadesiz grubu pozitif alacak kalemlerine aittir; ödeme yükümlülüğünün vadesini takip etme bu kapsamda yoktur.
- Birleşik ekstre neti gösterilecekse açıkça **Birleşik cari ekstre neti** denir. İşareti/yönüyle gösterilir; “tahsil edilecek tutar” veya yeni bir vade grubu diye sunulmaz. Ayrıntılı ekstre mutabakatı bir sonraki A2 görevidir.

### 10.3 İşlem sınırları

Toplu tahsilat ekranı yalnız seçilen pozitif açık satış/devir kalemlerine ödeme dağıtır. `C`, `D` veya `E` değerleri seçili borcun ödenmiş payı gibi otomatik uygulanmaz. Raporu açmak ya da görünüm değiştirmek hiçbir stok/cari/hesap hareketi yazmaz.

Müşteriye para iadesi mevcut satışa bağlı `SaleRefund` ve o satışın geri ödeme sınırıyla yapılır. Müşteri lehine devir için olmayan bir satış seçilip para iadesi kaydedilmez. Aynı şekilde tedarikçiden para iadesi mevcut alış belgesine bağlıdır; negatif Supplier devri bu belgeye ait iade gibi gösterilmez. Yeni devir iade/mahsup işlemleri ayrı iş kapsamıdır.

### 10.4 Gösterim kabul örnekleri

Her satırda aynı cari müşteri rolüne sahiptir; pozitif ve ters kalemler kendi kaynak belgelerinde ayrı hesaplanmıştır:

| `A`: müşteriden alacak | `C`: müşteri lehine | `D`: tedarikçiye borç | `E`: tedarikçiden alacak | Ana listede yaşlandırılan | Birleşik ekstre neti örneği |
| --- | --- | --- | --- | --- | --- |
| 1.000 TL | 0 TL | 600 TL | 0 TL | 1.000 TL | +400 TL |
| 300 TL | 200 TL | 0 TL | 0 TL | 300 TL | +100 TL |
| 0 TL | 200 TL | 0 TL | 0 TL | 0 TL; Diğer bakiyeler görünümünde | −200 TL |
| 1.000 TL | 200 TL | 600 TL | 50 TL | 1.000 TL | +250 TL |

Örnek net değerler `A − C − D + E` ile açıklanır; bu eşitlik otomatik mahsup işlemi değildir. Grupların toplamı her zaman yalnız `A`'ya eşittir. Aynı satış/alış belgesinde pozitif kalan ve geri ödenecek tutar aynı anda pozitif olamaz; aynı caride farklı belgeler nedeniyle iki yön birlikte bulunabilir.

Bu adım mevcut satış/alış kapama ve devir modelleriyle gösterim sözleşmesini kesinleştirir. Yeni A2 sorgu/API/UI veya avans/mahsup işlemi eklenmedi. Kaynak yönleri ve örnek tutarlar doküman kontrolünde doğrulandı; otomatik kabul testleri sorgu/ekran geliştirmesinde eklenecek.

## 11. Açık kalem, müşteri toplamı ve cari ekstre mutabakatı

Mutabakat üç katmanda yapılır: **kalemler → müşteri/vade grupları → birleşik cari ekstre**. Amaç pozitif müşteri alacağını ekstre netine zorla eşitlemek değil, aradaki yön farkını bölüm 10'daki dört tutarla açıklamaktır. Karşılaştırmalar TRY, kayıtlı KDV dahil kuruş tutarları ve aynı işletme/cari kapsamındadır.

### 11.1 Kalemlerden müşteri ve grup toplamlarına

Her müşteri için:

```text
A = Pozitif açık satışların toplamı + Pozitif müşteri devir kalanı
A = Yedi vade grubunun tutar toplamı
Geciken = 1–30 + 31–60 + 61–90 + 90+
Vadesiz = Vadesiz açık satışlar + Pozitif müşteri devir kalanı
```

- Kalem anahtarı `(işletme, cari, tür, kaynak kimliği)` şeklindedir. Satış bir kez, müşteri devri ilk kayıt kimliğiyle bir kez yer alır. Vade/devir revizyonları veya tahsilat dağıtımları kalem sayısını çoğaltmaz.
- Her pozitif kalem bir gruba girer; hiçbir kalem iki kez sayılmaz veya grupların dışında bırakılmaz. Kısmi tahsilat/iade sonrası kalan tutar hem kalem ayrıntısında hem grup/müşteri toplamında aynı değerdir.
- Müşteri satırı toplamı, o müşterinin **bütün** açık kalemlerinin toplamıdır; ayrıntı sayfasındaki görünen satırlarla sınırlı değildir.
- Aynı rapor kapsamındaki müşteri toplamları genel açık alacağı verir. Müşteri sayısı tekil cari sayısıdır; farklı gruplardaki müşteri adetleri toplanmaz. Genel toplam ve liste filtresinin kapsadığı müşteri/kalem kümesi açıkça ayrılmalıdır; yalnız bir gecikme diliminin tutarı tüm açık alacak diye karşılaştırılmaz.

### 11.2 Dört yönden birleşik ekstreye

Bölüm 10'daki `A` açık müşteri alacağı, `C` müşteri lehine tutar, `D` tedarikçiye borç ve `E` tedarikçiden alacak olmak üzere:

```text
Müşteri tarafı işaretli neti = A − C
Tedarikçi tarafı borç neti   = D − E
Beklenen birleşik ekstre    = A − C − D + E
Mutabakat farkı             = Gerçek tam ekstre kapanışı − Beklenen birleşik ekstre
```

Geçerli ve aynı kapsamlı kayıtlarda mutabakat farkı **0,00 TL** olmalıdır. Tutarlar `decimal`/kayıtlı kuruşlardan geldiği için yüzde veya keyfî kuruş toleransı kullanılmaz. Hesaplanan farkı sıfıra kırpmak veya ekstre netini `A` olarak yeniden yazmak uygun değildir.

Satış ve alış bazında pozitif kalan/geri ödenecek tutar ayrımı işaretli neti korur. Devirde ise son `Balance` kullanılır; ekstredeki ilk devir ve düzeltme `MovementAmount` değerlerinin toplamı son bakiyeye eşit olmalıdır. Her revizyonun `Balance` değerini toplamak mutabakatı bozar.

Toplu tahsilat ekstrede ana belge kadar bir kez eksi hareket oluşturur. Açık kalem tarafında ise satışlara ait ödeme alt kayıtları ile devre ayrılan tahsilat payları toplamı aynı ana tutara eşit olmalıdır. Ana belgeyi bu payların üstüne tekrar düşmek veya satış alt ödemeleri için ikinci cari hareket üretmek fark oluşturur.

Birleşik ekstre netinin sıfır olması açık alacağın da sıfır olduğu anlamına gelmez. Örneğin `A = 300`, `C = 300`, `D = E = 0` ise ekstre neti sıfır; yaşlandırılan açık alacak yine 300 TL'dir. İki yön ayrı belgelerde izlenir ve otomatik mahsup yapılmaz.

### 11.3 Karşılaştırmanın tarih ve veri görüntüsü

- A2 tüm güncel kesinleşmiş kayıtları kullandığı için referans, `PartyStatementQuery.ReadAsync` sözleşmesindeki **`from = null`, `to = null` tam ekstre kapanışıdır**. İleri işlem tarihli kesinleşmiş kayıtlar iki tarafta da kapsanır.
- `to = today` gibi bir tarih sınırı veya yalnız belirli dönem hareketleri, güncel A2 ile farklı kapsamdır. Bu fark veri hatası gibi sunulmaz; kullanıcıya karşılaştırmanın farklı kapsamlı olduğu açıklanır.
- Ekstrenin kapanışı `OpeningBalance + DebitTotal − CreditTotal` değeridir. Yalnız görünen sayfanın satır toplamı veya henüz son sayfaya ulaşılmamışken son görünen satırın bakiyesi kullanılmaz. `PageOpeningBalance`, sayfa içi yürüyen bakiye içindir.
- Vade grupları, açık kalemler, dört bakiye yönü ve ekstre referansı tek read-only **Repeatable Read** görüntüsünden hesaplanmalıdır. İki ayrı HTTP okuması arasında yeni kayıt varsa fark sırf bu nedenle oluşabilir; böyle bir çift okuma aynı anın mutabakat kanıtı sayılmaz.
- Mevcut ekstre servisi kendi transaction'ını açar. İleride ortak okumada bu servis mevcut transaction içine çağrılarak iç içe transaction kurulmaz; toplam okuma mantığı ortak görüntüyü kullanabilecek şekilde düzenlenir. Bu adımda mevcut servis değiştirilmedi.

Tasarlanan mutabakat sonucunda **Mutabık**, **Kontrol gerekli** veya hesap/kapsam doğrulanamadıysa **Kontrol tamamlanamadı / Farklı kapsam** durumu gösterilebilir. Okuma hatası sıfır fark veya sıfır borç olarak sunulmaz. Fark olduğunda kaynak türü/belge kimliği, devir revizyonu ve tahsilat dağılımı incelenir; rapor sessizce mahsup, düzeltme ya da mali hareket üretmez. Bunlar sorgu/ekran geliştirmesinde uygulanacak kurallardır.

### 11.4 Uçtan uca mutabakat kabul örneği

Türkiye günü 4 Kasım 2026 için aynı müşterinin kayıtları şöyle olsun:

| Kaynak | Hesap | Yaşlandırma / ayrı tutar |
| --- | --- | --- |
| Satış 1, vadesi bugün | 1.000 satış − 300 tahsilat | `A`: 700 TL, Bugün vadeli |
| Satış 2, vadesi 4 Ekim | 500 satış − 100 ürün iadesi − 200 tahsilat | `A`: 200 TL, 31–60 gün gecikmiş |
| Satış 3, tam iade edilmiş | 300 satış − 300 ürün iadesi − 100 tahsilat | `C`: 100 TL, geri ödenecek; yaşlandırmaya girmez |
| Müşteri devri | Son bakiye 200 − devre tahsilat 50 | `A`: 150 TL, Vadesiz |
| Alış belgesi | 500 alış − 50 alış iadesi − 150 ödeme | `D`: 300 TL |
| Supplier devri | Son bakiye −40 | `E`: 40 TL |

Beklenen sonuçlar:

- Açık kalemler: **700 + 200 + 150 = 1.050 TL**; üç pozitif kalem, bir müşteri.
- Gruplar: Bugün vadeli **700 TL**, 31–60 gün **200 TL**, Vadesiz **150 TL**; diğerleri sıfır. Geciken toplam **200 TL**.
- Dört yön: `A = 1.050`, `C = 100`, `D = 300`, `E = 40`.
- Müşteri tarafı neti **950 TL**, tedarikçi borç neti **260 TL**, birleşik cari ekstre neti **690 TL**. `690 − (1.050 − 100 − 300 + 40) = 0 TL` farkla mutabık.

Satış tahsilatlarının 600 TL'si ile devre tahsilatın 50 TL'si toplam 650 TL müşteri para girişidir; bunların ana belge/alt pay ilişkisi tutarı değiştirmez. Bu örnek kalem ve net ekstre farklarının birlikte açıklanmasını sağlar; 1.050 TL alacak 690 TL'ye mahsup edilmez.

Bu görev mevcut kayıt ve ekstre işaretleri üzerinden **mutabakat sözleşmesini** tamamlar. Örnek eşitlikler doküman kontrolünde doğrulandı. Yeni A2 sorgusu, mutabakat sonucu alanları ve gerçek kayıtlarla otomatik kabul testleri ilgili uygulama adımlarında eklenecek; bu turda üretim kodu veya veritabanı değiştirilmedi.

## 12. Mevcut kod dayanakları ve sıradaki görev

- [SaleSettlementQuery](../Islek.Infrastructure/Sales/SaleSettlementQuery.cs): satış, ürün iadesi, ödeme ve müşteriye para iadesinden güncel kapanma tutarları; tarih kesimi yok.
- [CustomerCollectionService.OpenItems](../Islek.Infrastructure/Payments/CustomerCollectionService.cs): açık satışlar, son müşteri devir revizyonu ve devir dağıtımları; tarih kesimi yok.
- [SalePaymentService](../Islek.Infrastructure/Payments/SalePaymentService.cs), [SaleRefundService](../Islek.Infrastructure/Refunds/SaleRefundService.cs): doğrudan/toplu satış ödemesi bağlantısı, kalan borç/geri ödeme sınırları ve tekrar istek davranışı.
- [SaleReceivablesQuery](../Islek.Infrastructure/Sales/SaleReceivablesQuery.cs): Türkiye günü, son geçerli vade ve güncel satış kalanları. Mevcut ekran satış bazlıdır; A2 müşteri/devir kapsamını bunun üzerine ekleyecek.
- [SaleDueDateService](../Islek.Infrastructure/Sales/SaleDueDateService.cs), [SaleDueDateChange](../Islek.Domain/Sales/SaleDueDateChange.cs): revizyon sırası, boş vadenin korunması ve mevcut yazma/tekrar istek kuralları.
- [Cari devir rehberi](cari-devir-bakiyesi.md): müşteri/tedarikçi yönleri, düzeltme geçmişi ve birleşik ekstre neti.
- [PartyOpeningBalance](../Islek.Domain/Parties/PartyOpeningBalance.cs), [PartyOpeningService](../Islek.Infrastructure/Parties/PartyOpeningService.cs), [CollectionAllocation](../Islek.Domain/Payments/CustomerCollection.cs): güncel bakiye/düzeltme farkı ayrımı, ilk kayıt kimliği ve devre tahsilat bağlantısı.
- [ReceiptSettlementQuery](../Islek.Infrastructure/Purchasing/ReceiptSettlementQuery.cs), [PartyStatementQuery](../Islek.Infrastructure/Parties/PartyStatementQuery.cs), [PartyMovement](../Islek.Domain/Purchasing/GoodsReceipt.cs): alış borcu/geri ödeme, birleşik ekstre ve tarafların hareket işaretleri.

Sunucu sorgusu/API, sayfadan bağımsız toplamlar, Owner/tenant koruması, Blazor müşteri listesi/açık kalem ayrıntısı, mevcut toplu tahsilata geçiş ve A2 senaryo/paket kabulü tamamlandı. Sıradaki ana paket **A3 — Tahsilat çalışma listesi ve ödeme sözü**; geçmiş tarihli A2.1 ayrı teslimdir.

## 13. Sunucu sorgusu ve API

Uygulama: [CustomerReceivablesQuery](../Islek.Infrastructure/Reports/CustomerReceivablesQuery.cs), [ReportsController](../İşlek.Api/Modules/Reports/ReportsController.cs).

```http
GET /api/v1/tenants/{tenantId}/reports/customer-receivables?search=istanbul&filter=Overdue&sort=OverdueAmount&descending=true&offset=0&limit=50
```

| Parametre | Varsayılan / sözleşme |
| --- | --- |
| `search` | Boş: tüm müşteriler. Baş/son boşluklar temizlenir, en çok 200 karakter; güncel cari kodu/adında düz metin araması. `%`, `_`, ters eğik çizgi joker sayılmaz. Büyük/küçük harf ve Türkçe `I/İ/ı/i` eşlenir; `Ç/Ğ/Ö/Ş/Ü` de küçük harfe çevrilir. Diğer aksanlar kaldırılmaz. |
| `view` | `OpenReceivables`: pozitif müşteri alacağı olanlar. `OtherBalances`: müşteri alacağı sıfır, ayrı yönlerden en az biri pozitif olan müşteriler. Yalnız tedarikçi kartları kapsam dışı. |
| `filter` | `All`; diğerleri `NotDue`, `DueToday`, `Overdue`, `Overdue1To30`, `Overdue31To60`, `Overdue61To90`, `OverdueOver90`, `Unscheduled`. `OtherBalances` yalnız `All` ile kullanılabilir. |
| `sort` | `OverdueAmount`; diğerleri `Receivable`, `Code`, `Name`. Geciken tutar dört gecikme grubunun toplamıdır. |
| `descending` | `true`. `false` artan sıralama. Eşitlikler kod ve müşteri UUID'siyle artan sırada çözülür. Metin sıralaması veritabanı collation'ını kullanır. |
| `offset`, `limit` | `0`, `50`; offset negatif olamaz, limit 1–100. Sayfa sınırının ötesi boş liste verir, toplamları korur. |

Geçersiz filtre/görünüm/sıralama, çelişkili görünüm-filtresi, geçersiz sayfalama ve yinelenen tanımlı parametreler **400 ProblemDetails** döndürür. Tarih seçimi parametresi yoktur; tüm kesinleşmiş güncel kayıtlar okunur.

Yanıt `today`, `timeZone`, `requestedAtUtc`, uygulanan sorgu seçenekleri, `totals`, `totalCount`, `offset`, `limit`, `hasMore`, `entries` içerir. Her satırda müşteri kimliği/kodu/adı/aktifliği, `receivable`, `customerCredit`, `supplierPayable`, `supplierReceivable` ve yedi vade grubu bulunur.

**Filtre müşteri seçer.** Örneğin `Overdue31To60`, bu grupta pozitif alacağı olan müşterileri getirir; satırda ve toplamda müşterinin diğer grupları da korunur. `receivable` yalnız seçilen dilimin tutarı değildir. Seçilen dilimin tutarı ilgili grup alanından okunur. `totals` arama, görünüm ve gecikme filtresine uyan **bütün müşterileri**, sayfa kesilmeden toplar; tüm işletmenin filtresiz toplamı diye sunulmaz. `totalCount = totals.customerCount`. Boş kapsamın toplamları sıfırdır; okuma hataları sıfıra çevrilmez.

Satış, devir ve alış belgeleri SQL'de birleştirilip cari bazında gruplanır. Pozitif/negatif kalanlar belge bazında ayrılır; müşteri lehine veya tedarikçi yönündeki tutarlar müşteri alacağından düşülmez. Arama/filtre/sıralama/sayfalama sunucuda çalışır; tüm müşteri veya mali kayıtlar belleğe alınmaz. Toplam ve sayfa iki SQL okumasını aynı `RepeatableRead` transaction içinde yapar. Aktif olmayan müşteri kartındaki mevcut borç korunur.

Endpoint mevcut `TenantOwner` ve `TenantAccess` korumasındadır. Anonymous **401**, Employee/Cashier ve yabancı işletme **403** alır. Yanıtlar mevcut tenant middleware'iyle `no-store, no-cache` taşır. Satış izinlerinin açık olması kasiyere finansal rapor yetkisi vermez.

Bu endpoint müşteri listesini sağlar. Açık kalem ayrıntısı aşağıdaki ayrı endpoint'ten okunur. Satır başına canlı mutabakat durumu alanı yoktur; dört yönlü bakiye için ekstre eşitliği otomatik testlerde doğrulanır.

Otomatik testler: [CustomerReceivablesTests](../Islek.Tests/Reports/CustomerReceivablesTests.cs). Türkiye günü/tek saat okuması, 1/30/31/60/61/90/91 günlük sınırlar, tüm filtreler ve sıralama seçenekleri, Türkçe ve joker içeren arama, ileri tarihli kesinleşmiş satış, son devir/vade revizyonu ve null vade, toplu tahsilatın satış/devir dağılımı, satış ve alış iadeleri/para iadeleri, ayrı bakiye yönleri, cari hareket toplamıyla mutabakat, tenant/rol/400/cache kontrolleri ve 101 müşteride tam toplamlar kapsanır. Eşzamanlı devir düzeltmesi toplam okumasıyla sayfa okuması arasına sokularak snapshot tutarlılığı doğrulanır.

İlk sunucu doğrulaması: `python3 scripts/dev-db.py test --filter 'FullyQualifiedName~Reports|FullyQualifiedName~CustomerCollectionTests|FullyQualifiedName~PartyOpeningTests|FullyQualifiedName~PartyStatement'` — **48 başarılı, 0 hatalı, 0 atlanan** (o aşamada 5 A2 testi dahil). Ayrıntı API'si de bu testlere dahil edildi. Son paket kabulü ve eklenen senaryolar bölüm 16'da.

## 14. Blazor listesi ve açık kalem ayrıntısı

**İşletme sahibi → Genel bakış → Müşteri yaşlandırma** yolundan açılır. Mevcut kart, filtre, tablo, pencere ve renk tasarımı korunur. Müşteri arama, bakiye görünümü, vade grubu, sıralama ve yön seçilip **Göster** ile uygulanır. Sonraki/Önceki sayfalar uygulanan sorguyu kullanır; **Listeyi yenile** aynı kapsamı tekrar okur. Sayfa başına 50 müşteri gösterilir.

Üstte seçili müşteri kapsamının dört bakiye yönü ve yedi vade grubu bulunur. Tablo her müşterinin alacağını, geciken toplamını, bütün vade gruplarını ve diğer bakiyelerini gösterir. **Yalnız diğer bakiyeler** seçildiğinde vade filtresi Tümü olur; açık müşteri alacağı olmayan, müşteri lehine veya tedarikçi tarafında bakiyesi bulunan müşteriler listelenir.

Müşteri satırındaki **Açık kalemler** seçildiğinde:

- Müşterinin bütün pozitif açık satış/devir kalemleri okunur; listeyi açarken seçilen vade filtresi ayrıntıyı daraltmaz.
- Belge numarası, işlem tarihi, güncel vade/grup, satış veya güncel devir tutarı, ürün iadesi, tahsilat, para iadesi ve kalan borç gösterilir.
- Satışın güncel vadesi en yüksek revizyondan seçilir; vade kaldırılmışsa vadesiz gösterilir. Devir tutarı son revizyonun bakiyesidir; belge numarası/kimliği/tarihi ilk revizyondan korunur.
- Kapanmış ya da müşteri lehine kalan belgeler pozitif açık kalem listesine alınmaz; ayrı bakiye yönleri üstte korunur. Müşterinin açık kalemi kalmadığında boş durum gösterilir.
- Açık kalemlerin tamamının toplamı ile müşteri alacağı karşılaştırılır; fark varsa sessizce düzeltilmek yerine kontrol mesajı gösterilir. Bu, dört yönlü canlı ekstre mutabakat durumu değildir.
- Sayfa başına 50 kalem gösterilir; toplam sayfadan bağımsızdır. **Satışı aç** mevcut satış ayrıntısına gider. Satış ayrıntısından dönüşte kalemler, müşteri listesine dönüşte müşteri tutarları yeniden okunur. Arama/filtre/sıralama ve liste sayfası korunur. Son sayfa boşalmışsa geçerli son sayfaya dönülür.

Ayrıntı API'si:

```http
GET /api/v1/tenants/{tenantId}/reports/customer-receivables/{customerId}/items?offset=0&limit=50
```

Owner/TenantAccess ve `no-store, no-cache` koruması listeyle aynıdır. Geçersiz/tekrarlı sayfalama **400**, bulunmayan/yabancı işletmeye ait/yalnız tedarikçi müşteri kimliği **404** döner. Borcu olmayan mevcut müşteri **200** ve boş kalem listesi alır. Yanıt `today`, `timeZone`, `requestedAtUtc`, `customer`, `totalCount`, `openAmount`, `offset`, `limit`, `hasMore`, `entries` içerir. Kalem `kind` değeri `Sale` veya `Opening` olur; `status` bölüm 13'teki tekil vade gruplarından biridir, `daysOverdue` gecikmemiş vadede sıfır, vadesizde null'dır. Tutar ve kalem sayısı pozitif açık müşteri borcuna aittir. Müşteri özeti, kalem toplamı ve kalem sayfası aynı `RepeatableRead` transaction içinde okunur; ortak müşteri toplam sorgusu listeyle paylaşılır.

Yüklenirken ve hata halinde eski toplam/satırlar gösterilmez. Hata için **Yeniden dene** vardır. Pencere kapandığında istek iptal edilir; işletme değişimi/403 sonrası eski yanıt satırları geri getiremez. Employee/Cashier ekranında giriş düğmesi ve API isteği bulunmaz. Telefonda tablolar kendi alanında yatay kaydırılır; sayfa/pencere genişliği taşmaz.

Blazor kaynakları: [liste](../Islek.Web/Components/CustomerAgingDialog.razor), [kalem ayrıntısı](../Islek.Web/Components/CustomerAgingDetails.razor), [ortak bakiye/grup kartları](../Islek.Web/Components/CustomerAgingSummary.razor). API: [CustomerAgingDetailQuery](../Islek.Infrastructure/Reports/CustomerAgingDetailQuery.cs).

Chrome doğrulaması: `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --blazor-customer-aging-only` başarılı. Gerçek geçici PostgreSQL/API ile 51 müşteride liste ve 52 kalemde ayrıntı sayfalaması, toplamların korunması, Türkçe/joker araması, filtre/sıralama, satışı açma ve geri dönüş, diğer bakiyeler/boş kalem durumu, 500 sonrası eski tutarların temizlenmesi ve yeniden deneme, geciken yanıt sırasında işletme değişimi, 403 temizleme ve Employee/Cashier giriş/istek yokluğu doğrulandı. 1440/390/320 px ekran görüntüleri `.local/ui-artifacts/blazor-customer-aging-{list|detail}-{width}.png` altında. Test sunucusu ve test veritabanı akış sonunda kaldırılır.

Seçili müşteriyle toplu tahsilata geçiş bölüm 15'te tamamlandı. Yeni avans/mahsup iş akışı eklenmedi.

## 15. Seçili müşteriyle toplu tahsilata geçiş

**Genel bakış → Müşteri yaşlandırma** içinde müşteri satırındaki **Toplu tahsilat** veya **Açık kalemler → Toplu tahsilat** seçilir. Mevcut [CollectionDialog](../Islek.Web/Components/CollectionDialog.razor), seçilen işletme ve müşteri kimliğiyle açılır; müşteri yeniden aranmaz. Düğme yalnız aktif, pozitif müşteri alacağı bulunan kayıtta gösterilir. Borcu kapanmış, yalnız diğer bakiyeleri olan veya pasif müşteri için tahsilat başlatma düğmesi yoktur.

Tahsilat ekranı güncel açık kalemleri ve hesapları mevcut API'den yeniden okur. Yaşlandırma sayfasındaki satırlar, tutar veya vade filtresi bir ödeme dağıtımı olarak taşınmaz. Kullanıcı alınan tutarı ve hesabı seçip satış/devir paylarını kontrol ederek kaydeder. Müşteri lehine tutar ve tedarikçi borcu otomatik mahsup edilmez. Mevcut 100 dağıtım kalemi sınırı ve sunucu doğrulamaları korunur.

**Tamam**, **Vazgeç**, pencereyi kapatma veya kurtarma ekranından kapatma, açılışın yapıldığı müşteri listesine/açık kalem ayrıntısına döner. Dönülen ekran API'den yeniden okunur; arama, uygulanmış filtre/sıralama ve sayfa konumu korunur. Tam tahsilatla kapsamdan çıkan müşteri listeden kalkar; ayrıntıda açık borç yok durumu gösterilir. Sayfa boşalmışsa mevcut son sayfaya dönüş davranışı geçerlidir. Genel bakış toplamları yaşlandırma penceresi kapatılınca yenilenir.

Sonucu belirsiz tahsilatlar mevcut kullanıcı/işletme bazlı oturum deposu ve idempotency anahtarıyla korunur. Başka müşteriye ait bekleyen kayıt varsa açık bir uyarıyla önce o kaydın sonucunu kontrol etme ekranı gösterilir; yeni dağıtım oluşturulmaz. Kontrol, bekleyen kaydın kendi müşteri kimliği ve aynı anahtarıyla yapılır. Sonuçtan **Açık kalemlere dön** seçildiğinde başlangıçta seçilen müşterinin kalemleri açılır. Böylece kurtarma sonrasında yeni tahsilat yanlış müşteriye yönlenmez.

Doğrulama:

- `dotnet build Islek.Tests/Islek.Tests.csproj --no-restore -m:1`: başarılı, 0 uyarı/hata.
- `python3 scripts/dev-db.py test --filter 'FullyQualifiedName~CustomerCollectionTests|FullyQualifiedName~CustomerReceivablesTests'`: **12 başarılı, 0 hatalı, 0 atlanan**.
- `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --blazor-aging-collections-only`: başarılı. Gerçek PostgreSQL/API üzerinde listeden/ayrıntıdan seçili müşteriyle açılış, kaydetmeden vazgeçme, 150 TL satış/devir dağıtımı, 30 TL yanıt kaybı ve aynı anahtarla kurtarma, başka müşteri için tahsilat oluşturmadan doğru müşteriye dönüş, son 120 TL ile tam kapama ve tedarikçi borcunun korunması doğrulandı. Dört POST denemesinde üç benzersiz anahtarla **üç tahsilat / toplam 300 TL**, ikinci müşteride sıfır tahsilat bulundu. 390/320 px ekran görüntüleri `.local/ui-artifacts/blazor-aging-collection-{width}.png` altında. Test sunucusu ve geçici veritabanı kaldırıldı.

Tahsilat geçişi sonrası A2 senaryo doğrulamaları ve paket kabulü bölüm 16'da tamamlandı.

## 16. A2 senaryoları ve paket kabulü

### 16.1 Hesap ve erişim senaryoları

[CustomerReceivablesTests](../Islek.Tests/Reports/CustomerReceivablesTests.cs) içinde 9 gerçek PostgreSQL testi bulunur. Kabul sırasında eklenen dört test yaşam döngüsü mutabakatını, Türkiye gece yarısını, ayrıntı okumasındaki eşzamanlı düzeltmeyi ve mevcut Owner oturumunda yetki iptalini kapsar.

| Kontrol | Doğrulanan davranış |
| --- | --- |
| Yedi ayrık vade grubu | Yarın, bugün, 1/30/31/60/61/90/91 gün gecikme ve null vade. Tam 90 gün 61–90 grubunda; 91 gün son grupta. |
| Gün sınırı | UTC 20:59:59 → 21:00 Türkiye gece yarısı; aynı satış vadesi gelmemiş → bugün → ertesi gün geciken olur. Borç 12,34 TL kalır; liste ve ayrıntı her yanıt için saati bir kez okur. |
| Güncel vade | En yüksek revizyon seçilir. Geleceğe taşıma ve null ile kaldırma ilk vadeye geri düşmez; gecikmiş satış bugüne taşınınca tutar bugün grubuna geçer. |
| Tahsilat ve iadeler | Bağımsız tahsilat, toplu tahsilatın satış/devir payı, kısmi/tam ürün iadesi ve para iadesi doğru kalan borcu verir. Ana toplu tahsilat paylara ek olarak ikinci kez düşülmez. |
| Devir kimliği | İlk revizyon negatifken sonradan pozitife dönen devir ilk kimlik/numarayla izlenir. Tahsilat sonrası düzeltmede son bakiye eksi ilk kimliğe bağlı tahsilatlar kullanılır; revizyonlar ayrı borç olmaz. |
| Kapanmış kalemler | Tam tahsil edilen veya iadeyle sıfırlanan satışlar pozitif açık kalem listesinden çıkar. Ters kalan müşteri lehine tutarda korunur; başka açık belgeden düşülmez. |
| Dört bakiye yönü | Müşteri lehine tutar, tedarikçi borcu ve tedarikçiden alacak ayrı. Alış/alış iadesi/tedarikçi ödeme ve para iadesi, son Supplier devir revizyonu dahil. Yalnız tedarikçi kartı müşteri listesine girmez. |
| Güncel kayıt kapsamı | İleri tarihli kesinleşmiş satış/ödeme mevcut borç ve filtresiz ekstreye dahildir; geçmiş tarih itibarıyla rapor üretilmez. |
| Mutabakat | Her aşamada pozitif kalem toplamı = müşteri alacağı = yedi grup toplamı = mevcut toplu tahsilat açık tutarı. `A − C − D + E` tam cari ekstre kapanışı ve cari hareket toplamına eşittir. |
| Hacim ve snapshot | 101 müşteri, 100'lük sayfa ve sayfa dışı offset toplamları eksiltmez. Liste toplamı/satırı ve ayrıntı özeti/kalem toplamı/sayfası arasına devir düzeltmesi sokulduğunda aynı yanıt eski tutarlı görüntüyü, yeni istek düzeltilmiş görüntüyü verir. |
| Erişim | Owner dışındakiler ve yabancı işletme engellenir. Mevcut Owner çerezi rol Employee'ye çevrilince veya üyelik pasifleştirilince hem liste hem ayrıntı için 403 alır; geri etkinleştirme erişimi geri getirir. 200/400/401/403 yanıtları cache korumasını taşır. |

### 16.2 İşlem yaşam döngüsü mutabakatı

`Lifecycle_reconciles_positive_items_buckets_collection_open_items_and_full_statement_at_every_stage` testi gerçek servis komutlarıyla aşağıdaki durumları üretir. `A`: müşteriden alacak, `C`: müşteri lehine tutar, `D`: tedarikçiye borç, `E`: tedarikçiden alacak. Tutarlar TL'dir.

| Durum | A | C | D | E | Ekstre neti |
| --- | ---: | ---: | ---: | ---: | ---: |
| İlk müşteri devri negatif | 0 | 50 | 0 | 0 | -50 |
| Devir pozitife düzeltilir | 150 | 0 | 0 | 0 | 150 |
| Vadeli 200 + vadesiz 100 satış; Supplier devri 80'den 20'ye düzeltilir | 450 | 0 | 20 | 0 | 430 |
| İleri işlem tarihli 30 bağımsız tahsilat | 420 | 0 | 20 | 0 | 400 |
| Toplu 70: devre 20, satışa 50 | 350 | 0 | 20 | 0 | 330 |
| Vadeli satıştan 100 kısmi ürün iadesi | 250 | 0 | 20 | 0 | 230 |
| Satışın vadesi bugüne taşınır | 250 | 0 | 20 | 0 | 230 |
| Vadeli satışın kalan 50 borcu tahsil edilir | 200 | 0 | 20 | 0 | 180 |
| Aynı satışta kalan ürünler iade edilir | 200 | 100 | 20 | 0 | 80 |
| Müşteriye 40 para iadesi | 200 | 60 | 20 | 0 | 120 |
| Vadesiz satışın tamamı iade edilir | 130 | 90 | 20 | 0 | 20 |
| Müşteri devri 30'a düzeltilir; önceki 20 tahsilat korunur | 10 | 90 | 20 | 0 | -100 |
| Son 10 devir borcu tahsil edilir | 0 | 90 | 20 | 0 | -110 |
| Supplier devri -15'e düzeltilir | 0 | 90 | 0 | 15 | -75 |

Her satırda liste/ayrıntı ve mevcut toplu tahsilat kalemleri karşılaştırılır. Tam ekstre tarih filtresiz, ilk ve son sayfada `limit=1` ile okunur; kapanış yalnız görünen hareketin toplamı sayılmaz. Cari hareket toplamı da ayrıca karşılaştırılır. Bu yaşam döngüsünde eşzamanlı yazıcı yoktur; farklı endpoint okumaları aynı değişmemiş kayıt durumunu karşılaştırır. Eşzamanlılık ayrı snapshot testlerinde doğrulanır. Testler ve rapor okumaları otomatik mahsup veya düzeltme hareketi oluşturmaz.

### 16.3 Son kabul sonucu

4 Kasım 2026, mevcut çalışma ağacı üzerinde:

| Kontrol | Sonuç |
| --- | --- |
| `python3 scripts/dev-db.py test --filter FullyQualifiedName~CustomerReceivablesTests` | **9 başarılı, 0 hatalı, 0 atlanan** |
| `python3 scripts/dev-db.py test` | **336 başarılı, 0 hatalı, 0 atlanan**; tüm .NET/PostgreSQL test paketi, 1 dk 6 sn test süresi |
| `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --blazor-customer-aging-only` | Başarılı; müşteri/kalem sayfalama, arama/filtre/sıralama, satışa geçiş/dönüş, 1440/390/320 px, boş/hata/yeniden deneme, geciken yanıt sırasında işletme değişimi, 403 temizleme, Employee/Cashier giriş/istek yokluğu |
| `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --blazor-aging-collections-only` | Başarılı; seçili müşteriyle liste/ayrıntıdan tahsilat, satış/devir dağıtımı, kısmi/tam kapama, filtreyi koruyarak tutar yenileme, yanıt kaybı/aynı anahtarla kurtarma ve doğru müşteriye dönüş |

Derleme test komutlarının parçası olarak başarılıdır. Tarayıcı akışları gerçek API ve ayrı geçici PostgreSQL veritabanlarında çalıştı; sunucuları kapatıldı, test veritabanları kaldırıldı. Ekran görüntüleri bölüm 14–15'te belirtilen `.local/ui-artifacts` yollarındadır. `git diff --check` temizdir. Bu adımda üretim sorgu/UI davranışı değiştirilmedi; eksik kabul testleri ve belge/kontrol listeleri tamamlandı.

**A2 paket kabulü tamamlandı:** güncel pozitif müşteri alacağı, açık satış/devir kalemleri, vade grupları ve mevcut tahsilat borçları mutabık; dört bakiye yönünün işaretli toplamı tam cari ekstre kapanışıyla eşleşiyor. Satır başına ayrı bir canlı dört yönlü ekstre mutabakat durumu alanı bu teslimde bulunmuyor; ayrıntıda açık kalem/müşteri toplam farkı uyarısı mevcut.

Ana sıradaki paket **A3 — Tahsilat çalışma listesi ve ödeme sözü**. İlk görev müşteri görüşme notu, temas zamanı, ödeme sözü tutarı/tarihi ve sonraki takip alanlarını tasarlamak. **A2.1 geçmiş tarih itibarıyla raporlama** bu kabulün kapsamı dışında, pilot ihtiyacı ve ayrı sözleşme ile izlenir.
