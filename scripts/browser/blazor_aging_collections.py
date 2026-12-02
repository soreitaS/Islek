"""Aging -> existing collection form, refreshed balances and cross-customer replay recovery."""
from datetime import date, timedelta
import uuid
from playwright.sync_api import expect


def run_focused(browser, base, artifacts):
    from blazor_settlement import run_focused as setup
    setup(browser, base, artifacts, workflow=run)


def run(page, base, tenant, artifacts):
    root = base + f'/api/v1/tenants/{tenant}'
    dialog = page.get_by_role('dialog')

    def post(path, body):
        csrf = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        response = page.request.post(root + path, data=body,
            headers={'X-CSRF-TOKEN': csrf, 'Idempotency-Key': str(uuid.uuid4())})
        assert response.ok, response.text()
        return response.json()

    today = page.request.get(root + '/reports/customer-receivables').json()['today']
    opening_day = (date.fromisoformat(today) - timedelta(days=60)).isoformat()
    sale_day = (date.fromisoformat(today) - timedelta(days=30)).isoformat()
    due = (date.fromisoformat(today) - timedelta(days=10)).isoformat()
    first = post('/parties', {'code': 'AGING-A', 'name': 'Yaşlandırma müşterisi A', 'isCustomer': True, 'isSupplier': True})
    second = post('/parties', {'code': 'AGING-B', 'name': 'Yaşlandırma müşterisi B', 'isCustomer': True, 'isSupplier': False})
    for customer, balance in [(first, 100), (second, 40)]:
        post(f'/parties/{customer["id"]}/opening-balances', {'side': 'Customer', 'balance': balance,
            'operationDate': opening_day, 'expectedRevision': 0, 'reason': 'Devir'})
    post(f'/parties/{first["id"]}/opening-balances', {'side': 'Supplier', 'balance': 80,
        'operationDate': opening_day, 'expectedRevision': 0, 'reason': 'Tedarikçi devri'})
    service = post('/products', {'sku': 'AGING-SERVICE', 'name': 'Hizmet', 'kind': 'Service',
        'unitPrice': 100, 'taxRate': 0, 'priceMode': 'TaxInclusive'})
    post('/sales', {'customerId': first['id'], 'operationDate': sale_day, 'dueDate': due,
        'lines': [{'productId': service['id'], 'quantity': 2, 'unitPrice': 100, 'taxRate': 0, 'priceMode': 'TaxInclusive'}]})
    account = post('/financial-accounts', {'code': 'AGING-CASH', 'name': 'Tahsilat kasası', 'kind': 'Cash',
        'openingDate': '2000-01-01', 'openingBalance': 0})['account']['id']
    seen = []
    page.on('request', lambda request: seen.append((request.url, request.headers.get('idempotency-key'), request.post_data_json))
        if request.method == 'POST' and request.url.endswith('/collections') else None)

    def history(customer):
        return page.request.get(root + f'/parties/{customer["id"]}/collections').json()

    def fill(amount):
        expect(dialog.get_by_role('heading', name='Toplu tahsilat', exact=True)).to_be_visible()
        dialog.get_by_label('Toplam tahsilat (₺)', exact=True).fill(str(amount))
        dialog.get_by_label('Tahsilat hesabı', exact=True).select_option(account)
        dialog.get_by_role('button', name='Eskiden yeniye dağıt', exact=True).click()

    def apply(search, filter='All'):
        dialog.get_by_label('Müşteri ara', exact=True).fill(search)
        dialog.get_by_label('Vade grubu', exact=True).select_option(filter)
        dialog.get_by_role('button', name='Göster', exact=True).click()

    page.get_by_role('button', name='Genel bakış', exact=True).click()
    page.get_by_role('button', name='Müşteri yaşlandırma', exact=True).click()
    apply('AGING-A', 'Overdue')
    expect(dialog.locator('.aging-balances')).to_contain_text('₺300,00')
    dialog.get_by_role('button', name='AGING-A toplu tahsilat', exact=True).click()
    expect(dialog.locator('.modal-header')).to_contain_text(first['name'])
    expect(dialog.locator('.collection-part')).to_have_count(2)
    expect(dialog).to_contain_text('Açık satış ve müşteri devri toplamı: ₺300,00')
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()
    expect(dialog.locator('.aging-balances')).to_contain_text('₺300,00')
    assert history(first)['totalCount'] == 0
    dialog.get_by_role('button', name='AGING-A toplu tahsilat', exact=True).click()
    fill(150)
    for width in [390, 320]:
        page.set_viewport_size({'width': width, 'height': 844})
        assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
        page.screenshot(path=str(artifacts / f'blazor-aging-collection-{width}.png'), animations='disabled')
    page.set_viewport_size({'width': 1440, 'height': 1000})
    dialog.get_by_role('button', name='Tahsilatı ve dağılımı kaydet', exact=True).click()
    expect(dialog.get_by_role('heading', name='Dağıtım', exact=True)).to_be_visible()
    assert len(seen[-1][2]['allocations']) == 2
    assert seen[-1][0].endswith(f'/parties/{first["id"]}/collections')
    dialog.get_by_role('button', name='Tamam', exact=True).click()
    expect(dialog.get_by_label('Müşteri ara', exact=True)).to_have_value('AGING-A')
    expect(dialog.get_by_label('Vade grubu', exact=True)).to_have_value('Overdue')
    expect(dialog.locator('.aging-balances')).to_contain_text('₺150,00')
    dialog.get_by_role('button', name='AGING-A açık kalemleri', exact=True).click()
    expect(dialog.locator('[data-aging-open-total]')).to_contain_text('1 açık kalem · ₺150,00')
    dialog.get_by_role('button', name='Toplu tahsilat', exact=True).click()
    fill(30)

    def lose_response(route):
        response = route.fetch()
        assert response.ok, response.text()
        route.abort('failed')

    page.route(f'**/parties/{first["id"]}/collections', lose_response, times=1)
    dialog.get_by_role('button', name='Tahsilatı ve dağılımı kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('Tahsilatın sonucu doğrulanamadı')
    original = seen[-1]
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    expect(dialog.locator('[data-aging-open-total]')).to_contain_text('₺120,00')
    dialog.get_by_role('button', name='Müşteri listesine dön', exact=True).click()
    apply('AGING-B')
    dialog.get_by_role('button', name='AGING-B toplu tahsilat', exact=True).click()
    expect(dialog.get_by_text('Seçtiğiniz müşteriden farklı bir müşteriye ait bekleyen tahsilat var:', exact=False)).to_be_visible()
    expect(dialog.get_by_role('heading', name='Toplu tahsilat sonucunu kontrol et', exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
    expect(dialog.get_by_role('heading', name='Dağıtım', exact=True)).to_be_visible()
    assert seen[-1] == original
    assert history(first)['totalCount'] == 2
    assert history(second)['totalCount'] == 0
    dialog.get_by_role('button', name='Açık kalemlere dön', exact=True).click()
    expect(dialog.get_by_role('heading', name='Toplu tahsilat', exact=True)).to_be_visible()
    expect(dialog.locator('.modal-header')).to_contain_text(second['name'])
    expect(dialog).to_contain_text('Açık satış ve müşteri devri toplamı: ₺40,00')
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()
    expect(dialog.get_by_label('Müşteri ara', exact=True)).to_have_value('AGING-B')
    apply('AGING-A', 'Overdue')
    dialog.get_by_role('button', name='AGING-A açık kalemleri', exact=True).click()
    expect(dialog.locator('[data-aging-open-total]')).to_contain_text('₺120,00')
    dialog.get_by_role('button', name='Toplu tahsilat', exact=True).click()
    fill(120)
    dialog.get_by_role('button', name='Tahsilatı ve dağılımı kaydet', exact=True).click()
    expect(dialog.get_by_role('heading', name='Dağıtım', exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Tamam', exact=True).click()
    expect(dialog.get_by_role('heading', name='Bu müşterinin açık satış veya devir borcu yok.', exact=True)).to_be_visible()
    expect(dialog.get_by_role('button', name='Toplu tahsilat', exact=True)).to_have_count(0)
    expect(dialog.locator('.aging-balances')).to_contain_text('₺80,00')
    dialog.get_by_role('button', name='Müşteri listesine dön', exact=True).click()
    expect(dialog.get_by_role('heading', name='Bu kapsamda müşteri yok.', exact=True)).to_be_visible()
    dialog.get_by_label('Bakiye görünümü', exact=True).select_option('OtherBalances')
    dialog.get_by_role('button', name='Göster', exact=True).click()
    expect(dialog.locator('.aging-table tbody tr')).to_have_count(1)
    expect(dialog.get_by_role('button', name='AGING-A toplu tahsilat', exact=True)).to_have_count(0)
    assert history(first)['totalCount'] == 3
    assert sum(x['amount'] for x in history(first)['entries']) == 300
    assert len(seen) == 4 and len({x[1] for x in seen}) == 3

