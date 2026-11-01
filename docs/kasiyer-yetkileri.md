# Kasiyer yetkileri

Blazor’da `http://localhost:5289/members` → **Ekip → Kasiyer yetkileri** kullanılır. Rol/izin/iskonto, zorunlu neden ve son değişiklikler mevcut API sürüm kontrolüyle bağlıdır. Üye ekleme, erişimi kaldırma/yeniden açma ve kullanıcı kodu kopyalama da Blazor içindedir. Yeni migration gerekmez.

İşletme sahibi, **Ekip → çalışanın satırında Kasiyer yetkileri** üzerinden çalışma rolünü seçer. Çalışan önce kendi hesabını oluşturmalı ve kullanıcı koduyla ekibe eklenmelidir. Varsayılan `Employee` rolü salt okunurdur; satış yapmaz.

## Kullanım

1. **Çalışma rolü → Kasiyer** seçin.
2. Peşin satış/tahsilat veya veresiye satış izinlerinden en az birini açın.
3. Gerekiyorsa ürün iadesi, para iadesi ve satış fiyatı/KDV değiştirme izinlerini ayrı açın.
4. **En fazla iskonto (%)** alanını belirleyin. `0` iskonto yapılmasını engeller. Tutar iskontosu da satırın indirim öncesi tutarına göre bu yüzdeyle sınırlıdır.
5. Değişiklik nedenini yazıp **Yetkileri kaydet** düğmesine basın.

Kasiyer, Satışlar ekranında yalnız kendi oluşturduğu satışları görür. Peşin satış Genel Müşteri veya kayıtlı müşteriyle yapılabilir; veresiye için kayıtlı müşteri gerekir. Karma ödeme ve sepet bekletme kullanılabilir. Yazdırma ve satış özeti dosyasıyla paylaşım kendi satışlarında kullanılabilir. Süreli bağlantı yönetimi, vade düzenleme ve hatırlatma yönetimi işletme sahibinde kalır.

Fiyat değiştirme izni kapalıyken ürün kartındaki fiyat, KDV ve fiyat türü kullanılır. Fiyat izni açılsa da iskonto sınırı ayrıca uygulanır. Eski taslağın fiyatı izinlere uymuyorsa güncel fiyat uygulanmalı veya sepet yeniden hazırlanmalıdır.

## Erişim sınırları

| İşlem | Kasiyer |
| --- | --- |
| Ürün/cari kartlarını ve stok miktarını okuma | Aktif üyelikle açık |
| Kendi satışlarını ve ödeme/iade geçmişini okuma | Açık |
| Peşin satış ve sonradan tahsilat | Tahsilat izniyle |
| Veresiye satış | Veresiye izniyle |
| Kendi satışına ürün iadesi | Ürün iadesi izniyle |
| Kendi satışına para iadesi | Para iadesi izniyle |
| Kart fiyatından farklı fiyat/KDV | Fiyat izniyle |
| İskonto | Tanımlanan yüzdeye kadar |
| Başka kullanıcının satışı | Kapalı |
| Alış maliyetleri, kâr raporları, cari toplam borçları, hesap bakiyeleri | Kapalı |
| Ekip/izin yönetimi, kart değiştirme, gider ve transfer | Kapalı |

İşletme sahibi tüm satışları görebilir. Tahsilat/iade işlemi için kasiyerin hem ilgili izni hem satışın sahibi olması gerekir. Tahsilat hesabı seçicisinde yalnız hesap kimliği, kodu, adı, türü ve açılış tarihi bulunur; bakiye ve komisyon bilgisi gönderilmez.

Yetkiler her istekte veritabanından doğrulanır. Sunucudaki işlem kilidi altında da satış yetkileri yeniden kontrol edilir. İzin değişikliği açık oturumun sonraki isteğinde uygulanır; tarayıcıdaki Yenile düğmesi menüyü günceller. Erişimi kaldırılan kişi tekrar etkinleştirildiğinde `Employee` olur; eski kasiyer izinleri geri verilmez.

## API ve kayıt güvenliği

Kök yol: `/api/v1/tenants/{tenantId}`. Cookie ve CSRF kuralları devam eder.

- `GET /memberships`: sürüm ve izinlerle üye listesi; yalnız Owner.
- `PUT /memberships/{id}/sales-permissions`: rol, beş izin, `maxDiscountPercent`, `version` ve zorunlu `reason`; yalnız Owner.
- `GET /memberships/{id}/sales-permissions/history`: son 25 izin değişikliği; yalnız Owner.
- `GET /sales/available-accounts?offset=0&limit=100`: tahsilat/para iadesi izni olan kasiyer için bakiye içermeyen hesap seçimi.

```json
{
  "role": "Cashier",
  "canCollectPayments": true,
  "canSellOnCredit": false,
  "canReturnSales": false,
  "canRefundSales": false,
  "canChangeSalePrices": false,
  "maxDiscountPercent": 10,
  "version": 12345,
  "reason": "Kasa görevi verildi"
}
```

`version` güncel üye yanıtından alınır. Eski sürüm `409 membership_changed`, geçersiz rol/limit `400`, yetki dışı işlem `403` verir. Başkasına ait satışın okuma isteği `404` döner. Owner rolü bu akıştan verilemez veya kaldırılamaz.

Değişiklik, önceki/sonraki izinler, kullanıcı, zaman ve gerekçeyle aynı transaction içinde `membership_access_changes` tablosuna yazılır. Değişmeyen izinlerin tekrar kaydı geçmişi çoğaltmaz. Geçmiş kayıtları uygulama rolünde güncellenemez/silinemez; tenant RLS ile ayrılır. Satış, stok ve ödeme kayıtlarının atomikliği ve idempotency kuralları devam eder.

Migration: `AddCashierSalesPermissions`. Yerelde `python3 scripts/dev-db.py migrate`; API yeniden başlatılmalıdır. API açılışında otomatik migration yapılmaz.

Doğrulama: `python3 scripts/dev-db.py test` ve `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --blazor-only`. Testler sunucu izinlerini, başkasının satışına erişimi, fiyat/KDV/iskonto sınırlarını, veresiye/tahsilat/iade ayrımını, yetki iptalini, sürüm/geçmişi, RLS ve gerçek arayüzü kapsar.

[Gün sonu kasa sayımı ve mutabakatı](gun-sonu-kasa-sayimi.md) eklendi: beklenen/sayılan nakit, gerekçeli fark ve kullanıcı bazında nakit hareket özeti. İşletme sahibi kullanır; kasiyerin hesap bakiyelerini görme sınırı korunur.
