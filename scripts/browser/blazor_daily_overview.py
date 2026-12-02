"""Daily cards with real API data, independent failure recovery and tenant-safe rendering."""
from datetime import date, timedelta
from decimal import Decimal
import re
import uuid
from playwright.sync_api import expect


def run_focused(browser, base, artifacts):
    from blazor_settlement import run_focused as setup
    setup(browser, base, artifacts, workflow=run)


def run(page, base, tenant, artifacts):
    root = base + f'/api/v1/tenants/{tenant}'
    region = page.get_by_role('region', name='Günlük işletme özeti', exact=True)

    def send(path, body):
        csrf = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        response = page.request.post(root + path, data=body,
                                     headers={'X-CSRF-TOKEN': csrf, 'Idempotency-Key': str(uuid.uuid4())})
        assert response.ok, response.text()
        return response.json()

    def money(value):
        amount = Decimal(str(value))
        digits = f'{abs(amount):,.2f}'.replace(',', '_').replace('.', ',').replace('_', '.')
        return ('-₺' if amount < 0 else '₺') + digits

    fields = {'Bugünkü satış': 'salesNetAmount', 'Bugünkü satış iadesi': 'returnsNetAmount',
              'Bugünkü net satış': 'netSalesAmount', 'Bugünkü müşteri tahsilatı': 'customerCollectionAmount',
              'Bugünkü para çıkışları': 'moneyOutAmount'}

    def check(report):
        expect(region.get_by_role('article')).to_have_count(5)
        for label, field in fields.items():
            expect(region.get_by_role('article', name=label, exact=True).locator('strong')).to_have_text(money(report[field]))
        expect(region).to_contain_text(date.fromisoformat(report['date']).strftime('%d.%m.%Y'))
        expect(region).to_contain_text('Türkiye saati')
        expect(page.get_by_role('region', name='Vade özeti', exact=True)).to_be_visible()
        expect(page.get_by_role('region', name='Stok uyarıları', exact=True)).to_be_visible()

    def choose(name):
        page.get_by_role('button', name='İşletmelerim', exact=True).click()
        page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*' + re.escape(name))).click()
        page.get_by_role('button', name='Genel bakış', exact=True).click()

    page.get_by_role('button', name='Genel bakış', exact=True).click()
    empty = page.request.get(root + '/reports/daily').json()
    check(empty)
    assert all(empty[field] == 0 for field in fields.values())
    today = empty['date']
    yesterday = (date.fromisoformat(today) - timedelta(days=1)).isoformat()
    accounts = {}
    for kind in ['Cash', 'Bank', 'Pos']:
        accounts[kind] = send('/financial-accounts', {'code': 'DAILY-' + kind, 'name': kind, 'kind': kind,
                                                    'openingDate': '2000-01-01', 'openingBalance': 1000})['account']['id']
    party = send('/parties', {'code': 'DAILY', 'name': 'Günlük müşteri', 'isCustomer': True, 'isSupplier': False})
    product = send('/products', {'sku': 'DAILY-STOCK', 'name': 'Günlük stok', 'kind': 'Stock', 'unitPrice': 100,
                                'taxRate': 0, 'priceMode': 'TaxExclusive', 'initialStockQuantity': 10,
                                'initialUnitCost': 30, 'initialStockDate': yesterday, 'minimumStockQuantity': 20})
    service = send('/products', {'sku': 'DAILY-SERVICE', 'name': 'Günlük hizmet', 'kind': 'Service',
                                'unitPrice': 60, 'taxRate': 20, 'priceMode': 'TaxInclusive'})
    old = send('/sales', {'customerId': party['id'], 'operationDate': yesterday,
                         'lines': [{'productId': product['id'], 'quantity': 2, 'unitPrice': 100,
                                    'taxRate': 0, 'priceMode': 'TaxExclusive'}],
                         'immediatePayment': {'accountId': accounts['Bank'], 'method': 'Bank'}})
    send(f'/sales/{old["id"]}/returns', {'operationDate': today, 'reason': 'Günlük iade',
                                       'lines': [{'saleLineId': old['lines'][0]['id'], 'quantity': 1}]})
    send(f'/sales/{old["id"]}/refunds', {'operationDate': today, 'amount': 80, 'method': 'Bank', 'accountId': accounts['Bank']})
    send('/sales', {'useGeneralCustomer': True, 'operationDate': today,
                    'lines': [{'productId': service['id'], 'quantity': 1, 'unitPrice': 60,
                               'taxRate': 20, 'priceMode': 'TaxInclusive'}],
                    'immediatePayments': [{'accountId': accounts['Cash'], 'method': 'Cash', 'amount': 40},
                                          {'accountId': accounts['Bank'], 'method': 'Bank', 'amount': 20}]})
    send('/business-expenses', {'accountId': accounts['Bank'], 'category': 'Other', 'amount': 7,
                               'operationDate': today, 'description': 'Günlük gider'})
    send('/account-transfers', {'sourceAccountId': accounts['Pos'], 'targetAccountId': accounts['Bank'],
                               'amount': 100, 'commissionAmount': 2, 'operationDate': today})
    report = page.request.get(root + '/reports/daily').json()
    assert [report[field] for field in fields.values()] == [50, 100, -50, 60, 89]
    page.get_by_role('button', name='Verileri yenile', exact=True).click()
    check(report)
    expect(region.get_by_role('article', name='Bugünkü satış', exact=True)).to_contain_text('KDV hariç')
    expect(region.get_by_role('article', name='Bugünkü müşteri tahsilatı', exact=True)).to_contain_text('Para iadeleri düşülmeden')
    expect(region).to_contain_text('Transfer anaparası dahil değildir')
    for width in [1440, 390, 320]:
        page.set_viewport_size({'width': width, 'height': 1000 if width == 1440 else 844})
        assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
        expect(region.get_by_role('article', name='Bugünkü net satış', exact=True)).to_contain_text('-₺50,00')
        page.screenshot(path=str(artifacts / f'blazor-daily-overview-{width}.png'), full_page=True, animations='disabled')
    page.set_viewport_size({'width': 1440, 'height': 1000})

    # All sales cards open the existing report for the card's server-provided date, with the metric highlighted.
    dialog = page.get_by_role('dialog')
    for label, value in [('Bugünkü satış', '₺50,00'), ('Bugünkü satış iadesi', '₺100,00'), ('Bugünkü net satış', '-₺50,00')]:
        region.get_by_role('button', name=label + ' ayrıntıları', exact=True).click()
        expect(dialog.get_by_role('heading', name='Satış ve brüt kâr raporu', exact=True)).to_be_visible()
        expect(dialog.get_by_label('Başlangıç tarihi', exact=True)).to_have_value(today)
        expect(dialog.get_by_label('Bitiş tarihi', exact=True)).to_have_value(today)
        expect(dialog.locator('.report-total-selected strong')).to_have_text(value)
        dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
        check(report)

    region.get_by_role('button', name='Bugünkü müşteri tahsilatı ayrıntıları', exact=True).click()
    expect(dialog.get_by_role('heading', name='Müşteri tahsilatları', exact=True)).to_be_visible()
    expect(dialog.get_by_label('İşlem tarihi', exact=True)).to_have_value(today)
    expect(dialog.locator('.statement-totals')).to_contain_text('₺60,00')
    expect(dialog.locator('tbody tr')).to_have_count(2)
    dialog.get_by_label('İşlem tarihi', exact=True).fill(yesterday)
    dialog.get_by_role('button', name='Göster', exact=True).click()
    expect(dialog.locator('.statement-totals')).to_contain_text('₺200,00')
    expect(dialog.locator('tbody tr')).to_have_count(1)
    dialog.get_by_label('İşlem tarihi', exact=True).fill((date.fromisoformat(today) + timedelta(days=1)).isoformat())
    dialog.get_by_role('button', name='Göster', exact=True).click()
    expect(dialog.get_by_text('Bu gün için kayıtlı hareket yok.', exact=True)).to_be_visible()
    expect(dialog.locator('.statement-totals')).to_contain_text('₺0,00')
    dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
    check(report)

    # Exercise actual page boundaries without changing the sum shown in the detail header.
    for i in range(48):
        send('/business-expenses', {'accountId': accounts['Bank'], 'category': 'Other', 'amount': 1,
                                   'operationDate': today, 'description': f'Sayfalama gideri {i}'})
    report = page.request.get(root + '/reports/daily').json()
    assert report['moneyOutAmount'] == 137
    page.get_by_role('button', name='Verileri yenile', exact=True).click()
    check(report)
    page.route('**/reports/daily/movements?*', lambda route: route.fulfill(status=503), times=1)
    region.get_by_role('button', name='Bugünkü para çıkışları ayrıntıları', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('İşlem tamamlanamadı')
    dialog.get_by_role('button', name='Yeniden dene', exact=True).click()
    expect(dialog.get_by_label('İşlem tarihi', exact=True)).to_have_value(today)
    expect(dialog.locator('.statement-totals')).to_contain_text('₺137,00')
    expect(dialog.locator('tbody tr')).to_have_count(50)
    dialog.get_by_role('button', name='Sonraki', exact=True).click()
    expect(dialog.locator('.statement-pagination')).to_contain_text('51–51')
    expect(dialog.locator('.statement-totals')).to_contain_text('₺137,00')
    dialog.get_by_role('button', name='Önceki', exact=True).click()
    expect(dialog.locator('.statement-pagination')).to_contain_text('1–50')
    for width in [390, 320]:
        page.set_viewport_size({'width': width, 'height': 844})
        assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
        expect(dialog.get_by_role('button', name='Göster', exact=True)).to_be_visible()
        page.screenshot(path=str(artifacts / f'blazor-daily-movements-{width}.png'), full_page=True, animations='disabled')
    page.set_viewport_size({'width': 1440, 'height': 1000})
    dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
    check(report)

    # A daily-only outage must not hide the independently loaded stock and due cards or retain old numbers.
    page.route('**/reports/daily', lambda route: route.fulfill(status=503), times=1)
    page.get_by_role('button', name='Verileri yenile', exact=True).click()
    expect(region.get_by_role('alert')).to_contain_text('İşlem tamamlanamadı')
    expect(region.get_by_role('article')).to_have_count(0)
    expect(page.get_by_role('region', name='Stok uyarıları', exact=True)).to_be_visible()
    expect(page.get_by_role('region', name='Vade özeti', exact=True)).to_be_visible()
    region.get_by_role('button', name='Yeniden dene', exact=True).click()
    check(report)

    csrf = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
    created = page.request.post(base + '/api/v1/tenants', data={'name': 'Günlük İkinci İşletme'}, headers={'X-CSRF-TOKEN': csrf})
    assert created.ok, created.text()
    second = created.json()['tenantId']
    # Hold an old-tenant response after the real server has replied, then switch tenants before releasing it.
    page.evaluate('''()=>{window.__dailyFetch=window.fetch;window.__holdDaily=true;window.fetch=async(...args)=>{
        const response=await window.__dailyFetch(...args);
        if(window.__holdDaily&&String(args[0]?.url||args[0]).includes('/reports/daily')){
            window.__holdDaily=false;await new Promise(resolve=>window.__releaseDaily=resolve);
        }return response;};}''')
    page.get_by_role('button', name='Verileri yenile', exact=True).click()
    page.wait_for_function('()=>typeof window.__releaseDaily==="function"')
    expect(region.get_by_role('status')).to_contain_text('Günlük özet hazırlanıyor')
    expect(region.get_by_role('article')).to_have_count(0)
    choose('Günlük İkinci İşletme')
    second_report = page.request.get(base + f'/api/v1/tenants/{second}/reports/daily').json()
    check(second_report)
    page.evaluate('()=>{window.__releaseDaily();window.fetch=window.__dailyFetch;}')
    check(second_report)
    expect(region).not_to_contain_text('-₺50,00')
    # Neither an employee nor a cashier may render financial cards or request the daily report.
    for role in ['Employee', 'Cashier']:
        context = page.context.browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR')
        try:
            worker = context.new_page()
            email = f'daily-{role.lower()}-{uuid.uuid4().hex}@example.test'
            token = context.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
            registered = context.request.post(base + '/api/v1/auth/register',
                data={'email': email, 'password': 'PilotPassword123!', 'displayName': role}, headers={'X-CSRF-TOKEN': token})
            assert registered.ok, registered.text()
            uid = registered.json()['userId']
            logged_in = context.request.post(base + '/api/v1/auth/login',
                data={'email': email, 'password': 'PilotPassword123!'}, headers={'X-CSRF-TOKEN': token})
            assert logged_in.ok, logged_in.text()
            membership = send('/memberships', {'userId': uid})
            if role == 'Cashier':
                csrf = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
                changed = page.request.put(root + f'/memberships/{membership["id"]}/sales-permissions',
                    data={'role': 'Cashier', 'canCollectPayments': True, 'canSellOnCredit': True,
                          'canReturnSales': True, 'canRefundSales': True, 'canChangeSalePrices': True,
                          'maxDiscountPercent': 100, 'version': membership['version'], 'reason': 'Günlük özet rol testi'},
                    headers={'X-CSRF-TOKEN': csrf})
                assert changed.ok, changed.text()
            requests = []
            worker.on('request', lambda request: requests.append(request.url) if '/reports/daily' in request.url else None)
            worker.goto(base + '/tenants')
            worker.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
            worker.get_by_role('button', name='Genel bakış', exact=True).click()
            summary = worker.get_by_role('region', name='Kart özeti', exact=True)
            expect(summary).to_be_visible()
            expect(summary.get_by_text('Yükleniyor', exact=True)).to_have_count(0)
            expect(worker.get_by_role('region', name='Stok uyarıları', exact=True)).to_be_visible()
            expect(worker.get_by_role('region', name='Günlük işletme özeti', exact=True)).to_have_count(0)
            assert not requests, (role, requests)
        finally:
            context.close()
    # A 403 clears the selected membership and removes the previously rendered financial cards.
    page.route('**/reports/daily', lambda route: route.fulfill(status=403), times=1)
    page.get_by_role('button', name='Verileri yenile', exact=True).click()
    expect(page.get_by_role('heading', name='İşletmenizi seçin', exact=True)).to_be_visible()
    expect(region).to_have_count(0)
    page.get_by_role('link', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
    page.get_by_role('button', name='Genel bakış', exact=True).click()
    check(report)
    page.get_by_role('button', name='Çıkış yap', exact=True).click()
    expect(page).to_have_url(base + '/login')
    expect(region).to_have_count(0)
