"""Sales UI against PostgreSQL: totals, stock, checkout, replay and cashier boundaries."""
from datetime import date
import re
import uuid
from playwright.sync_api import expect


def run(page, base, tenant, artifacts):
    root = base + f'/api/v1/tenants/{tenant}'
    dialog = page.get_by_role('dialog')
    user = page.request.get(base + '/api/v1/auth/me').json()['userId']
    slot = f'islek.pendingSale.{user}.{tenant}'
    today = date.today().isoformat()

    def post(path, body):
        token = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        result = page.request.post(root + path, data=body, headers={'X-CSRF-TOKEN': token, 'Idempotency-Key': str(uuid.uuid4())})
        assert result.ok, result.text()
        return result.json()

    customer = post('/parties', {'code': 'SALE-CUSTOMER', 'name': 'İĞDIR Satış Müşterisi', 'isCustomer': True, 'isSupplier': False})
    stock = post('/products', {'sku': 'SALE-STOCK', 'name': 'Satış Stoklu Ürün', 'kind': 'Stock', 'unitPrice': 120, 'taxRate': 20,
        'priceMode': 'TaxInclusive', 'initialStockQuantity': 10, 'initialUnitCost': 50, 'initialStockDate': today})
    service = post('/products', {'sku': 'SALE-SERVICE', 'name': '<img src=x onerror=alert(1)> Satış Hizmeti', 'kind': 'Service', 'unitPrice': 10, 'taxRate': 0, 'priceMode': 'TaxInclusive'})
    accounts = {}
    for kind in ['Cash', 'Pos', 'Bank']:
        accounts[kind] = post('/financial-accounts', {'code': 'SALE-' + kind.upper(), 'name': 'Satış ' + kind, 'kind': kind, 'openingDate': '2000-01-01', 'openingBalance': 0})['account']['id']

    def sales():
        return page.request.get(root + '/sales?limit=100').json()

    def stock_quantity():
        return page.request.get(root + f'/products/{stock["id"]}').json()['stockQuantity']

    def open_form(customer_id=customer['id']):
        page.get_by_role('button', name='Yeni satış', exact=True).click()
        try:
            dialog.get_by_label('Müşteri', exact=True).select_option(customer_id)
        except Exception:
            print('Satış formu tanısı:', dialog.inner_text(), flush=True)
            print('Taslak modülü:', page.evaluate("""async args => { try { const m=await import('/js/sale-drafts.js'); return m.choose(args.user,args.tenant,null,false); } catch(e){return String(e.stack);} }""", {'user': user, 'tenant': tenant}), flush=True)
            page.screenshot(path=str(artifacts / 'blazor-sale-failure.png'), full_page=True)
            raise

    def line(index=0):
        return dialog.locator('fieldset.receipt-line').filter(has=page.get_by_label('Ürün', exact=True)).nth(index)

    def choose(product, index=0, quantity='1'):
        row = line(index)
        row.get_by_label('Ürün', exact=True).select_option(product['id'])
        row.get_by_label('Miktar', exact=True).fill(quantity)
        return row

    def save():
        dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
        expect(dialog.get_by_role('region', name='Satış satırları')).to_be_visible()

    def close():
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        expect(dialog).to_have_count(0)

    page.get_by_role('button', name='Satışlar', exact=True).click()
    expect(page).to_have_url(base + '/sales')
    expect(page.get_by_role('heading', name='Satışlar', exact=True)).to_be_visible()
    assert len(sales()) == 100  # Existing fixtures already exceed the legacy endpoint's limit.
    open_form()
    # All card pages load, including SALE-* products after the CSV fixture's first 100.
    choose(stock, quantity='2')
    dialog.get_by_role('button', name='Satır ekle', exact=True).click()
    choose(service, 1, '3')
    dialog.get_by_label('Vade tarihi (isteğe bağlı)', exact=True).fill('2099-12-31')
    dialog.get_by_label('Açıklama / referans (isteğe bağlı)', exact=True).fill('<svg onload=alert(1)>')
    dialog.get_by_label('Miktar', exact=True).first.fill('70000000000000000000000000000')
    dialog.get_by_label('Açıklama / referans (isteğe bağlı)', exact=True).focus()
    expect(dialog.locator('.receipt-preview')).to_contain_text('Geçerli ürün')
    dialog.get_by_label('Miktar', exact=True).first.fill('2')
    dialog.get_by_label('Açıklama / referans (isteğe bağlı)', exact=True).focus()
    expect(dialog.locator('.receipt-preview')).to_contain_text('Tahmini toplam: ₺270,00')
    save()
    credit = sales()[0]
    assert credit['totalAmount'] == 270 and credit['remainingAmount'] == 270 and credit['dueDate'] == '2099-12-31'
    assert credit['netAmount'] == 230 and credit['taxAmount'] == 40 and stock_quantity() == 8
    expect(dialog.locator('img, svg[onload]')).to_have_count(0)
    expect(dialog.get_by_text('<svg onload=alert(1)>', exact=False)).to_be_visible()
    close()
    page.get_by_label('Satışlar içinde ara', exact=True).fill('igdir')
    expect(page.locator('tbody tr')).to_have_count(1)
    page.get_by_label('Satışlar içinde ara', exact=True).fill('')

    # General Customer enforces immediate checkout and strips the hidden due date.
    open_form()
    dialog.get_by_label('Vade tarihi (isteğe bağlı)', exact=True).fill('2099-12-31')
    dialog.get_by_label('Müşteri', exact=True).select_option('general')
    expect(dialog.get_by_label('Satış şekli', exact=True)).to_have_value('Immediate')
    expect(dialog.get_by_label('Vade tarihi (isteğe bağlı)', exact=True)).to_have_count(0)
    row = choose(stock)
    row.get_by_label('Satır iskontosu', exact=True).select_option('Percentage')
    row.get_by_label('İskonto değeri', exact=True).fill('10')
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    expect(dialog.locator('.validation-errors')).to_contain_text('iskonto nedeni zorunludur')
    assert stock_quantity() == 8
    row.get_by_label('İskonto nedeni', exact=True).fill('Kampanya')
    dialog.get_by_label('Ödemeyi böl (karma ödeme)', exact=True).check()
    dialog.get_by_label('Tahsilat hesabı', exact=True).select_option(accounts['Cash'])
    dialog.get_by_label('Ödeme tutarı (₺)', exact=True).fill('40')
    dialog.get_by_role('button', name='Ödeme satırı ekle', exact=True).click()
    dialog.get_by_label('Tahsilat yöntemi', exact=True).nth(1).select_option('Card')
    expect(dialog.get_by_label('Tahsilat hesabı', exact=True).nth(1).locator(f'option[value="{accounts["Cash"]}"]')).to_have_count(0)
    dialog.get_by_label('Tahsilat hesabı', exact=True).nth(1).select_option(accounts['Pos'])
    dialog.get_by_label('Ödeme tutarı (₺)', exact=True).nth(1).fill('60')
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    expect(dialog.locator('.validation-errors')).to_contain_text('Ödeme toplamı')
    assert stock_quantity() == 8
    dialog.get_by_role('button', name='Kalanı bu satıra yaz', exact=True).nth(1).click()
    expect(dialog.get_by_label('Ödeme tutarı (₺)', exact=True).nth(1)).to_have_value(re.compile(r'^68(?:[.,]0+)?$'))
    save()
    immediate = sales()[0]
    assert immediate['paidAtCheckout'] and immediate['paidAmount'] == 108 and immediate['remainingAmount'] == 0
    assert immediate['dueDate'] is None and immediate['customerName'] == 'Genel Müşteri' and stock_quantity() == 7
    assert len(page.request.get(root + f'/sales/{immediate["id"]}/payments').json()['payments']) == 2
    close()

    # Net/tax rounding and amount discount are verified against server-calculated totals.
    open_form()
    row = choose(service)
    row.get_by_label('Birim satış fiyatı (₺)', exact=True).fill('0.06')
    row.get_by_label('KDV (%)', exact=True).fill('10')
    row.get_by_label('Satış fiyatı', exact=True).select_option('TaxExclusive')
    row.get_by_label('Satır iskontosu', exact=True).select_option('Amount')
    row.get_by_label('İskonto değeri', exact=True).fill('0.01')
    row.get_by_label('İskonto nedeni', exact=True).fill('Yuvarlama testi')
    dialog.get_by_label('Açıklama / referans (isteğe bağlı)', exact=True).focus()
    expect(dialog.locator('.receipt-preview')).to_contain_text('Tahmini toplam: ₺0,06')
    save()
    rounded = sales()[0]
    assert rounded['totalAmount'] == 0.06 and rounded['taxAmount'] == 0.01 and rounded['lines'][0]['discountAmount'] == 0.01
    close()

    open_form()
    choose(stock, quantity='8')
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('stok yetersiz')
    assert stock_quantity() == 7
    assert page.evaluate('(key) => sessionStorage.getItem(key)', slot) is None
    dialog.get_by_role('button', name='Güncel satış bilgilerini yükle', exact=True).click()
    dialog.get_by_label('Müşteri', exact=True).select_option(customer['id'])
    choose(stock)
    # Storage failure must prevent posting entirely.
    posts = []
    def track(request):
        if request.method == 'POST' and request.url == root + '/sales':
            posts.append(request)
    page.on('request', track)
    page.evaluate("""() => { window.__saleSet = Storage.prototype.setItem;
      Storage.prototype.setItem = function(key,value) { if(key.includes('pendingSale.')) throw new DOMException('full','QuotaExceededError'); return window.__saleSet.call(this,key,value); }; }""")
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('depolaması gerekli')
    assert not posts
    page.evaluate('() => { Storage.prototype.setItem = window.__saleSet; }')
    page.remove_listener('request', track)
    # Lose an already committed response and recover with the identical key/payload.
    sent = []
    def lose(route):
        if route.request.method != 'POST':
            route.continue_()
            return
        stored = page.evaluate('(key) => JSON.parse(sessionStorage.getItem(key))', slot)
        assert stored['key'] == route.request.headers['idempotency-key']
        sent.append((stored['key'], route.request.post_data_json))
        response = route.fetch()
        assert response.ok, response.text()
        route.abort()
    page.route(root + '/sales', lose)
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
    page.unroute(root + '/sales', lose)
    assert stock_quantity() == 6
    # The shared pending slot also accepts a request originating from a legacy cart.
    draft_slot = f'islek.sale-drafts.v1.{user}.{tenant}'
    page.evaluate("""args => { const pending=JSON.parse(sessionStorage.getItem(args.slot));
        pending.draftId=pending.key; sessionStorage.setItem(args.slot,JSON.stringify(pending));
        sessionStorage.setItem(args.drafts+'.current',JSON.stringify({id:pending.key})); }""", {'slot': slot, 'drafts': draft_slot})
    page.reload()
    page.get_by_role('main').get_by_role('link', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor İkinci İşletme')).click()
    page.get_by_role('button', name='Satışlar', exact=True).click()
    expect(page.get_by_role('button', name='Satış sonucunu kontrol et', exact=True)).to_have_count(0)
    page.get_by_role('button', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
    page.get_by_role('button', name='Satışlar', exact=True).click()
    page.get_by_role('button', name='Satış sonucunu kontrol et', exact=True).click()
    with page.expect_request(lambda request: request.method == 'POST' and request.url == root + '/sales') as replay:
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
    expect(dialog.get_by_role('region', name='Satış satırları')).to_be_visible()
    assert (replay.value.headers['idempotency-key'], replay.value.post_data_json) == sent[0]
    assert stock_quantity() == 6 and page.evaluate('(key) => sessionStorage.getItem(key)', slot) is None
    assert sent[0][0] in page.evaluate('(key) => JSON.parse(localStorage.getItem(key)).completed', draft_slot)
    assert page.evaluate('(key) => sessionStorage.getItem(key)', draft_slot + '.current') is None
    close()
    page.screenshot(path=str(artifacts / 'blazor-sales-desktop.png'), full_page=True, animations='disabled')
    open_form()
    choose(service)
    page.set_viewport_size({'width': 390, 'height': 844})
    dialog.evaluate('(el) => el.scrollTop = 0')
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts / 'blazor-sale-form-phone.png'), animations='disabled')
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()
    page.set_viewport_size({'width': 1440, 'height': 1000})
    # Deep-link navigation is also used by collection allocation details.
    page.evaluate("""url => { const a = document.createElement('a'); a.href=url; a.textContent='Satış bağlantısı'; document.body.appendChild(a); a.click(); a.remove(); }""", base + '/sales?id=' + credit['id'])
    expect(dialog.get_by_role('heading', name=credit['number'], exact=True)).to_be_visible()
    close()
    page.get_by_role('button', name='Ürünler', exact=True).click()
    return {'service': service['id'], 'customer': customer['id'], 'account': accounts['Cash'], 'ownerSale': credit['id']}


