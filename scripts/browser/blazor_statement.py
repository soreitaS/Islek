"""Statement filters, carry balances, paging and recovery using real posted documents."""
import uuid
from playwright.sync_api import expect


def run(page, base, tenant, artifacts):
    root = base + f'/api/v1/tenants/{tenant}'
    dialog = page.get_by_role('dialog')

    def post(path, body):
        token = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        response = page.request.post(root + path, data=body, headers={
            'X-CSRF-TOKEN': token, 'Idempotency-Key': str(uuid.uuid4())})
        assert response.ok, response.text()
        return response.json()

    customer = post('/parties', {'code': 'ST-CUSTOMER', 'name': 'Ekstre Müşterisi', 'isCustomer': True, 'isSupplier': False})
    supplier = post('/parties', {'code': 'ST-SUPPLIER', 'name': 'Ekstre Tedarikçisi', 'isCustomer': False, 'isSupplier': True})
    post('/parties', {'code': 'ST-EMPTY', 'name': 'Hareketsiz Cari', 'isCustomer': True, 'isSupplier': False})
    post(f'/parties/{supplier["id"]}/opening-balances', {'side': 'Supplier', 'balance': 75,
         'operationDate': '2026-01-01', 'expectedRevision': 0, 'reason': 'Önceki dönem borcu'})
    product = post('/products', {'sku': 'ST-SERVICE', 'name': 'Ekstre Hizmeti', 'kind': 'Service',
                               'unitPrice': 10, 'taxRate': 0, 'priceMode': 'TaxInclusive'})
    cash = post('/financial-accounts', {'code': 'ST-CASH', 'name': 'Ekstre Kasası', 'kind': 'Cash',
                                      'openingDate': '2026-01-01', 'openingBalance': 0})['account']['id']

    def sale(amount, day, reference=None):
        return post('/sales', {'customerId': customer['id'], 'operationDate': day, 'reference': reference,
                    'lines': [{'productId': product['id'], 'quantity': 1, 'unitPrice': amount,
                               'taxRate': 0, 'priceMode': 'TaxInclusive'}]})

    first = sale(240, '2026-01-01', '<img src=x onerror=alert(1)>')
    sale(60, '2026-01-01')
    post(f'/sales/{first["id"]}/payments', {'amount': 100, 'method': 'Cash',
         'operationDate': '2026-01-02', 'accountId': cash, 'reference': 'Kısmi tahsilat'})
    for _ in range(51):
        sale(1, '2026-01-03')

    def open_statement(name):
        page.get_by_role('button', name=name + ' ayrıntıları', exact=True).click()
        dialog.get_by_role('button', name='Cari ekstre', exact=True).click()
        expect(dialog.locator('.statement-totals')).to_be_visible()

    def total(index, value):
        expect(dialog.locator('.statement-totals strong').nth(index)).to_have_text(value)

    def apply(start, end):
        dialog.get_by_label('Başlangıç tarihi', exact=True).fill(start)
        dialog.get_by_label('Bitiş tarihi', exact=True).fill(end)
        dialog.get_by_role('button', name='Göster', exact=True).click()

    page.get_by_role('button', name='Cariler', exact=True).click()
    open_statement('Ekstre Müşterisi')
    total(0, '₺0,00 · Bakiye kapalı')
    total(1, '₺351,00')
    total(2, '₺100,00')
    total(3, '₺251,00 · Cariden alacağınız')
    expect(dialog.locator('tbody tr')).to_have_count(50)
    expect(dialog.locator('.statement-pagination')).to_contain_text('54 hareket · 1–50 gösteriliyor')
    expect(dialog.get_by_text('<img src=x onerror=alert(1)>', exact=True)).to_be_visible()
    expect(dialog.locator('img')).to_have_count(0)
    expect(dialog.get_by_text('Nakit', exact=True)).to_be_visible()
    expect(dialog.get_by_text('Satış: ' + first['number'], exact=True)).to_be_visible()
    page.screenshot(path=str(artifacts / 'blazor-statement-desktop.png'), animations='disabled')
    page.route('**/parties/' + customer['id'] + '/statement?offset=50&limit=50', lambda route: route.fulfill(status=503), times=1)
    dialog.get_by_role('button', name='Sonraki', exact=True).click()
    expect(dialog.get_by_role('alert')).to_be_visible()
    dialog.get_by_role('button', name='Yeniden dene', exact=True).click()
    expect(dialog.locator('tbody tr')).to_have_count(4)
    expect(dialog.locator('.statement-pagination')).to_contain_text('54 hareket · 51–54 gösteriliyor')
    expect(dialog.get_by_text('Bu sayfaya devreden net bakiye: ₺247,00 · Cariden alacağınız', exact=True)).to_be_visible()
    total(3, '₺251,00 · Cariden alacağınız')
    expect(dialog.get_by_role('button', name='Sonraki', exact=True)).to_be_disabled()

    apply('2026-01-02', '2026-01-02')
    expect(dialog.locator('tbody tr')).to_have_count(1)
    total(0, '₺300,00 · Cariden alacağınız')
    total(3, '₺200,00 · Cariden alacağınız')
    apply('2026-01-04', '2026-01-04')
    expect(dialog.get_by_role('heading', name='Bu tarih aralığında hareket yok.', exact=True)).to_be_visible()
    total(0, '₺251,00 · Cariden alacağınız')
    total(3, '₺251,00 · Cariden alacağınız')
    apply('2026-02-01', '2026-01-01')
    expect(dialog.get_by_role('alert')).to_contain_text('Başlangıç tarihi')
    # A failed request removes stale totals. Retrying preserves the requested filters.
    pattern = '**/parties/' + customer['id'] + '/statement?*'
    page.route(pattern, lambda route: route.fulfill(status=503, content_type='application/problem+json', body='{"title":"Ekstre test hatası"}'), times=1)
    apply('2026-01-02', '2026-01-02')
    expect(dialog.get_by_role('alert')).to_contain_text('İşlem tamamlanamadı')
    expect(dialog.locator('.statement-totals')).to_have_count(0)
    dialog.get_by_role('button', name='Yeniden dene', exact=True).click()
    total(0, '₺300,00 · Cariden alacağınız')
    dialog.get_by_role('button', name='Tüm tarihler', exact=True).click()
    expect(dialog.locator('tbody tr')).to_have_count(50)
    expect(dialog.get_by_label('Başlangıç tarihi', exact=True)).to_have_value('')
    page.set_viewport_size({'width': 390, 'height': 844})
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    region = dialog.get_by_role('region', name='Cari hareketleri tablosu')
    assert region.evaluate('(el) => el.scrollWidth > el.clientWidth')
    page.screenshot(path=str(artifacts / 'blazor-statement-phone.png'), animations='disabled')
    dialog.get_by_role('button', name='Cari detayına dön', exact=True).click()
    expect(dialog.get_by_role('button', name='İletişim bilgilerini düzenle', exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Tamam', exact=True).click()
    page.set_viewport_size({'width': 1440, 'height': 1000})

    open_statement('Ekstre Tedarikçisi')
    total(3, '-₺75,00 · Cariye borcunuz')
    expect(dialog.locator('tbody')).to_contain_text('Cari devir / düzeltme')
    page.keyboard.press('Escape')
    expect(dialog).to_have_count(0)
    open_statement('Hareketsiz Cari')
    total(3, '₺0,00 · Bakiye kapalı')
    expect(dialog.locator('.statement-pagination')).to_contain_text('0 hareket · 0–0 gösteriliyor')
    page.keyboard.press('Escape')
    open_statement('Genel Müşteri')
    total(3, '₺0,00 · Bakiye kapalı')
    expect(dialog.locator('tbody')).to_contain_text('Tahsilat')
    page.keyboard.press('Escape')
    page.get_by_role('button', name='Ürünler', exact=True).click()

