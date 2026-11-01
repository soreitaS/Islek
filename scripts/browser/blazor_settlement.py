"""Post-sale collections, quantity returns and money refunds against the real API."""
import re
import uuid
from playwright.sync_api import expect


def run_focused(browser, base, artifacts, workflow=None):
    context = browser.new_context(viewport={'width':1440,'height':1000}, locale='tr-TR')
    page = context.new_page()
    errors = []
    page.on('pageerror', lambda error: errors.append(str(error)))
    page.on('console', lambda message: errors.append(message.text) if message.type == 'error' and 'Unhandled exception' in message.text else None)
    email = f'settlement-{uuid.uuid4().hex}@example.test'
    page.goto(base+'/register')
    page.get_by_label('Adınız soyadınız', exact=True).fill('İşlem test sahibi')
    page.get_by_label('E-posta adresi', exact=True).fill(email)
    page.get_by_label('Parola', exact=True).fill('PilotPassword123!')
    page.get_by_role('button', name='Hesabımı oluştur', exact=True).click()
    expect(page.get_by_text('Hesabınız oluşturuldu. E-posta ve parolanızla giriş yapabilirsiniz.', exact=True)).to_be_visible()
    page.get_by_role('main').get_by_role('link', name='Giriş yap', exact=True).last.click()
    page.get_by_label('E-posta adresi', exact=True).fill(email)
    page.get_by_label('Parola', exact=True).fill('PilotPassword123!')
    page.get_by_role('button', name='Giriş yap', exact=True).click()
    expect(page.get_by_role('heading', name='İşine bir yer açalım.', exact=True)).to_be_visible()
    page.get_by_label('İşletme adı', exact=True).fill('Blazor Birinci İşletme')
    page.get_by_role('button', name='İşletme oluştur', exact=True).click()
    expect(page.get_by_role('heading', name='Ürünler', exact=True)).to_be_visible()
    tenant = page.request.get(base+'/api/v1/tenants').json()[0]['tenantId']
    try:
        (workflow or run)(page, base, tenant, artifacts)
        assert not errors, errors
    except Exception:
        print('Blazor test ekranı:', page.locator('body').inner_text(), errors, flush=True)
        page.screenshot(path=str(artifacts/'blazor-settlement-failure.png'), animations='disabled')
        raise
    finally:
        context.close()