def cashier(owner, staff, base, tenant, member, fixture):
    root = base + f'/api/v1/tenants/{tenant}'
    dialog = staff.get_by_role('dialog')
    assert staff.request.get(root + '/sales').status == 403
    assert staff.request.get(root + '/products/by-barcode?barcode=0000123').status == 403
    expect(staff.get_by_role('button', name='Satışlar', exact=True)).to_have_count(0)

    def permissions(collect, credit, returns=False, refunds=False):
        current = next(x for x in owner.request.get(root + '/memberships').json() if x['id'] == member['id'])
        csrf = owner.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        response = owner.request.put(root + f'/memberships/{member["id"]}/sales-permissions', headers={'X-CSRF-TOKEN': csrf}, data={
            'role': 'Cashier', 'canCollectPayments': collect, 'canSellOnCredit': credit, 'canReturnSales': returns,
            'canRefundSales': refunds, 'canChangeSalePrices': False, 'maxDiscountPercent': 10, 'version': current['version'], 'reason': 'Blazor kasiyer testi'})
        assert response.ok, response.text()
        staff.get_by_role('button', name='İşletmelerim', exact=True).click()
        staff.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
        staff.get_by_role('button', name='Satışlar', exact=True).click()

    permissions(False, True)
    staff.get_by_role('button',name='Genel bakış',exact=True).click()
    expect(staff.get_by_role('heading',name=re.compile('Merhaba,'))).to_be_visible()
    for label in ['Satış raporu','Dönem özeti','Vade takibi']:
        expect(staff.get_by_role('button',name=label,exact=True)).to_have_count(0)
    assert staff.request.get(root+'/reports/sales').status==403
    staff.get_by_role('button',name='Yeni satış',exact=True).click()
    expect(dialog.get_by_label('Müşteri',exact=True)).to_be_visible()
    dialog.get_by_role('button',name='Pencereyi kapat',exact=True).click()
    staff.get_by_role('button',name='Satışlar',exact=True).click()
    expect(staff.get_by_role('heading', name='Satış bulunamadı.', exact=True)).to_be_visible()
    staff.get_by_role('button', name='Yeni satış', exact=True).click()
    dialog.get_by_label('Müşteri', exact=True).select_option(fixture['customer'])
    expect(dialog.locator('#sale-customer option[value="general"]')).to_have_count(0)
    assert staff.request.get(root + '/products/by-barcode?barcode=0000123').status == 200
    dialog.get_by_label('Barkod', exact=True).fill('kasiyer-bulunamayan')
    dialog.get_by_label('Barkod', exact=True).press('Enter')
    expect(dialog.locator('#barcode-status')).to_contain_text('aktif ürün bulunamadı')
    dialog.get_by_label('Ürün', exact=True).select_option(fixture['service'])
    expect(dialog.get_by_label('Birim satış fiyatı (₺)', exact=True)).to_be_disabled()
    expect(dialog.get_by_label('KDV (%)', exact=True)).to_be_disabled()
    dialog.get_by_label('Satır iskontosu', exact=True).select_option('Percentage')
    dialog.get_by_label('İskonto nedeni', exact=True).fill('Kasiyer indirimi')
    dialog.get_by_label('İskonto değeri', exact=True).fill('15')
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    expect(dialog.locator('.validation-errors')).to_contain_text('yetki sınırını')
    dialog.get_by_label('İskonto değeri', exact=True).fill('10')
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    expect(dialog.get_by_role('region', name='Satış satırları')).to_be_visible()
    own = staff.request.get(root + '/sales').json()
    assert len(own) == 1 and own[0]['totalAmount'] == 9
    expect(dialog.get_by_role('button', name='Tahsilat al', exact=True)).to_have_count(0)
    expect(dialog.get_by_role('button', name='Ürün iadesi', exact=True)).to_have_count(0)
    expect(dialog.get_by_role('button', name='Para iadesi yap', exact=True)).to_have_count(0)
    assert staff.request.get(root + f'/sales/{fixture["ownerSale"]}').status == 404
    assert staff.request.get(root + f'/sales/{fixture["ownerSale"]}/repeat-template').status == 404
    assert staff.request.get(root + '/sales/receivables').status == 403
    expect(staff.get_by_role('button', name='Vade takibi', exact=True)).to_have_count(0)
    for endpoint in ['due-date', 'shares', 'reminder']:
        assert staff.request.get(root + f'/sales/{own[0]["id"]}/{endpoint}').status == 403
    for label in ['Vade düzenle', 'Paylaşım bağlantıları', 'Hatırlatma hazırla']:
        expect(dialog.get_by_role('button', name=label, exact=True)).to_have_count(0)
    dialog.get_by_role('button', name='Görsel / PDF paylaş', exact=True).click()
    expect(dialog.get_by_role('button', name='PDF hazırla', exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
    expect(dialog.get_by_role('heading', name=own[0]['number'], exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Bu satıştan yeni sepet', exact=True).click()
    expect(dialog.get_by_label('Satır iskontosu', exact=True)).to_have_value('None')
    expect(dialog.get_by_label('Birim satış fiyatı (₺)', exact=True)).to_have_value(re.compile(r'^10(?:[.,]0+)?$'))
    own_memory = dialog.locator('[data-price-memory]')
    expect(own_memory).to_contain_text('Kendi satışların')
    expect(own_memory).to_contain_text(own[0]['number'])
    expect(own_memory.get_by_role('button', name='İskonto sonrası son fiyatı kullan', exact=True)).to_be_disabled()
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()
    permissions(True, False)
    staff.get_by_role('button', name='Yeni satış', exact=True).click()
    dialog.get_by_label('Müşteri', exact=True).select_option('general')
    expect(dialog.get_by_label('Satış şekli', exact=True)).to_have_value('Immediate')
    expect(dialog.locator('#sale-settlement option[value="Credit"]')).to_be_disabled()
    dialog.get_by_label('Ürün', exact=True).select_option(fixture['service'])
    dialog.get_by_label('Tahsilat hesabı', exact=True).select_option(fixture['account'])
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    expect(dialog.get_by_role('region', name='Satış satırları')).to_be_visible()
    assert len(staff.request.get(root + '/sales').json()) == 2
    dialog.get_by_role('button', name='Tamam', exact=True).click()
    # Authorized cashier can collect/return/refund own sales; owner records remain invisible.
    permissions(True, False, True, True)
    staff.get_by_role('button', name=own[0]['number'] + ' ayrıntıları', exact=True).click()
    dialog.get_by_role('button', name='Tahsilat al', exact=True).click()
    dialog.get_by_label('Tahsilat hesabı', exact=True).select_option(fixture['account'])
    dialog.get_by_role('button', name='Tahsilatı kaydet', exact=True).click()
    expect(dialog.get_by_role('heading', name=own[0]['number'], exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Ürün iadesi', exact=True).click()
    dialog.get_by_label(re.compile('SALE-SERVICE.*Satır 1')).fill('1')
    dialog.get_by_label('İade nedeni', exact=True).fill('Kasiyer iadesi')
    dialog.get_by_role('button', name='İadeyi kaydet', exact=True).click()
    expect(dialog.get_by_role('heading', name=own[0]['number'], exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Para iadesi yap', exact=True).click()
    dialog.get_by_label('Ödeme hesabı', exact=True).select_option(fixture['account'])
    dialog.get_by_role('button', name='Para iadesini kaydet', exact=True).click()
    expect(dialog.get_by_role('heading', name=own[0]['number'], exact=True)).to_be_visible()
    settled = staff.request.get(root + f'/sales/{own[0]["id"]}').json()
    assert settled['netPaidAmount'] == 0 and settled['refundDueAmount'] == 0
    for kind in ['payments', 'returns', 'refunds']:
        assert staff.request.get(root + f'/sales/{fixture["ownerSale"]}/{kind}').status == 404
    dialog.get_by_role('button', name='Tamam', exact=True).click()
    staff.get_by_role('button', name='Cariler', exact=True).click()
    assert staff.request.get(root+'/goods-receipts').status==403
    protected_payment=root+f'/goods-receipts/{uuid.uuid4()}/payments'
    assert staff.request.get(protected_payment).status==403
    supplier_csrf=staff.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
    assert staff.request.post(protected_payment,data={'amount':1,'method':'Cash','operationDate':date.today().isoformat(),'accountId':fixture['account']},headers={'X-CSRF-TOKEN':supplier_csrf,'Idempotency-Key':str(uuid.uuid4())}).status==403
    protected_return=root+f'/goods-receipts/{uuid.uuid4()}/returns'
    assert staff.request.get(protected_return).status==403
    assert staff.request.post(protected_return,data={'operationDate':date.today().isoformat(),'reason':'Yetki testi','lines':[{'receiptLineId':str(uuid.uuid4()),'quantity':1}]},headers={'X-CSRF-TOKEN':supplier_csrf,'Idempotency-Key':str(uuid.uuid4())}).status==403
    protected_refund=root+f'/goods-receipts/{uuid.uuid4()}/refunds'
    assert staff.request.get(protected_refund).status==403
    assert staff.request.post(protected_refund,data={'amount':1,'method':'Cash','operationDate':date.today().isoformat(),'accountId':fixture['account']},headers={'X-CSRF-TOKEN':supplier_csrf,'Idempotency-Key':str(uuid.uuid4())}).status==403
    protected_accounts=root+'/financial-accounts'
    assert staff.request.get(protected_accounts).status==403
    assert staff.request.post(protected_accounts,data={'code':'DENIED','name':'Denied','kind':'Cash','openingDate':date.today().isoformat(),'openingBalance':0},headers={'X-CSRF-TOKEN':supplier_csrf,'Idempotency-Key':str(uuid.uuid4())}).status==403
    assert staff.request.post(root+'/account-transfers',data={'sourceAccountId':str(uuid.uuid4()),'targetAccountId':str(uuid.uuid4()),'amount':1,'operationDate':date.today().isoformat()},headers={'X-CSRF-TOKEN':supplier_csrf,'Idempotency-Key':str(uuid.uuid4())}).status==403
    assert staff.request.get(root+'/pos-commission-expenses').status==403
    denied_count=protected_accounts+f'/{fixture["account"]}/cash-counts'
    assert staff.request.get(denied_count).status==403
    assert staff.request.get(denied_count+'/preview?date='+date.today().isoformat()).status==403
    assert staff.request.post(denied_count,data={'operationDate':date.today().isoformat(),'countedAmount':0,'reason':None,'movementRevision':'A'*64,'expectedCountRevision':0},headers={'X-CSRF-TOKEN':supplier_csrf,'Idempotency-Key':str(uuid.uuid4())}).status==403
    protected_expenses=root+'/business-expenses'
    assert staff.request.get(protected_expenses).status==403
    assert staff.request.get(protected_expenses+'/'+str(uuid.uuid4())).status==403
    assert staff.request.post(protected_expenses,data={'accountId':fixture['account'],'category':'Other','amount':1,'operationDate':date.today().isoformat(),'description':'Yetki testi'},headers={'X-CSRF-TOKEN':supplier_csrf,'Idempotency-Key':str(uuid.uuid4())}).status==403
    assert staff.request.get(root+'/reports/profitability').status==403
    expect(staff.get_by_role('button',name='Giderler',exact=True)).to_have_count(0)
    staff.evaluate("()=>{const a=document.createElement('a');a.href='/expenses';document.body.append(a);a.click();a.remove();}")
    expect(staff.get_by_text('Giderlere erişmek için işletme sahibi yetkisi gerekir.',exact=True)).to_be_visible()
    staff.get_by_role('button',name='Cariler',exact=True).click()
    expect(staff.get_by_role('button',name='Kasa ve banka',exact=True)).to_have_count(0)
    staff.evaluate("()=>{const a=document.createElement('a');a.href='/accounts';document.body.append(a);a.click();a.remove();}")
    expect(staff.get_by_text('Kasa ve banka yönetimine erişmek için işletme sahibi yetkisi gerekir.',exact=True)).to_be_visible()
    staff.get_by_role('button',name='Cariler',exact=True).click()
    expect(staff.get_by_role('button',name='Mal girişleri',exact=True)).to_have_count(0)
    staff.evaluate('''()=>{const a=document.createElement('a');a.href='/receipts';document.body.append(a);a.click();a.remove();}''')
    expect(staff.get_by_text('Mal girişlerine erişmek için işletme sahibi yetkisi gerekir.',exact=True)).to_be_visible()
    staff.get_by_role('button',name='Cariler',exact=True).click()
