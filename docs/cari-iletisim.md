# Cari iletişim bilgileri

31 Ekim 2026: Cari listesi, ekleme, detay ve iletişim düzenleme Blazor `/ui/parties` arayüzünde de hazırdır. Mevcut tasarım, sürüm kontrolü, atomik doğrulama ve Genel Müşteri kısıtı korunur. [Blazor geçiş rehberi](blazor-donusumu.md).

**Cariler → Cari ekle** ekranında isteğe bağlı **Telefon** ve **E-posta** alanları bulunur. Mevcut cariler için **Cariler → Detay → İletişim bilgilerini düzenle** yolunu kullanın. Alanı boş bırakarak kayıtlı bilgiyi kaldırabilirsiniz. İki alan birlikte kaydedilir; geçersiz bir alan varsa hiçbiri değiştirilmez.

İşletme sahibi oluşturabilir/düzenleyebilir. Çalışan, diğer cari bilgileri gibi iletişim bilgilerini okuyabilir; düzenleyemez. Eski carilerin alanları boş kalır. Aynı numara veya e-posta farklı carilerde kullanılabilir.

## Telefon ve e-posta biçimi

Telefon ülke koduyla `+` ve 8–15 rakam şeklinde saklanır. Boşluk, parantez, tire ve nokta temizlenir. Örnekler:

| Giriş | Kaydedilen |
| --- | --- |
| `0532 123 45 67` | `+905321234567` |
| `5321234567` | `+905321234567` |
| `905321234567` | `+905321234567` |
| `+90 (532) 123-45-67` | `+905321234567` |
| `0090 532 123 45 67` | `+905321234567` |
| `+44 20 7946 0123` | `+442079460123` |

10 haneli ve 2–5 ile başlayan veya başında 0 olan 11 haneli yerel numaralar Türkiye numarası olarak yorumlanır. Diğer ülkelerde `+ülke kodu` kullanın. Harf, dahili numara, birden fazla + ve ülke kodundan sonra geçersiz toplam uzunluk kabul edilmez. Kontrol numaranın biçimini doğrular; WhatsApp hesabı veya numara sahipliği doğrulaması yapmaz.

E-posta en fazla 254 karakterdir; baş/son boşluklar temizlenir. Kullanıcı ve alan adı içeren geçerli adres gerekir; görünen kişi adı, kontrol karakterleri ve satır sonu kabul edilmez. E-posta gönderimi eklenmez.

## WhatsApp yönlendirmesi

**Vade takibi → Hatırlatma hazırla → WhatsApp’ta aç** kayıtlı güncel numarayı kullanır. Numara varsa bilgisayarda WhatsApp Web ilgili müşterinin sohbetini, telefonda WhatsApp ilgili numarayı açar. Numara yoksa alıcı seçme akışı korunur. Gönderimi kullanıcı tamamlar.

Satışın **Paylaşım bağlantıları** ekranındaki WhatsApp metni ve dosya paylaşım ekranındaki **WhatsApp’ı aç** da numarayı kullanır. Cihazın yerel **WhatsApp / paylaş** dosya menüsünde ise alıcı işletim sistemi/WhatsApp tarafından seçtirilir; uygulama bu hedef seçimini zorlayamaz.

Telefon son satış snapshot'ına sabitlenmez. İletişim düzenlemesinden sonra açılan/yenilenen hatırlatma güncel cari numarasını kullanır. Önceden açık bırakılmış taslağı güncellemek için **Bilgileri yenile** seçilir. Telefon/e-posta, müşteriye açık sabit özet snapshot'ına, müşteri özeti API'sine veya PNG/PDF içeriğine eklenmez. Yetkili kullanıcının özel yazdırma araç çubuğu yönlendirme için telefon bilgisini alır; müşteri bağlantısı bu araçları içermez.

## CSV

Cari şablonu/dışa aktarma sütunları:

```csv
Kod;Ad;Musteri;Tedarikci;Telefon;Eposta
CARI-001;Deniz İletişim;Evet;Hayir;+90 532 123 45 67;deniz@example.test
CARI-002;Ortak Ticaret;Evet;Evet;;
```

Telefon/e-posta boş olabilir. Önizlemede geçersiz iletişim bilgisi satır hatası olarak görünür. Eski `Kod;Ad;Musteri;Tedarikci` başlıklı dört sütunlu dosyalar da kabul edilir; iletişim alanları boş oluşturulur. Eski imzalı önizleme içerikleri yeniden yazılmaz; aynı anahtarla aktarım tekrarı korunur. CSV aktarımı mevcut carileri güncellemez. Telefonun + işareti için Excel metin/formül koruması dışa aktarmada uygulanır, geri aktarmada temizlenir.

## API ve saklama

`POST /api/v1/tenants/{tenantId}/parties` isteğine isteğe bağlı `phone`, `email` eklenir. Alanları göndermeyen eski istemciler çalışır. Liste ve detay yanıtları iki alanı içerir.

`PUT /api/v1/tenants/{tenantId}/parties/{id}/contact`:

```json
{ "phone": "+90 532 123 45 67", "email": "deniz@example.test", "version": 123 }
```

`version` en son cari GET yanıtından alınır. Telefon/e-posta alanları null olabilir fakat ikisi de açıkça gönderilmelidir. İşlem cookie, CSRF ve aktif owner üyeliği gerektirir. Başarı 200; geçersiz/missing alan 400; girişsiz 401; çalışan 403; yabancı/bulunamayan cari 404; eski xmin sürümü 409 ve `code: party_changed` döndürür. Arayüz çakışmada yeni bilgiyi getirir; eski form otomatik uygulanmaz.

Migration **20261021184719_AddPartyContacts**, `parties.phone` (nullable varchar16), `parties.email` (nullable varchar254) ve telefon biçimi kısıtını ekler. Mevcut tenant filtreleri, RLS, izinler ve xmin korunur; yeni tablo/grant yoktur. Stok, cari borç, satış veya hesap hareketi oluşmaz. Yerel güncelleme `python3 scripts/dev-db.py migrate`; ardından Rider'da **Stop → Run** ve sayfa yenileme.

## Kontroller

Domain/PostgreSQL/API testleri yerel/uluslararası biçimler, geçersiz girişler, atomik doğrulama, alanları temizleme, eşzamanlı düzenleme, CSRF/owner/işletme sınırı, güncel WhatsApp telefonu, müşteri çıktısına iletişim alanı sızmaması, yeni CSV roundtrip ve eski dosya uyumunu kapsar.

Tarayıcı: `.local/browser-venv/bin/python scripts/browser/smoke-ui.py --party-contacts-only`. Oluşturma, doğrulama, eski form çakışması, temizleme, masaüstü/telefon düzenleme, kayıtlı numarayla Web/uygulama yönlendirmesi ve paylaşım bağlantısı test edilir. WhatsApp açılışı yakalanır; gerçek mesaj gönderilmez. Görseller `.local/ui-artifacts/cari-iletisim-*` altındadır.
