"""Product management scenarios using the real API and existing isolated browser harness."""
import re
from playwright.sync_api import expect


def run(page, base, tenant, artifacts):
    api = base + f'/api/v1/tenants/{tenant}/products'
    product = next(p for p in page.request.get(api).json() if p['sku'] == 'BZ-001')
    product_id = product['id']
    dialog = page.get_by_role('dialog')

    def get():
        return page.request.get(api + '/' + product_id).json()

    def put(path, body):
        token = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        result = page.request.put(api + '/' + product_id + path, data=body, headers={'X-CSRF-TOKEN': token})
        assert result.ok, result.text()
        return result.json()

    def open_details():
        page.get_by_role('button', name=get()['name'] + ' ayrıntıları', exact=True).click()
        expect(dialog.get_by_role('button', name='Kartı ve fiyatı düzenle', exact=True)).to_be_visible()

    open_details()
    dialog.get_by_role('button', name='Kartı ve fiyatı düzenle', exact=True).click()
    dialog.get_by_label('Ürün adı', exact=True).fill('Blazor Güncel Ürün')
    dialog.get_by_label('Birim fiyat (₺)', exact=True).fill('199.1234')
    dialog.get_by_label('Kategori (isteğe bağlı)', exact=True).fill('Telefon aksesuarı')
    dialog.get_by_label('Değişiklik nedeni', exact=True).fill('Yeni sezon fiyatı')
    dialog.get_by_role('button', name='Değişiklikleri kaydet', exact=True).click()
    expect(dialog.get_by_role('heading', name='Blazor Güncel Ürün', exact=True)).to_be_visible()
    current = get()
    assert current['name'] == 'Blazor Güncel Ürün' and current['unitPrice'] == 199.1234
    assert current['stockQuantity'] == 10.5 and current['sku'] == 'BZ-001'
    dialog.get_by_role('button', name='Değişiklik geçmişi', exact=True).click()
    expect(dialog.get_by_text('Yeni sezon fiyatı', exact=True)).to_be_visible()
    expect(dialog.get_by_text('123,4567 → 199,1234', exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Ürün detayına dön', exact=True).click()

    # Preserve the form and prevent automatic retries on an optimistic version conflict.
    dialog.get_by_role('button', name='Kartı ve fiyatı düzenle', exact=True).click()
    dialog.get_by_label('Birim fiyat (₺)', exact=True).fill('250.1234')
    dialog.get_by_label('Değişiklik nedeni', exact=True).fill('Eski form')
    current = get()
    put('', {'name': current['name'], 'category': current['category'], 'brand': current['brand'],
             'unitPrice': 220, 'taxRate': current['taxRate'], 'priceMode': current['priceMode'],
             'version': current['version'], 'reason': 'Diğer oturum'})
    dialog.get_by_role('button', name='Değişiklikleri kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('başka bir oturumda değişti')
    expect(dialog.get_by_role('button', name='Değişiklikleri kaydet', exact=True)).to_be_disabled()
    expect(dialog.get_by_label('Birim fiyat (₺)', exact=True)).to_have_value('250.1234')
    assert get()['unitPrice'] == 220
    dialog.get_by_role('button', name='Güncel kartı yükle', exact=True).click()
    expect(dialog.get_by_label('Birim fiyat (₺)', exact=True)).to_have_value(re.compile(r'^220(?:\.0+)?$'))
    dialog.get_by_label('Ürün adı', exact=True).fill('Blazor Stoklu Ürün')
    dialog.get_by_label('Değişiklik nedeni', exact=True).fill('Güncel kart kontrol edildi')
    dialog.get_by_role('button', name='Değişiklikleri kaydet', exact=True).click()
    expect(dialog.get_by_role('heading', name='Blazor Stoklu Ürün', exact=True)).to_be_visible()

    # A lost PUT response cannot silently duplicate a card audit or overwrite a newer edit.
    dialog.get_by_role('button', name='Kartı ve fiyatı düzenle', exact=True).click()
    dialog.get_by_label('Birim fiyat (₺)', exact=True).fill('230')
    dialog.get_by_label('Değişiklik nedeni', exact=True).fill('Yanıt kaybı kontrolü')
    target = api + '/' + product_id
    def lost_response(route):
        if route.request.method != 'PUT':
            route.continue_()
            return
        result = route.fetch()
        assert result.status == 200
        route.abort()
    page.route(target, lost_response)
    dialog.get_by_role('button', name='Değişiklikleri kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('Sunucuya ulaşılamadı')
    page.unroute(target, lost_response)
    assert get()['unitPrice'] == 230
    dialog.get_by_role('button', name='Değişiklikleri kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('başka bir oturumda değişti')
    dialog.get_by_role('button', name='Güncel kartı yükle', exact=True).click()
    expect(dialog.get_by_label('Birim fiyat (₺)', exact=True)).to_have_value(re.compile(r'^230(?:\.0+)?$'))
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()

    dialog.get_by_role('button', name='Barkod düzenle', exact=True).click()
    dialog.get_by_label('Ürün barkodu', exact=True).fill('0001234567890')
    dialog.get_by_role('button', name='Barkodu kaydet', exact=True).click()
    expect(dialog.get_by_text('0001234567890', exact=True)).to_be_visible()
    assert get()['barcode'] == '0001234567890'
    # Duplicate barcode must be reported without treating it as a stale-version conflict.
    other = next(p for p in page.request.get(api).json() if p['id'] != product_id)
    token = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
    result = page.request.put(api + '/' + other['id'] + '/barcode', data={'barcode': '00000999', 'version': other['version']}, headers={'X-CSRF-TOKEN': token})
    assert result.ok, result.text()
    dialog.get_by_role('button', name='Barkod düzenle', exact=True).click()
    dialog.get_by_label('Ürün barkodu', exact=True).fill('00000999')
    dialog.get_by_role('button', name='Barkodu kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('başka bir üründe')
    expect(dialog.get_by_role('button', name='Barkodu kaydet', exact=True)).to_be_enabled()
    assert get()['barcode'] == '0001234567890'
    dialog.get_by_label('Ürün barkodu', exact=True).fill('')
    dialog.get_by_role('button', name='Barkodu kaydet', exact=True).click()
    expect(dialog.get_by_role('button', name='Kartı ve fiyatı düzenle', exact=True)).to_be_visible()
    assert get()['barcode'] is None
    dialog.get_by_role('button', name='Kritik stok seviyesi', exact=True).click()
    dialog.get_by_label('Minimum stok seviyesi (isteğe bağlı)', exact=True).fill('15')
    dialog.get_by_role('button', name='Seviyeyi kaydet', exact=True).click()
    expect(dialog.get_by_text('Stok azalıyor', exact=True)).to_be_visible()
    assert get()['minimumStockQuantity'] == 15

    dialog.get_by_role('button', name='Stok hareketleri', exact=True).click()
    expect(dialog.locator('tbody tr')).to_have_count(1)
    expect(dialog).to_contain_text('10,5')
    page.set_viewport_size({'width': 390, 'height': 844})
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts / 'blazor-stock-history-phone.png'), full_page=True, animations='disabled')
    page.set_viewport_size({'width': 1440, 'height': 1000})
    dialog.get_by_label('Başlangıç tarihi', exact=True).fill('2099-01-01')
    dialog.get_by_label('Bitiş tarihi', exact=True).fill('2000-01-01')
    dialog.get_by_role('button', name='Uygula', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('sonra olamaz')
    dialog.get_by_role('button', name='Tarihleri temizle', exact=True).click()
    expect(dialog.locator('tbody tr')).to_have_count(1)
    dialog.get_by_role('button', name='Ürün detayına dön', exact=True).click()
    dialog.get_by_role('button', name='Arşivle', exact=True).click()
    # Another session archives first: reloading must not turn the original action into restore.
    current = get()
    put('/status', {'isActive': False, 'version': current['version'], 'reason': 'Diğer oturum arşivledi'})
    dialog.get_by_label('Değişiklik nedeni', exact=True).fill('Aynı arşivleme niyeti')
    dialog.get_by_role('button', name='Arşivle', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('başka bir oturumda değişti')
    dialog.get_by_role('button', name='Güncel kartı yükle', exact=True).click()
    expect(dialog.get_by_role('heading', name='Ürünü arşivle', exact=True)).to_be_visible()
    expect(dialog.get_by_role('button', name='Arşivle', exact=True)).to_be_enabled()
    dialog.get_by_label('Değişiklik nedeni', exact=True).fill('Ürün geçici olarak satışa kapatıldı')
    dialog.get_by_role('button', name='Arşivle', exact=True).click()
    expect(dialog.get_by_role('button', name='Yeniden etkinleştir', exact=True)).to_be_visible()
    assert get()['isActive'] is False and get()['stockQuantity'] == 10.5
    dialog.get_by_role('button', name='Tamam', exact=True).click()
    expect(page.get_by_role('button', name='Blazor Stoklu Ürün ayrıntıları', exact=True)).to_have_count(0)
    page.get_by_role('button', name='Arşiv', exact=True).click()
    open_details()
    dialog.get_by_role('button', name='Yeniden etkinleştir', exact=True).click()
    dialog.get_by_label('Değişiklik nedeni', exact=True).fill('Ürün tekrar satışta')
    dialog.get_by_role('button', name='Yeniden etkinleştir', exact=True).click()
    expect(dialog.get_by_role('button', name='Arşivle', exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Tamam', exact=True).click()
    page.get_by_role('button', name='Aktif kartlar', exact=True).click()
    expect(page.get_by_text('Blazor Stoklu Ürün', exact=True)).to_be_visible()
    changes = page.request.get(api + '/' + product_id + '/changes?limit=100').json()['entries']
    assert sum(x['reason'] == 'Yanıt kaybı kontrolü' for x in changes) == 1
    assert get()['isActive'] is True

    # Exercise the second audit page with real persisted changes, including encoded reasons.
    for index in range(26):
        current = get()
        put('', {'name': current['name'], 'category': current['category'], 'brand': current['brand'],
                 'unitPrice': 300 + index, 'taxRate': current['taxRate'], 'priceMode': current['priceMode'],
                 'version': current['version'], 'reason': f'Sayfa kontrolü {index}'})
    open_details()
    dialog.get_by_role('button', name='Değişiklik geçmişi', exact=True).click()
    expect(dialog.get_by_text('Sayfa kontrolü 25', exact=True)).to_be_visible()
    expect(dialog.get_by_role('button', name='Sonraki', exact=True)).to_be_enabled()
    dialog.get_by_role('button', name='Sonraki', exact=True).click()
    expect(dialog.get_by_text('Sayfa kontrolü 0', exact=True)).to_be_visible()
    expect(dialog.get_by_role('button', name='Önceki', exact=True)).to_be_enabled()
    dialog.get_by_role('button', name='Ürün detayına dön', exact=True).click()
    dialog.get_by_role('button', name='Kartı ve fiyatı düzenle', exact=True).click()
    page.set_viewport_size({'width': 390, 'height': 844})
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts / 'blazor-product-edit-phone.png'), full_page=True, animations='disabled')
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()
    dialog.get_by_role('button', name='Tamam', exact=True).click()
    page.set_viewport_size({'width': 1440, 'height': 1000})
