"""Real collections: distribution, account matching, atomic rejection and replay recovery."""
import re
import uuid
from playwright.sync_api import expect


def run(page, base, tenant, artifacts):
    root = base + f'/api/v1/tenants/{tenant}'
    dialog = page.get_by_role('dialog')
    user = page.request.get(base + '/api/v1/auth/me').json()['userId']
    slot = f'islek.pendingCollection.{user}.{tenant}'

    def post(path, body):
        token = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        response = page.request.post(root + path, data=body, headers={'X-CSRF-TOKEN': token, 'Idempotency-Key': str(uuid.uuid4())})
        assert response.ok, response.text()
        return response.json()

    customer = post('/parties', {'code': 'C-COLLECTION', 'name': 'Toplu Tahsilat Müşterisi', 'isCustomer': True, 'isSupplier': True})
    post('/parties', {'code': 'C-EMPTY', 'name': 'Borçsuz Müşteri', 'isCustomer': True, 'isSupplier': False})
    product = post('/products', {'sku': 'C-SERVICE', 'name': 'Tahsilat Test Hizmeti', 'kind': 'Service', 'unitPrice': 120, 'taxRate': 0, 'priceMode': 'TaxInclusive'})
    opening = post(f'/parties/{customer["id"]}/opening-balances', {'side': 'Customer', 'balance': 500, 'operationDate': '2026-01-01', 'expectedRevision': 0, 'reason': 'Eski defter'})

    def sale(customer_id, amount, day):
        return post('/sales', {'customerId': customer_id, 'operationDate': day, 'lines': [{'productId': product['id'], 'quantity': 1, 'unitPrice': amount, 'taxRate': 0, 'priceMode': 'TaxInclusive'}]})

    first = sale(customer['id'], 120, '2026-01-02')
    second = sale(customer['id'], 120, '2026-01-03')
    accounts = {}
    for kind in ['Cash', 'Pos', 'Bank']:
        accounts[kind] = post('/financial-accounts', {'code': 'C-' + kind.upper(), 'name': 'Tahsilat ' + kind, 'kind': kind,
                                                   'openingDate': '2026-01-10' if kind == 'Bank' else '2000-01-01', 'openingBalance': 0})['account']['id']
    path = f'/parties/{customer["id"]}/collections'

    def get(path_suffix):
        response = page.request.get(root + path_suffix)
        assert response.ok, response.text()
        return response.json()

    def history():
        return get(path + '?limit=100')

    def open_form(name='Toplu Tahsilat Müşterisi'):
        page.get_by_role('button', name=name + ' ayrıntıları', exact=True).click()
        dialog.get_by_role('button', name='Toplu tahsilat', exact=True).click()
        expect(dialog.get_by_label('Toplam tahsilat (₺)', exact=True)).to_be_visible()

    def close():
        dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
        expect(dialog).to_have_count(0)

    def allocated(number):
        return dialog.get_by_label('Bu kaleme ayrılan (₺) · ' + number, exact=True)

    def choose_cash(amount):
        dialog.get_by_label('Toplam tahsilat (₺)', exact=True).fill(str(amount))
        dialog.get_by_label('Tahsilat yöntemi', exact=True).select_option('Cash')
        dialog.get_by_label('Tahsilat hesabı', exact=True).select_option(accounts['Cash'])
        dialog.get_by_label('Tahsilat tarihi', exact=True).fill('2026-01-10')

    def save():
        dialog.get_by_role('button', name='Tahsilatı ve dağılımı kaydet', exact=True).click()
        expect(dialog.get_by_role('heading', name='Dağıtım', exact=True)).to_be_visible()

    page.get_by_role('button', name='Cariler', exact=True).click()
    open_form()
    expect(dialog).to_contain_text('₺740,00')
    # Pasting values within decimal's range but above the business limit must not
    # overflow the sum before native form validation can reject the fields.
    huge = '70000000000000000000000000000'
    allocated(opening['number']).fill(huge)
    allocated(first['number']).fill(huge)
    dialog.get_by_label('Toplam tahsilat (₺)', exact=True).fill(huge)
    dialog.get_by_label('Açıklama / referans (isteğe bağlı)', exact=True).focus()
    expect(dialog.locator('.receipt-preview')).to_contain_text('Geçerli, 0–1.000.000.000 TL arasında tutarlar girin.')
    allocated(opening['number']).fill('')
    allocated(first['number']).fill('')
    dialog.get_by_label('Toplam tahsilat (₺)', exact=True).fill('300')
    # Payment methods expose only matching account kinds and clear the old selection.
    dialog.get_by_label('Tahsilat hesabı', exact=True).select_option(accounts['Cash'])
    dialog.get_by_label('Tahsilat yöntemi', exact=True).select_option('Card')
    expect(dialog.get_by_label('Tahsilat hesabı', exact=True)).to_have_value('')
    expect(dialog.locator(f'#collection-account option[value="{accounts["Cash"]}"]')).to_have_count(0)
    dialog.get_by_label('Tahsilat hesabı', exact=True).select_option(accounts['Pos'])
    dialog.get_by_label('Tahsilat yöntemi', exact=True).select_option('Bank')
    dialog.get_by_label('Tahsilat hesabı', exact=True).select_option(accounts['Bank'])
    expect(dialog.get_by_label('Tahsilat tarihi', exact=True)).to_have_attribute('min', '2026-01-10')
    choose_cash(301)
    allocated(opening['number']).fill('200')
    allocated(first['number']).fill('100')
    dialog.get_by_role('button', name='Tahsilatı ve dağılımı kaydet', exact=True).click()
    expect(dialog.locator('.validation-errors')).to_contain_text('dağıtım toplamını tahsilata eşitleyin')
    assert history()['totalCount'] == 0
    dialog.get_by_label('Toplam tahsilat (₺)', exact=True).fill('300')
    dialog.get_by_label('Açıklama / referans (isteğe bağlı)', exact=True).fill('<img src=x onerror=alert(1)>')
    save()
    expect(dialog.locator('img')).to_have_count(0)
    expect(dialog.get_by_text('<img src=x onerror=alert(1)>', exact=True)).to_be_visible()
    expect(dialog.locator('.receipt-line')).to_have_count(2)
    receipt = history()['entries'][0]
    statement = get(f'/parties/{customer["id"]}/statement')
    assert statement['closingBalance'] == 440
    assert len([row for row in statement['entries'] if row['type'] == 'CustomerCollection']) == 1
    assert not any(row['type'] == 'Payment' for row in statement['entries'])
    payments = get(f'/sales/{first["id"]}/payments')
    assert payments['remainingAmount'] == 20 and payments['payments'][0]['collectionId'] == receipt['id']
    dialog.get_by_role('button', name='Açık kalemlere dön', exact=True).click()
    choose_cash(350)
    dialog.get_by_role('button', name='Eskiden yeniye dağıt', exact=True).click()
    expect(allocated(opening['number'])).to_have_value(re.compile(r'^300(?:\.0+)?$'))
    expect(allocated(first['number'])).to_have_value(re.compile(r'^20(?:\.0+)?$'))
    expect(allocated(second['number'])).to_have_value(re.compile(r'^30(?:\.0+)?$'))
    # Another payment closes one selected sale. No part of the stale distribution is posted.
    post(f'/sales/{first["id"]}/payments', {'amount': 20, 'method': 'Cash', 'accountId': accounts['Cash'], 'operationDate': '2026-01-10'})
    dialog.get_by_role('button', name='Tahsilatı ve dağılımı kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('kalan tutarı değişti')
    assert history()['totalCount'] == 1
    assert get(path + '/open-items')['totalAmount'] == 420
    assert page.evaluate('(key) => sessionStorage.getItem(key)', slot) is None
    dialog.get_by_role('button', name='Güncel açık kalemleri yükle', exact=True).click()
    expect(allocated(first['number'])).to_have_count(0)
    choose_cash(100)
    dialog.get_by_role('button', name='Eskiden yeniye dağıt', exact=True).click()
    # No POST is allowed if durable pending storage fails.
    sent = []
    def track(request):
        if request.method == 'POST' and request.url == root + path:
            sent.append(request)
    page.on('request', track)
    page.evaluate("""() => { window.__collectionSet = Storage.prototype.setItem;
        Storage.prototype.setItem = function(key, value) { if(key.includes('pendingCollection')) throw new DOMException('full', 'QuotaExceededError'); return window.__collectionSet.call(this,key,value); }; }""")
    dialog.get_by_role('button', name='Tahsilatı ve dağılımı kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('oturum depolaması gerekli')
    assert len(sent) == 0
    page.evaluate('() => { Storage.prototype.setItem = window.__collectionSet; }')
    page.remove_listener('request', track)
    captured = []
    def lose_response(route):
        if route.request.method != 'POST':
            route.continue_()
            return
        saved = page.evaluate('(key) => JSON.parse(sessionStorage.getItem(key))', slot)
        assert saved['key'] == route.request.headers['idempotency-key']
        captured.append((saved['key'], route.request.post_data_json))
        response = route.fetch()
        assert response.ok, response.text()
        route.abort()
    pattern = '**/parties/' + customer['id'] + '/collections'
    page.route(pattern, lose_response)
    dialog.get_by_role('button', name='Tahsilatı ve dağılımı kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
    page.unroute(pattern, lose_response)
    count = history()['totalCount']
    close()
    # An unresolved command blocks new collections for another customer.
    page.get_by_role('button', name='Borçsuz Müşteri ayrıntıları', exact=True).click()
    dialog.get_by_role('button', name='Toplu tahsilat', exact=True).click()
    expect(dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True)).to_be_visible()
    expect(dialog).to_contain_text('Toplu Tahsilat Müşterisi')
    expect(dialog.get_by_label('Toplam tahsilat (₺)', exact=True)).to_have_count(0)
    close()
    page.reload()
    page.get_by_role('main').get_by_role('link', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor İkinci İşletme')).click()
    page.get_by_role('button', name='Cariler', exact=True).click()
    expect(page.get_by_role('button', name='Toplu tahsilat sonucunu kontrol et', exact=True)).to_have_count(0)
    page.get_by_role('button', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
    page.get_by_role('button', name='Cariler', exact=True).click()
    page.get_by_role('button', name='Toplu tahsilat sonucunu kontrol et', exact=True).click()
    with page.expect_request(lambda request: request.method == 'POST' and request.url == root + path) as replay:
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
    expect(dialog.get_by_role('heading', name='Dağıtım', exact=True)).to_be_visible()
    assert (replay.value.headers['idempotency-key'], replay.value.post_data_json) == captured[0]
    assert history()['totalCount'] == count
    assert page.evaluate('(key) => sessionStorage.getItem(key)', slot) is None
    close()
    for _ in range(26):
        post(path, {'accountId': accounts['Cash'], 'amount': 1, 'method': 'Cash', 'operationDate': '2026-01-10',
                    'allocations': [{'kind': 'Opening', 'id': opening['id'], 'amount': 1}]})
    open_form()
    expect(dialog.locator('section .receipt-line')).to_have_count(25)
    dialog.get_by_role('button', name='Sonraki', exact=True).click()
    expect(dialog.locator('section .receipt-line')).to_have_count(3)
    dialog.get_by_role('button', name='Dağılımı göster', exact=True).first.click()
    expect(dialog.get_by_role('heading', name='Dağıtım', exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Açık kalemlere dön', exact=True).click()
    expect(dialog.get_by_label('Toplam tahsilat (₺)', exact=True)).to_be_visible()
    page.screenshot(path=str(artifacts / 'blazor-collections-desktop.png'), animations='disabled')
    page.set_viewport_size({'width': 390, 'height': 844})
    dialog.evaluate('(el) => el.scrollTop = 0')
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts / 'blazor-collections-phone.png'), animations='disabled')
    close()
    page.set_viewport_size({'width': 1440, 'height': 1000})
    open_form('Borçsuz Müşteri')
    expect(dialog).to_contain_text('Bu müşteride açık satış veya pozitif devir kalemi yok.')
    expect(dialog.get_by_role('button', name='Tahsilatı ve dağılımı kaydet', exact=True)).to_be_disabled()
    close()
    for name in ['Genel Müşteri', 'Yalnız Tedarikçi Devri']:
        page.get_by_role('button', name=name + ' ayrıntıları', exact=True).click()
        expect(dialog.get_by_role('button', name='Toplu tahsilat', exact=True)).to_have_count(0)
        close()

    # Load beyond the API's first 100 open rows, then enforce the 100 allocation cap.
    many = post('/parties', {'code': 'C-MANY', 'name': 'Çok Kalemli Müşteri', 'isCustomer': True, 'isSupplier': False})
    for _ in range(101):
        sale(many['id'], 1, '2026-01-01')
    page.get_by_role('button', name='Yenile', exact=True).click()
    open_form('Çok Kalemli Müşteri')
    expect(dialog.locator('.collection-part')).to_have_count(101)
    choose_cash(101)
    dialog.get_by_role('button', name='Eskiden yeniye dağıt', exact=True).click()
    dialog.get_by_role('button', name='Tahsilatı ve dağılımı kaydet', exact=True).click()
    expect(dialog.locator('.validation-errors')).to_contain_text('1–100 kalem seçin')
    dialog.get_by_label('Toplam tahsilat (₺)', exact=True).fill('100')
    dialog.get_by_role('button', name='Eskiden yeniye dağıt', exact=True).click()
    save()
    expect(dialog.locator('.receipt-line')).to_have_count(100)
    assert get(f'/parties/{many["id"]}/collections/open-items')['totalAmount'] == 1
    close()
    page.get_by_role('button', name='Ürünler', exact=True).click()

