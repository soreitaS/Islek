"""Customer aging, paged open documents, recovery and mobile layout with real PostgreSQL/API."""
from datetime import date, timedelta
import re
import uuid
from playwright.sync_api import expect


def run_focused(browser, base, artifacts):
    from blazor_settlement import run_focused as setup
    setup(browser, base, artifacts, workflow=run)


def run(page, base, tenant, artifacts):
    root = base + f'/api/v1/tenants/{tenant}'

    def post(path, body):
        csrf = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        response = page.request.post(root + path, data=body,
            headers={'X-CSRF-TOKEN': csrf, 'Idempotency-Key': str(uuid.uuid4())})
        assert response.ok, response.text()
        return response.json()

    today = page.request.get(root + '/reports/customer-receivables').json()['today']
    past = (date.fromisoformat(today) - timedelta(days=100)).isoformat()
    due = (date.fromisoformat(today) - timedelta(days=10)).isoformat()
    customer = post('/parties', {'code': 'AGING', 'name': 'İstanbul %_ Müşterisi', 'isCustomer': True, 'isSupplier': True})
    post(f'/parties/{customer["id"]}/opening-balances', {'side': 'Customer', 'balance': 150,
        'operationDate': past, 'expectedRevision': 0, 'reason': 'Devir'})
    post(f'/parties/{customer["id"]}/opening-balances', {'side': 'Supplier', 'balance': 40,
        'operationDate': past, 'expectedRevision': 0, 'reason': 'Tedarikçi devri'})
    product = post('/products', {'sku': 'AGING-SERVICE', 'name': 'Hizmet', 'kind': 'Service',
        'unitPrice': 10, 'taxRate': 0, 'priceMode': 'TaxInclusive'})
    sales = []
    for i in range(51):
        sales.append(post('/sales', {'customerId': customer['id'], 'operationDate': past, 'dueDate': due,
            'lines': [{'productId': product['id'], 'quantity': 1, 'unitPrice': 10, 'taxRate': 0, 'priceMode': 'TaxInclusive'}]}))
    for i in range(50):
        other = post('/parties', {'code': f'P-{i:03}', 'name': f'Diğer müşteri {i}', 'isCustomer': True, 'isSupplier': False})
        post(f'/parties/{other["id"]}/opening-balances', {'side': 'Customer', 'balance': 10,
            'operationDate': past, 'expectedRevision': 0, 'reason': 'Devir'})
    reverse = post('/parties', {'code': 'REVERSE', 'name': 'Müşteri lehine', 'isCustomer': True, 'isSupplier': False})
    post(f'/parties/{reverse["id"]}/opening-balances', {'side': 'Customer', 'balance': -25,
        'operationDate': past, 'expectedRevision': 0, 'reason': 'Ters devir'})
    page.get_by_role('button', name='Genel bakış', exact=True).click()
    page.get_by_role('button', name='Müşteri yaşlandırma', exact=True).click()
    dialog = page.get_by_role('dialog')
    expect(dialog.get_by_role('heading', name='Müşteri alacak yaşlandırma', exact=True)).to_be_visible()
    expect(dialog.locator('[data-aging-summary]')).to_contain_text('51 müşteri')
    expect(dialog.locator('.aging-table tbody tr')).to_have_count(50)
    expect(dialog.locator('.aging-balances')).to_contain_text('₺1.160,00')
    dialog.get_by_role('button', name='Sonraki', exact=True).click()
    expect(dialog.locator('.aging-table tbody tr')).to_have_count(1)
    expect(dialog.locator('.aging-balances')).to_contain_text('₺1.160,00')
    dialog.get_by_label('Müşteri ara', exact=True).fill('istanbul %_')
    dialog.get_by_label('Vade grubu', exact=True).select_option('Overdue1To30')
    dialog.get_by_label('Sıralama', exact=True).select_option('Name')
    dialog.get_by_label('Sıralama yönü', exact=True).select_option('false')
    dialog.get_by_role('button', name='Göster', exact=True).click()
    expect(dialog.locator('.aging-table tbody tr')).to_have_count(1)
    expect(dialog.locator('.aging-balances')).to_contain_text('₺660,00')
    expect(dialog.locator('.aging-buckets')).to_contain_text('₺150,00')
    dialog.get_by_role('button', name='AGING açık kalemleri', exact=True).click()
    expect(dialog.get_by_role('heading', name='Müşteri açık kalemleri', exact=True)).to_be_visible()
    expect(dialog.locator('[data-aging-open-total]')).to_contain_text('52 açık kalem · ₺660,00')
    expect(dialog.locator('.aging-items-table tbody tr')).to_have_count(50)
    for width in [1440, 390, 320]:
        page.set_viewport_size({'width': width, 'height': 1000 if width == 1440 else 844})
        assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
        assert dialog.evaluate('(el)=>el.scrollWidth<=el.clientWidth+1')
        page.screenshot(path=str(artifacts / f'blazor-customer-aging-detail-{width}.png'), animations='disabled')
    page.set_viewport_size({'width': 1440, 'height': 1000})
    dialog.get_by_role('button', name='Sonraki', exact=True).click()
    expect(dialog.locator('.aging-items-table tbody tr')).to_have_count(2)
    expect(dialog.locator('.aging-items-table')).to_contain_text('Müşteri devri')
    expect(dialog.locator('[data-aging-open-total]')).to_contain_text('₺660,00')
    dialog.get_by_role('button', name='Önceki', exact=True).click()
    dialog.get_by_role('button', name=sales[0]['number'] + ' satışını aç', exact=True).click()
    expect(dialog.get_by_role('heading', name=sales[0]['number'], exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
    expect(dialog.locator('[data-aging-open-total]')).to_contain_text('52 açık kalem')
    dialog.get_by_role('button', name='Müşteri listesine dön', exact=True).click()
    expect(dialog.get_by_label('Müşteri ara', exact=True)).to_have_value('istanbul %_')
    expect(dialog.get_by_label('Vade grubu', exact=True)).to_have_value('Overdue1To30')
    expect(dialog.locator('.aging-table tbody tr')).to_have_count(1)

    # A failed reload removes stale totals and rows; retry restores current data.
    page.route('**/reports/customer-receivables?*', lambda route: route.fulfill(status=500), times=1)
    dialog.get_by_role('button', name='Listeyi yenile', exact=True).click()
    expect(dialog.get_by_role('alert')).to_be_visible()
    expect(dialog.locator('.aging-balances')).to_have_count(0)
    dialog.get_by_role('button', name='Yeniden dene', exact=True).click()
    expect(dialog.locator('.aging-table tbody tr')).to_have_count(1)
    dialog.get_by_label('Müşteri ara', exact=True).fill('Yok böyle müşteri')
    dialog.get_by_role('button', name='Göster', exact=True).click()
    expect(dialog.get_by_role('heading', name='Bu kapsamda müşteri yok.', exact=True)).to_be_visible()
    dialog.get_by_label('Müşteri ara', exact=True).fill('')
    dialog.get_by_label('Bakiye görünümü', exact=True).select_option('OtherBalances')
    expect(dialog.get_by_label('Vade grubu', exact=True)).to_have_value('All')
    expect(dialog.get_by_label('Vade grubu', exact=True)).to_be_disabled()
    dialog.get_by_role('button', name='Göster', exact=True).click()
    expect(dialog.locator('.aging-table tbody tr')).to_have_count(1)
    expect(dialog.locator('.aging-balances')).to_contain_text('₺25,00')
    dialog.get_by_role('button', name='REVERSE açık kalemleri', exact=True).click()
    expect(dialog.get_by_role('heading', name='Bu müşterinin açık satış veya devir borcu yok.', exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Müşteri listesine dön', exact=True).click()
    for width in [1440, 390, 320]:
        page.set_viewport_size({'width': width, 'height': 1000 if width == 1440 else 844})
        assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
        assert dialog.evaluate('(el)=>el.scrollWidth<=el.clientWidth+1')
        page.screenshot(path=str(artifacts / f'blazor-customer-aging-list-{width}.png'), animations='disabled')
    page.set_viewport_size({'width': 1440, 'height': 1000})
    dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
    page.get_by_role('button', name='Müşteri yaşlandırma', exact=True).click()
    expect(dialog.locator('.aging-table tbody tr')).to_have_count(50)

    # An old request cannot restore financial rows after switching the workspace.
    csrf = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
    second = page.request.post(base + '/api/v1/tenants', data={'name': 'Yaşlandırma boş işletme'},
        headers={'X-CSRF-TOKEN': csrf})
    assert second.ok, second.text()
    page.evaluate('''()=>{window.__agingFetch=window.fetch;window.__holdAging=true;window.fetch=async(...args)=>{
        const response=await window.__agingFetch(...args);
        if(window.__holdAging&&String(args[0]?.url||args[0]).includes('/reports/customer-receivables')){
            window.__holdAging=false;await new Promise(resolve=>window.__releaseAging=resolve);
        }return response;};}''')
    dialog.get_by_role('button', name='Listeyi yenile', exact=True).click()
    page.wait_for_function('()=>typeof window.__releaseAging==="function"')
    expect(dialog.locator('.aging-balances')).to_have_count(0)
    dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
    page.get_by_role('button', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Yaşlandırma boş işletme')).click()
    page.get_by_role('button', name='Genel bakış', exact=True).click()
    page.get_by_role('button', name='Müşteri yaşlandırma', exact=True).click()
    expect(dialog.locator('[data-aging-summary]')).to_contain_text('0 müşteri')
    page.evaluate('()=>{window.__releaseAging();window.fetch=window.__agingFetch;}')
    expect(dialog.locator('.aging-table')).to_have_count(0)
    expect(dialog).not_to_contain_text('İstanbul %_ Müşterisi')
    page.route('**/reports/customer-receivables?*', lambda route: route.fulfill(status=403), times=1)
    dialog.get_by_role('button', name='Listeyi yenile', exact=True).click()
    expect(page.get_by_role('heading', name='İşletmenizi seçin', exact=True)).to_be_visible()
    expect(page.locator('.aging-balances')).to_have_count(0)

    for role in ['Employee', 'Cashier']:
        context = page.context.browser.new_context(locale='tr-TR')
        try:
            worker = context.new_page()
            email = f'aging-{role}-{uuid.uuid4().hex}@example.test'
            token = context.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
            registered = context.request.post(base + '/api/v1/auth/register',
                data={'email': email, 'password': 'PilotPassword123!', 'displayName': role}, headers={'X-CSRF-TOKEN': token})
            assert registered.ok, registered.text()
            logged = context.request.post(base + '/api/v1/auth/login',
                data={'email': email, 'password': 'PilotPassword123!'}, headers={'X-CSRF-TOKEN': token})
            assert logged.ok, logged.text()
            membership = post('/memberships', {'userId': registered.json()['userId']})
            if role == 'Cashier':
                csrf = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
                changed = page.request.put(root + f'/memberships/{membership["id"]}/sales-permissions',
                    data={'role': 'Cashier', 'canCollectPayments': True, 'canSellOnCredit': True,
                        'canReturnSales': True, 'canRefundSales': True, 'canChangeSalePrices': True,
                        'maxDiscountPercent': 100, 'version': membership['version'], 'reason': 'Yaşlandırma erişim testi'},
                    headers={'X-CSRF-TOKEN': csrf})
                assert changed.ok, changed.text()
            requests = []
            worker.on('request', lambda request: requests.append(request.url) if '/reports/customer-receivables' in request.url else None)
            worker.goto(base + '/tenants')
            worker.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
            worker.get_by_role('button', name='Genel bakış', exact=True).click()
            expect(worker.get_by_role('region', name='Stok uyarıları', exact=True)).to_be_visible()
            expect(worker.get_by_role('button', name='Müşteri yaşlandırma', exact=True)).to_have_count(0)
            assert not requests, (role, requests)
        finally:
            context.close()