def run(page, base, tenant, artifacts):
    root = base + f'/api/v1/tenants/{tenant}'
    dialog = page.get_by_role('dialog')
    user = page.request.get(base + '/api/v1/auth/me').json()['userId']
    today = page.request.get(root + '/sales/receivables').json()['today']
    seen = []
    def track(request):
        if request.method == 'POST' and re.search(r'/sales/[^/]+/(payments|returns|refunds)$', request.url):
            seen.append((request.url, request.headers.get('idempotency-key'), request.post_data_json))
    page.on('request', track)

    def post(path, body):
        token = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        result = page.request.post(root + path, data=body, headers={'X-CSRF-TOKEN': token, 'Idempotency-Key': str(uuid.uuid4())})
        assert result.ok, result.text()
        return result.json()

    def read(sale, suffix=''):
        return page.request.get(root + f'/sales/{sale["id"]}' + suffix).json()

    customer = post('/parties', {'code':'OP-CUSTOMER','name':'İşlem Müşterisi','isCustomer':True,'isSupplier':False})
    product = post('/products', {'sku':'OP-STOCK','name':'İade stok ürünü','kind':'Stock','unitPrice':100,'taxRate':20,'priceMode':'TaxInclusive',
        'initialStockQuantity':10,'initialUnitCost':30,'initialStockDate':today})
    service = post('/products', {'sku':'OP-SERVICE','name':'İade hizmeti','kind':'Service','unitPrice':100,'taxRate':0,'priceMode':'TaxInclusive'})
    accounts = {}
    for kind in ['Cash','Bank','Pos']:
        accounts[kind] = post('/financial-accounts', {'code':'OP-'+kind,'name':'İşlem '+kind,'kind':kind,'openingDate':'2000-01-01','openingBalance':1000 if kind=='Cash' else 0})['account']['id']
    empty = post('/financial-accounts', {'code':'OP-EMPTY','name':'Boş kasa','kind':'Cash','openingDate':'2000-01-01','openingBalance':0})['account']['id']
    source = post('/sales', {'customerId':customer['id'],'operationDate':today,'lines':[
        {'productId':product['id'],'quantity':2,'unitPrice':100,'taxRate':20,'priceMode':'TaxInclusive','discountKind':'Percentage','discountValue':10,'discountReason':'Özgün indirim'},
        {'productId':service['id'],'quantity':1,'unitPrice':100,'taxRate':0,'priceMode':'TaxInclusive'}]})
    def stock():
        return page.request.get(root+f'/products/{product["id"]}').json()['stockQuantity']
    def close():
        dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
    def detail(sale):
        page.get_by_role('button', name='Yenile', exact=True).click()
        page.get_by_role('button', name=sale['number']+' ayrıntıları', exact=True).click()
        expect(dialog.get_by_role('heading', name=sale['number'], exact=True)).to_be_visible()
        expect(dialog.get_by_role('heading', name='Tahsilat geçmişi', exact=True)).to_be_visible()
    def operation(label):
        dialog.get_by_role('button', name=label, exact=True).click()
    def money(amount, method='Cash', account=None, refund=False):
        dialog.get_by_label('Geri ödeme tutarı (₺)' if refund else 'Tahsilat tutarı (₺)', exact=True).fill(str(amount))
        dialog.get_by_label('Ödeme yöntemi' if refund else 'Tahsilat yöntemi', exact=True).select_option(method)
        dialog.get_by_label('Ödeme hesabı' if refund else 'Tahsilat hesabı', exact=True).select_option(account or accounts[method])
    def lost(sale, kind):
        def abort_after_commit(route):
            result = route.fetch()
            assert result.ok, result.text()
            route.abort('failed')
        page.route(f'**/sales/{sale["id"]}/{kind}', abort_after_commit, times=1)
    def retry(sale, label, kind, count):
        expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
        assert len(read(sale, '/'+kind)[kind]) == count
        first = seen[-1]
        close()  # returns to details without clearing the command
        expect(dialog.get_by_role('heading', name=sale['number'], exact=True)).to_be_visible()
        operation(label)
        expect(dialog.get_by_text('Önceki isteğin sonucu henüz doğrulanmadı.', exact=False)).to_be_visible()
        operation('Kaydı kontrol et / tekrar dene')
        expect(dialog.get_by_role('heading', name=sale['number'], exact=True)).to_be_visible()
        assert seen[-1] == first and len(read(sale, '/'+kind)[kind]) == count
        assert page.evaluate('key => sessionStorage.getItem(key)', f'islek.pending{ {"payments":"Payment","returns":"Return","refunds":"Refund"}[kind]}.{user}.{tenant}') is None

    page.get_by_role('button', name='Satışlar', exact=True).click()
    detail(source)
    operation('Tahsilat al')
    expect(dialog.get_by_label('Tahsilat tutarı (₺)', exact=True)).to_be_visible()
    page.screenshot(path=str(artifacts/'blazor-sale-payment-desktop.png'), animations='disabled')
    page.set_viewport_size({'width':390,'height':844})
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts/'blazor-sale-payment-phone.png'), animations='disabled')
    page.set_viewport_size({'width':1440,'height':1000})
    money(281)
    operation('Tahsilatı kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('güncel kalan tutarı aşmayan')
    assert not seen
    money('12,')
    operation('Tahsilatı kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('Geçerli bir sayı')
    money(100, 'Bank')
    expect(dialog.get_by_label('Tahsilat hesabı', exact=True).locator(f'option[value="{accounts["Cash"]}"]')).to_have_count(0)
    money(100)
    lost(source, 'payments')
    operation('Tahsilatı kaydet')
    retry(source, 'Tahsilat sonucunu kontrol et', 'payments', 1)
    assert read(source)['remainingAmount'] == 180 and stock() == 8
    operation('Tahsilat al')
    money(180, 'Bank')
    operation('Tahsilatı kaydet')
    expect(dialog.get_by_role('heading', name=source['number'], exact=True)).to_be_visible()
    expect(dialog.get_by_role('button', name='Tahsilat al', exact=True)).to_have_count(0)
    assert read(source)['remainingAmount'] == 0 and len(read(source,'/payments')['payments']) == 2
    operation('Ürün iadesi')
    quantity = dialog.get_by_label('OP-STOCK · İade stok ürünü · Satır 1', exact=True)
    quantity.fill('3')
    dialog.get_by_label('İade nedeni', exact=True).fill('<img src=x onerror=alert(1)> Kısmi iade')
    operation('İadeyi kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('iade edilebilir miktar arasında')
    quantity.fill('1')
    lost(source, 'returns')
    operation('İadeyi kaydet')
    retry(source, 'İade sonucunu kontrol et', 'returns', 1)
    assert stock() == 9 and read(source)['refundDueAmount'] == 90
    expect(dialog.locator('img')).to_have_count(0)
    expect(dialog.get_by_text('<img src=x onerror=alert(1)> Kısmi iade', exact=False)).to_be_visible()
    operation('Para iadesi yap')
    expect(dialog.get_by_label('Geri ödeme tarihi', exact=True)).to_have_attribute('min', today)
    money(50, account=empty, refund=True)
    operation('Para iadesini kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('bakiyesi bu ödeme için yetersiz')
    assert not read(source,'/refunds')['refunds']
    operation('Güncel bilgileri yükle')
    money(50, refund=True)
    lost(source, 'refunds')
    operation('Para iadesini kaydet')
    retry(source, 'Para iadesi sonucunu kontrol et', 'refunds', 1)
    assert read(source)['refundDueAmount'] == 40 and stock() == 9
    operation('Para iadesi yap')
    money(40, 'Bank', refund=True)
    operation('Para iadesini kaydet')
    expect(dialog.get_by_role('heading', name=source['number'], exact=True)).to_be_visible()
    assert read(source)['refundDueAmount'] == 0
    operation('Ürün iadesi')
    dialog.get_by_label('OP-SERVICE · İade hizmeti · Satır 2', exact=True).fill('1')
    dialog.get_by_label('İade nedeni', exact=True).fill('Hizmet iadesi')
    operation('İadeyi kaydet')
    expect(dialog.get_by_role('heading', name=source['number'], exact=True)).to_be_visible()
    assert stock() == 9 and read(source)['refundDueAmount'] == 100
    operation('Para iadesi yap')
    money(100, 'Card', account=accounts['Pos'], refund=True)
    operation('Para iadesini kaydet')
    expect(dialog.get_by_role('heading', name=source['number'], exact=True)).to_be_visible()
    assert read(source)['netPaidAmount'] == 90
    for kind, balance in [('Cash',1050), ('Bank',140), ('Pos',-100)]:
        account = page.request.get(root + f'/financial-accounts/{accounts[kind]}').json()
        assert account['account']['balance'] == balance
    page.screenshot(path=str(artifacts/'blazor-settlement-desktop.png'), animations='disabled')
    page.set_viewport_size({'width':390,'height':844})
    dialog.get_by_role('heading', name='Para iadesi geçmişi', exact=True).scroll_into_view_if_needed()
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts/'blazor-settlement-phone.png'), animations='disabled')
    page.set_viewport_size({'width':1440,'height':1000})
    close()

    def service_sale(paid=False):
        return post('/sales', {'customerId':customer['id'],'operationDate':today,
            **({'immediatePayment':{'accountId':accounts['Cash'],'method':'Cash'}} if paid else {}),
            'lines':[{'productId':service['id'],'quantity':2,'unitPrice':100,'taxRate':0,'priceMode':'TaxInclusive'}]})
    concurrent = service_sale()
    detail(concurrent)
    operation('Tahsilat al')
    money(200)
    post(f'/sales/{concurrent["id"]}/payments', {'amount':200,'method':'Cash','accountId':accounts['Cash'],'operationDate':today})
    operation('Tahsilatı kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('kalan borcunu aşıyor')
    operation('Güncel bilgileri yükle')
    expect(dialog.get_by_role('button', name='Tahsilatı kaydet', exact=True)).to_be_disabled()
    close()
    expect(dialog.get_by_role('heading', name=concurrent['number'], exact=True)).to_be_visible()
    operation('Ürün iadesi')
    dialog.get_by_label('OP-SERVICE · İade hizmeti · Satır 1', exact=True).fill('1')
    dialog.get_by_label('İade nedeni', exact=True).fill('Eşzamanlı iade')
    post(f'/sales/{concurrent["id"]}/returns', {'operationDate':today,'reason':'Diğer oturum','lines':[{'saleLineId':concurrent['lines'][0]['id'],'quantity':2}]})
    operation('İadeyi kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('kalan iade edilebilir miktarı aşıyor')
    operation('Güncel bilgileri yükle')
    expect(dialog.get_by_role('button', name='İadeyi kaydet', exact=True)).to_be_disabled()
    close()
    expect(dialog.get_by_role('heading', name=concurrent['number'], exact=True)).to_be_visible()
    operation('Para iadesi yap')
    money(200, refund=True)
    post(f'/sales/{concurrent["id"]}/refunds', {'amount':200,'method':'Cash','accountId':accounts['Cash'],'operationDate':today})
    operation('Para iadesini kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('geri ödenecek tutarını aşıyor')
    operation('Güncel bilgileri yükle')
    expect(dialog.get_by_role('button', name='Para iadesini kaydet', exact=True)).to_be_disabled()
    close()
    expect(dialog.get_by_role('heading', name=concurrent['number'], exact=True)).to_be_visible()
    close()

    # No financial request is sent if the recovery command cannot be persisted.
    storage_sale = service_sale()
    detail(storage_sale)
    operation('Tahsilat al')
    money(50)
    before = len(seen)
    page.evaluate('''() => {window.__operationSet=Storage.prototype.setItem;Storage.prototype.setItem=function(k,v){
        if(k.startsWith('islek.pendingPayment.'))throw new DOMException('blocked','QuotaExceededError');return window.__operationSet.call(this,k,v);};}''')
    operation('Tahsilatı kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('tarayıcı oturum depolaması gerekli')
    assert len(seen) == before and read(storage_sale)['paidAmount'] == 0
    page.evaluate('() => {Storage.prototype.setItem=window.__operationSet;}')
    close()
    expect(dialog.get_by_role('heading', name=storage_sale['number'], exact=True)).to_be_visible()
    close()

    # A command left by the legacy UI keeps its target, key and body across a page reload.
    key = str(uuid.uuid4())
    slot = f'islek.pendingPayment.{user}.{tenant}'
    pending = {'key':key,'saleId':storage_sale['id'],'payload':{'amount':50,'method':'Bank','accountId':accounts['Bank'],'operationDate':today,'reference':'Eski UI kaydı'}}
    page.evaluate('args => sessionStorage.setItem(args.slot, JSON.stringify(args.value))', {'slot':slot,'value':pending})
    page.reload()
    page.get_by_role('main').get_by_role('link', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
    page.get_by_role('button', name='Satışlar', exact=True).click()
    expect(page.get_by_text('Tahsilat sonucunu kontrol et:', exact=False)).to_be_visible()
    detail(source)  # recovery must not charge the currently inspected source instead
    operation('Tahsilat sonucunu kontrol et')
    expect(dialog.get_by_text(storage_sale['number'], exact=True)).to_be_visible()
    operation('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('heading', name=storage_sale['number'], exact=True)).to_be_visible()
    assert seen[-1][1] == key and seen[-1][0].endswith(f'/sales/{storage_sale["id"]}/payments')
    assert read(storage_sale)['paidAmount'] == 50 and read(source)['netPaidAmount'] == 90
    close()
    page.remove_listener('request', track)
    page.get_by_role('button', name='Ürünler', exact=True).click()
