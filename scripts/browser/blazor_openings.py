"""Opening balances, immutable corrections, concurrency and durable request recovery."""
import re
import uuid
from playwright.sync_api import expect


def run(page, base, tenant, artifacts):
    root = base + f'/api/v1/tenants/{tenant}'
    dialog = page.get_by_role('dialog')
    user = page.request.get(base + '/api/v1/auth/me').json()['userId']
    slot = f'islek.pendingPartyOpening.{user}.{tenant}'

    def post(path, body):
        token = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        response = page.request.post(root + path, data=body, headers={'X-CSRF-TOKEN': token, 'Idempotency-Key': str(uuid.uuid4())})
        assert response.ok, response.text()
        return response.json()

    party = post('/parties', {'code': 'O-DUAL', 'name': 'Devir Test Carisi', 'isCustomer': True, 'isSupplier': True})
    customer = post('/parties', {'code': 'O-CUSTOMER', 'name': 'Yalnız Müşteri Devri', 'isCustomer': True, 'isSupplier': False})
    supplier = post('/parties', {'code': 'O-SUPPLIER', 'name': 'Yalnız Tedarikçi Devri', 'isCustomer': False, 'isSupplier': True})
    path = f'/parties/{party["id"]}/opening-balances'

    def state():
        return page.request.get(root + path + '?limit=100').json()

    def open_form(name='Devir Test Carisi'):
        page.get_by_role('button', name=name + ' ayrıntıları', exact=True).click()
        dialog.get_by_role('button', name='Devir bakiyesi', exact=True).click()
        expect(dialog.get_by_label('Devir türü', exact=True)).to_be_visible()

    def fill(amount, reason, day=None):
        dialog.get_by_label('Devir tutarı (₺)', exact=True).fill(str(amount))
        if day:
            dialog.get_by_label('Devir tarihi', exact=True).fill(day)
        dialog.get_by_label('Devir / düzeltme açıklaması', exact=True).fill(reason)

    def save():
        dialog.get_by_role('button', name='Devri kaydet', exact=True).click()
        expect(dialog.get_by_role('status').filter(has_text='Cari devir bakiyesi kaydedildi')).to_be_visible()
        expect(dialog.get_by_label('Devir türü', exact=True)).to_be_visible()

    def close():
        dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
        expect(dialog).to_have_count(0)

    page.get_by_role('button', name='Cariler', exact=True).click()
    open_form()
    fill(0, 'İlk kayıt sıfır olamaz', '2026-01-01')
    dialog.get_by_role('button', name='Devri kaydet', exact=True).click()
    expect(dialog.locator('.validation-errors')).to_contain_text('İlk devir sıfır olamaz')
    assert state()['totalCount'] == 0
    fill(1000, '<img src=x onerror=alert(1)>', '2026-01-01')
    save()
    assert state()['customer']['balance'] == 1000
    expect(dialog.get_by_label('Devir tarihi', exact=True)).to_be_disabled()
    expect(dialog.locator('img')).to_have_count(0)
    fill(750, 'Yanlış tutar düzeltildi')
    save()
    result = state()
    assert result['customer']['revision'] == 2 and result['customer']['balance'] == 750
    assert result['entries'][0]['movementAmount'] == -250 and result['entries'][1]['balance'] == 1000
    fill(0, 'Önceki devir sıfırlandı')
    save()
    assert state()['customer']['balance'] == 0
    dialog.get_by_label('Bakiye yönü', exact=True).select_option('-1')
    fill(125.50, 'Müşteri avansı')
    save()
    assert state()['customer']['balance'] == -125.50
    dialog.get_by_label('Devir türü', exact=True).select_option('Supplier')
    expect(dialog.get_by_label('Devir tarihi', exact=True)).to_be_enabled()
    fill(600, 'Tedarikçiye borç devri', '2026-01-01')
    save()
    assert state()['supplier']['balance'] == 600
    dialog.get_by_role('button', name='Cari ekstreyi aç', exact=True).click()
    expect(dialog.locator('.statement-totals strong').nth(3)).to_have_text('-₺725,50 · Cariye borcunuz')
    close()

    # A remote correction invalidates the old form; reloading never resubmits it.
    open_form()
    prior = state()['customer']
    post(path, {'side': 'Customer', 'balance': 1100, 'operationDate': prior['operationDate'],
                'expectedRevision': prior['revision'], 'reason': 'Başka oturumun düzeltmesi'})
    fill(900, 'Eski sürümden gönderilen düzeltme')
    dialog.get_by_role('button', name='Devri kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('başka bir oturumda değişti')
    expect(dialog.get_by_role('button', name='Devri kaydet', exact=True)).to_have_count(0)
    assert state()['customer']['balance'] == 1100
    assert page.evaluate('(key) => sessionStorage.getItem(key)', slot) is None
    dialog.get_by_role('button', name='Güncel devir bilgisini yükle', exact=True).click()
    expect(dialog.get_by_label('Devir tutarı (₺)', exact=True)).to_have_value(re.compile(r'^1100(?:\.0+)?$'))

    # Storage denial blocks POST before anything is sent.
    requests = []
    def track(request):
        if request.method == 'POST' and request.url == root + path:
            requests.append(request)
    page.on('request', track)
    page.evaluate("""() => { window.__openingSet = Storage.prototype.setItem;
        Storage.prototype.setItem = function(key, value) { if(key.includes('pendingPartyOpening')) throw new DOMException('full', 'QuotaExceededError'); return window.__openingSet.call(this,key,value); }; }""")
    fill(1200, 'Depolama testi')
    dialog.get_by_role('button', name='Devri kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('oturum depolaması gerekli')
    assert len(requests) == 0
    page.evaluate('() => { Storage.prototype.setItem = window.__openingSet; }')
    page.remove_listener('request', track)

    # Lose a committed response, reload, switch tenant, then replay the exact command.
    sent = []
    def lose_response(route):
        if route.request.method != 'POST':
            route.continue_()
            return
        saved = page.evaluate('(key) => JSON.parse(sessionStorage.getItem(key))', slot)
        assert saved['key'] == route.request.headers['idempotency-key']
        sent.append((saved['key'], route.request.post_data_json))
        response = route.fetch()
        assert response.ok, response.text()
        route.abort()
    pattern = '**/parties/' + party['id'] + '/opening-balances'
    page.route(pattern, lose_response)
    fill(1200, 'Bağlantı kesilmesi testi')
    dialog.get_by_role('button', name='Devri kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
    page.unroute(pattern, lose_response)
    posted_count = state()['totalCount']
    page.reload()
    page.get_by_role('main').get_by_role('link', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor İkinci İşletme')).click()
    page.get_by_role('button', name='Cariler', exact=True).click()
    expect(page.get_by_role('button', name='Devir sonucunu kontrol et', exact=True)).to_have_count(0)
    page.get_by_role('button', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
    page.get_by_role('button', name='Cariler', exact=True).click()
    page.get_by_role('button', name='Devir sonucunu kontrol et', exact=True).click()
    with page.expect_request(lambda request: request.method == 'POST' and request.url == root + path) as replay:
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
    expect(dialog.get_by_role('status').filter(has_text='Cari devir bakiyesi kaydedildi')).to_be_visible()
    assert (replay.value.headers['idempotency-key'], replay.value.post_data_json) == sent[0]
    assert state()['totalCount'] == posted_count
    assert page.evaluate('(key) => sessionStorage.getItem(key)', slot) is None
    close()

    # History is paged independently of the revision held by the editable form.
    latest = state()['customer']
    for index in range(27):
        latest = post(path, {'side': 'Customer', 'balance': 1300 + index, 'operationDate': '2026-01-01',
                             'expectedRevision': latest['revision'], 'reason': f'Geçmiş testi {index}'})
    open_form()
    expect(dialog.locator('section .receipt-line')).to_have_count(25)
    expect(dialog.locator('section .statement-pagination')).to_contain_text(f'{posted_count + 27} kayıt')
    dialog.get_by_role('button', name='Sonraki', exact=True).click()
    expect(dialog.locator('section .receipt-line')).to_have_count(posted_count + 27 - 25)
    expect(dialog.get_by_role('button', name='Sonraki', exact=True)).to_be_disabled()
    dialog.get_by_role('button', name='Önceki', exact=True).click()
    expect(dialog.locator('section .receipt-line')).to_have_count(25)
    page.screenshot(path=str(artifacts / 'blazor-openings-desktop.png'), animations='disabled')
    page.set_viewport_size({'width': 390, 'height': 844})
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts / 'blazor-openings-phone.png'), animations='disabled')
    close()
    page.set_viewport_size({'width': 1440, 'height': 1000})
    open_form('Yalnız Müşteri Devri')
    expect(dialog.locator('#opening-side option')).to_have_count(1)
    expect(dialog.get_by_label('Devir türü', exact=True)).to_have_value('Customer')
    close()
    open_form('Yalnız Tedarikçi Devri')
    expect(dialog.locator('#opening-side option')).to_have_count(1)
    expect(dialog.get_by_label('Devir türü', exact=True)).to_have_value('Supplier')
    close()
    page.get_by_role('button', name='Genel Müşteri ayrıntıları', exact=True).click()
    expect(dialog.get_by_role('button', name='Devir bakiyesi', exact=True)).to_have_count(0)
    close()
    page.get_by_role('button', name='Ürünler', exact=True).click()

