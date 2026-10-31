"""Stock posting, recovery and tenant-wide alert scenarios against real PostgreSQL."""
from datetime import date
import json
import re
import uuid
from playwright.sync_api import expect


def run(page, base, tenant, artifacts):
    root = base + f'/api/v1/tenants/{tenant}'
    dialog = page.get_by_role('dialog')
    user = page.request.get(base + '/api/v1/auth/me').json()['userId']
    slot = f'islek.pendingStockCount.{user}.{tenant}'

    def send(method, path, body, key=None):
        token = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        headers = {'X-CSRF-TOKEN': token}
        if key:
            headers['Idempotency-Key'] = key
        result = page.request.fetch(root + path, method=method, data=body, headers=headers)
        assert result.ok, result.text()
        return result.json()

    def product(sku, name, initial=None, kind='Stock', minimum=None):
        body = {'sku': sku, 'name': name, 'kind': kind, 'unitPrice': 10, 'taxRate': 20,
                'priceMode': 'TaxInclusive', 'minimumStockQuantity': minimum}
        if initial:
            body.update(initialStockQuantity=initial, initialUnitCost=4, initialStockDate=date.today().isoformat())
        return send('POST', '/products', body)['id']

    primary = product('SC-PRIMARY', 'Blazor Sayım Ürünü', 5, minimum=10)
    zero = product('SC-ZERO', 'Blazor Sıfır Stok')
    service = product('SC-SERVICE', 'Sayım Dışı Hizmet', kind='Service')
    archived = product('SC-ARCHIVED', 'Sayım Dışı Arşiv')
    card = page.request.get(root + f'/products/{archived}').json()
    send('PUT', f'/products/{archived}/status', {'isActive': False, 'version': card['version'], 'reason': 'Uyarı dışında'})

    def refresh():
        page.get_by_role('button', name='Yenile', exact=True).click()
        expect(page.get_by_role('button', name='Blazor Sayım Ürünü ayrıntıları', exact=True)).to_be_visible()

    def open_count(name='Blazor Sayım Ürünü'):
        page.get_by_role('button', name=name + ' ayrıntıları', exact=True).click()
        dialog.get_by_role('button', name='Stok sayımı', exact=True).click()
        expect(dialog.get_by_label('Sayılan miktar', exact=True)).to_be_visible()

    def enter(quantity, reason):
        dialog.get_by_label('Sayılan miktar', exact=True).fill(str(quantity))
        dialog.get_by_label('Sayılan miktar', exact=True).press('Tab')
        dialog.get_by_label('Sayım / düzeltme nedeni', exact=True).fill(reason)

    def finish():
        dialog.get_by_role('button', name='Ürün detayına dön', exact=True).click()
        dialog.get_by_role('button', name='Tamam', exact=True).click()

    def state(id=primary):
        return page.request.get(root + f'/products/{id}/stock-counts/state').json()

    def post_count(quantity, reason, id=primary):
        current = state(id)
        return send('POST', f'/products/{id}/stock-counts', {'expectedQuantity': current['systemQuantity'],
            'expectedRevision': current['expectedRevision'], 'countedQuantity': quantity,
            'operationDate': date.today().isoformat(), 'reason': reason}, str(uuid.uuid4()))

    refresh()
    open_count()
    enter(3, 'Eksik ürün sayımı')
    expect(dialog.get_by_role('status')).to_contain_text('Fark: -2')
    page.set_viewport_size({'width': 390, 'height': 844})
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts / 'blazor-stock-count-phone.png'), full_page=False, animations='disabled')
    page.set_viewport_size({'width': 1440, 'height': 1000})
    dialog.get_by_role('button', name='Sayımı kaydet', exact=True).click()
    expect(dialog.get_by_role('status')).to_contain_text('Stok sayımı kaydedildi')
    assert state()['systemQuantity'] == 3
    finish()

    page.get_by_role('button', name='Blazor Sayım Ürünü ayrıntıları', exact=True).click()
    dialog.get_by_role('button', name='Stok hareketleri', exact=True).click()
    dialog.get_by_role('button', name='Stok sayımı', exact=True).click()
    expect(dialog.get_by_label('Sayılan miktar', exact=True)).to_have_value(re.compile(r'^3(?:\.0+)?$'))
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()
    dialog.get_by_role('button', name='Tamam', exact=True).click()

    # A concurrent movement, even at the same quantity, invalidates the revision snapshot.
    open_count()
    enter(2, 'Eski sayım')
    post_count(3, 'Eşit miktarla farklı hareket')
    dialog.get_by_role('button', name='Sayımı kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('stok değişti')
    assert page.evaluate('(key) => sessionStorage.getItem(key)', slot) is None
    dialog.get_by_role('button', name='Güncel stoğu yükle', exact=True).click()
    expect(dialog.get_by_label('Sayılan miktar', exact=True)).to_have_value(re.compile(r'^3(?:\.0+)?$'))
    enter(4, 'Yeniden kontrol edilen sayım')
    dialog.get_by_role('button', name='Sayımı kaydet', exact=True).click()
    expect(dialog.get_by_role('status')).to_contain_text('Stok sayımı kaydedildi')
    assert state()['systemQuantity'] == 4
    finish()

    # Zero -> positive requires a cost; zero cost is a valid, explicit value.
    open_count('Blazor Sıfır Stok')
    enter(2, 'Bedelsiz ürün girişi')
    expect(dialog.get_by_label('KDV hariç birim maliyet (₺)', exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Sayımı kaydet', exact=True).click()
    expect(dialog.locator('.validation-errors')).to_contain_text('birim maliyet')
    assert state(zero)['systemQuantity'] == 0
    dialog.get_by_label('KDV hariç birim maliyet (₺)', exact=True).fill('0')
    dialog.get_by_role('button', name='Sayımı kaydet', exact=True).click()
    expect(dialog.get_by_role('status')).to_contain_text('Stok sayımı kaydedildi')
    assert state(zero)['systemQuantity'] == 2
    finish()

    open_count('Blazor Sıfır Stok')
    enter(0, 'Stok tükendi sayımı')
    expect(dialog.get_by_label('KDV hariç birim maliyet (₺)', exact=True)).to_have_count(0)
    dialog.get_by_role('button', name='Sayımı kaydet', exact=True).click()
    expect(dialog.get_by_role('status')).to_contain_text('Stok sayımı kaydedildi')
    assert state(zero)['systemQuantity'] == 0
    finish()

    # Persist before send, then lose a committed response and recover after a page reload.
    open_count()
    enter(1, 'Kaybolan sayım yanıtı')
    posting = root + f'/products/{primary}/stock-counts'
    sent = []
    def lose_response(route):
        if route.request.method != 'POST':
            route.continue_()
            return
        saved = page.evaluate('(key) => JSON.parse(sessionStorage.getItem(key))', slot)
        assert saved['key'] == route.request.headers['idempotency-key']
        sent.append((route.request.headers['idempotency-key'], route.request.post_data_json))
        response = route.fetch()
        assert response.status == 201
        route.abort()
    page.route(posting, lose_response)
    dialog.get_by_role('button', name='Sayımı kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
    page.unroute(posting, lose_response)
    assert state()['systemQuantity'] == 1 and len(sent) == 1
    revision = state()['expectedRevision']
    # A second product cannot start a new count while the first outcome is unresolved.
    dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
    page.get_by_role('button', name='Blazor Sıfır Stok ayrıntıları', exact=True).click()
    dialog.get_by_role('button', name='Stok sayımı', exact=True).click()
    expect(dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True)).to_be_visible()
    expect(dialog).to_contain_text('Blazor Sayım Ürünü')
    expect(dialog.get_by_label('Sayılan miktar', exact=True)).to_have_count(0)
    assert state(zero)['systemQuantity'] == 0
    dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
    # Read an identical pending payload using the legacy UI's metadata shape.
    stored = page.evaluate('(key) => JSON.parse(sessionStorage.getItem(key))', slot)
    legacy = {'key': stored['key'], 'productId': stored['productId'], 'productName': stored['name'], 'payload': stored['payload']}
    page.evaluate('args => sessionStorage.setItem(args.key, args.value)', {'key': slot, 'value': json.dumps(legacy)})
    page.reload()
    page.get_by_role('main').get_by_role('link', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor İkinci İşletme')).click()
    expect(page.get_by_role('heading', name='Ürünler', exact=True)).to_be_visible()
    expect(page.get_by_role('button', name='Sayım sonucunu kontrol et', exact=True)).to_have_count(0)
    page.get_by_role('button', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
    page.get_by_role('button', name='Sayım sonucunu kontrol et', exact=True).click()
    expect(dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True)).to_be_visible()
    expect(dialog.get_by_label('Sayılan miktar', exact=True)).to_have_count(0)
    with page.expect_request(lambda request: request.url == posting and request.method == 'POST') as replay:
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
    assert replay.value.headers['idempotency-key'] == sent[0][0]
    assert replay.value.post_data_json == sent[0][1]
    expect(dialog.get_by_role('status')).to_contain_text('Stok sayımı kaydedildi')
    assert state()['expectedRevision'] == revision
    assert page.evaluate('(key) => sessionStorage.getItem(key)', slot) is None
    finish()

    # Declining storage blocks posting before the request is sent.
    page.evaluate("""() => { window.__stockGet = Storage.prototype.getItem;
        Storage.prototype.getItem = function(key) { if(key.includes('pendingStockCount')) throw new DOMException('denied', 'SecurityError'); return window.__stockGet.call(this,key); }; }""")
    page.get_by_role('button', name='Blazor Sayım Ürünü ayrıntıları', exact=True).click()
    dialog.get_by_role('button', name='Stok sayımı', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('oturum depolaması gerekli')
    assert state()['expectedRevision'] == revision
    page.evaluate('() => { Storage.prototype.getItem = window.__stockGet; }')
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()
    dialog.get_by_role('button', name='Tamam', exact=True).click()

    open_count()
    enter(2, 'Depolama yazma hatası')
    page.evaluate("""() => { window.__stockSet = Storage.prototype.setItem;
        Storage.prototype.setItem = function(key, value) { if(key.includes('pendingStockCount')) throw new DOMException('full', 'QuotaExceededError'); return window.__stockSet.call(this,key,value); }; }""")
    dialog.get_by_role('button', name='Sayımı kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('oturum depolaması gerekli')
    assert state()['expectedRevision'] == revision
    page.evaluate('() => { Storage.prototype.setItem = window.__stockSet; }')
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()
    dialog.get_by_role('button', name='Tamam', exact=True).click()

    # Every alert is read server-side, including products outside the first 100 loaded cards.
    for index in range(101):
        product(f'YY-FILL-{index:03}', f'Tükenen ürün {index:03}')
    last = product('ZZ-LAST', '<img src=x onerror="window.__stock_xss=1">')
    refresh()
    assert page.get_by_role('button', name='<img src=x onerror="window.__stock_xss=1"> ayrıntıları', exact=True).count() == 0
    alerts = page.request.get(root + '/products/stock-alerts?filter=All&limit=100').json()
    assert all(x['productId'] not in (service, archived) for x in alerts['entries'])
    page.get_by_role('button', name='Tüm uyarılar', exact=True).click()
    expect(dialog.locator('tbody tr')).to_have_count(50)
    dialog.get_by_role('button', name='Sonraki', exact=True).click()
    expect(dialog).to_contain_text('51–100 gösteriliyor')
    dialog.get_by_role('button', name='Sonraki', exact=True).click()
    expect(dialog.get_by_role('button', name='ZZ-LAST stok ayrıntıları', exact=True)).to_be_visible()
    assert page.evaluate('window.__stock_xss === undefined')
    page.set_viewport_size({'width': 390, 'height': 844})
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts / 'blazor-stock-alerts-phone.png'), full_page=False, animations='disabled')
    page.set_viewport_size({'width': 1440, 'height': 1000})
    dialog.get_by_role('button', name='ZZ-LAST stok ayrıntıları', exact=True).click()
    expect(dialog.get_by_role('heading', name='<img src=x onerror="window.__stock_xss=1">', exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Tamam', exact=True).click()
    page.get_by_role('button', name='Azalan stoklar', exact=True).click()
    expect(dialog.get_by_label('Stok durumu', exact=True)).to_have_value('Low')
    expect(dialog).to_contain_text('Blazor Sayım Ürünü')
    dialog.get_by_label('Stok durumu', exact=True).select_option('OutOfStock')
    dialog.get_by_role('button', name='Göster', exact=True).click()
    expect(dialog.locator('tbody tr')).to_have_count(50)
    expect(dialog.get_by_role('button', name='Önceki', exact=True)).to_be_disabled()
    dialog.get_by_role('button', name='Kapat', exact=True).click()
