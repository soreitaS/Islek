"""Historical prices and repeated carts with real sales/returns and current catalog data."""
import re
import uuid
from playwright.sync_api import expect


def run(page, base, tenant, artifacts):
    root = base + f'/api/v1/tenants/{tenant}'
    dialog = page.get_by_role('dialog')
    user = page.request.get(base + '/api/v1/auth/me').json()['userId']
    slot = f'islek.sale-drafts.v1.{user}.{tenant}'
    today = page.request.get(root + '/sales/receivables').json()['today']
    posts = []
    def track(request):
        if request.method == 'POST' and request.url == root + '/sales':
            posts.append(request)
    page.on('request', track)

    def send(method, path, body):
        csrf = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        response = page.request.fetch(root + path, method=method, data=body, headers={'X-CSRF-TOKEN': csrf, 'Idempotency-Key': str(uuid.uuid4())})
        assert response.ok, response.text()
        return response.json()

    def post(path, body):
        return send('POST', path, body)

    customer = post('/parties', {'code': 'M-CUSTOMER', 'name': 'Fiyat Hafızası Müşterisi', 'isCustomer': True, 'isSupplier': False})
    other = post('/parties', {'code': 'M-OTHER', 'name': 'Fiyat Geçmişi Olmayan', 'isCustomer': True, 'isSupplier': False})
    cash = post('/financial-accounts', {'code': 'M-CASH', 'name': 'Tekrar Sepet Kasası', 'kind': 'Cash', 'openingDate': '2000-01-01', 'openingBalance': 0})['account']['id']
    product = post('/products', {'sku': 'M-STOCK', 'name': 'Eski tekrar ürünü', 'kind': 'Stock', 'unitPrice': 100, 'taxRate': 20, 'priceMode': 'TaxInclusive',
        'initialStockQuantity': 10, 'initialUnitCost': 10, 'initialStockDate': '2026-01-01'})
    service = post('/products', {'sku': 'M-SERVICE', 'name': 'Tekrar Hizmeti', 'kind': 'Service', 'unitPrice': 50, 'taxRate': 20, 'priceMode': 'TaxInclusive'})
    source = post('/sales', {'customerId': customer['id'], 'operationDate': '2026-01-10', 'reference': 'PRIVATE OLD REFERENCE',
        'immediatePayment': {'accountId': cash, 'method': 'Cash'}, 'lines': [{'productId': product['id'], 'quantity': 2, 'unitPrice': 100, 'taxRate': 20,
            'priceMode': 'TaxInclusive', 'discountKind': 'Percentage', 'discountValue': 10, 'discountReason': 'PRIVATE OLD DISCOUNT'}]})
    post(f'/sales/{source["id"]}/returns', {'operationDate': '2026-01-11', 'reason': 'Kısmi iade', 'lines': [{'saleLineId': source['lines'][0]['id'], 'quantity': 1}]})

    def stock():
        return page.request.get(root + f'/products/{product["id"]}').json()

    def close():
        dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
        expect(dialog).to_have_count(0)

    def detail(sale):
        page.get_by_role('button', name='Yenile', exact=True).click()
        page.get_by_role('button', name=sale['number'] + ' ayrıntıları', exact=True).click()
        expect(dialog.get_by_role('heading', name=sale['number'], exact=True)).to_be_visible()

    def repeat(sale):
        detail(sale)
        dialog.get_by_role('button', name='Bu satıştan yeni sepet', exact=True).click()
        expect(dialog.get_by_label('Sepet adı (isteğe bağlı)', exact=True)).to_have_value(sale['number'] + ' tekrar')

    page.get_by_role('button', name='Satışlar', exact=True).click()
    page.get_by_role('button', name='Sepetler', exact=True).click()
    dialog.get_by_role('button', name='Yeni boş satış', exact=True).click()
    dialog.get_by_label('Sepet adı (isteğe bağlı)', exact=True).fill('Korunacak önceki sepet')
    dialog.get_by_label('Müşteri', exact=True).select_option(other['id'])
    dialog.get_by_label('Ürün', exact=True).select_option(service['id'])
    close()
    current = stock()
    send('PUT', f'/products/{product["id"]}', {'name': 'Güncel tekrar ürünü', 'category': None, 'brand': None, 'unitPrice': 150,
        'taxRate': 10, 'priceMode': 'TaxExclusive', 'version': current['version'], 'reason': 'Güncel fiyat'})
    repeat_day = page.request.get(root + '/sales/receivables').json()['today']
    repeat(source)
    expect(dialog.get_by_label('Müşteri', exact=True)).to_have_value(customer['id'])
    expect(dialog.get_by_label('Miktar', exact=True)).to_have_value(re.compile(r'^2(?:[.,]0+)?$'))
    expect(dialog.get_by_label('Birim satış fiyatı (₺)', exact=True)).to_have_value(re.compile(r'^150(?:[.,]0+)?$'))
    expect(dialog.get_by_label('KDV (%)', exact=True)).to_have_value(re.compile(r'^10(?:[.,]0+)?$'))
    expect(dialog.get_by_label('Satış fiyatı', exact=True)).to_have_value('TaxExclusive')
    expect(dialog.get_by_label('Satır iskontosu', exact=True)).to_have_value('None')
    expect(dialog.get_by_label('Açıklama / referans (isteğe bağlı)', exact=True)).to_have_value('')
    expect(dialog.get_by_label('Vade tarihi (isteğe bağlı)', exact=True)).to_have_value('')
    # Istanbul midnight can fall between preparing the cart and checking it.
    current_day = page.request.get(root + '/sales/receivables').json()['today']
    expect(dialog.get_by_label('İşlem tarihi', exact=True)).to_have_value(re.compile('^(' + re.escape(repeat_day) + '|' + re.escape(current_day) + ')$'))
    expect(dialog.get_by_label('Satış şekli', exact=True)).to_have_value('Credit')
    assert not posts and stock()['stockQuantity'] == 9
    carts = page.evaluate('(key) => JSON.parse(localStorage.getItem(key)).drafts', slot)
    assert any(x['title'] == 'Korunacak önceki sepet' for x in carts)
    repeated = next(x for x in carts if x['title'] == source['number'] + ' tekrar')
    assert repeated['id'] != source['id']
    memory = dialog.locator('[data-price-memory]')
    expect(memory).to_contain_text(source['number'])
    expect(memory).to_contain_text('İskonto sonrası birim: ₺90,00')
    dialog.get_by_label('Satır iskontosu', exact=True).select_option('Percentage')
    dialog.get_by_label('İskonto değeri', exact=True).fill('5')
    dialog.get_by_label('İskonto nedeni', exact=True).fill('Yeni indirim')
    memory.get_by_role('button', name='İskonto sonrası son fiyatı kullan', exact=True).click()
    expect(dialog.get_by_label('Birim satış fiyatı (₺)', exact=True)).to_have_value(re.compile(r'^90(?:[.,]0+)?$'))
    expect(dialog.get_by_label('KDV (%)', exact=True)).to_have_value(re.compile(r'^20(?:[.,]0+)?$'))
    expect(dialog.get_by_label('Satış fiyatı', exact=True)).to_have_value('TaxInclusive')
    expect(dialog.get_by_label('Satır iskontosu', exact=True)).to_have_value('None')
    expect(dialog.get_by_label('İskonto nedeni', exact=True)).to_have_count(0)
    dialog.get_by_label('Miktar', exact=True).fill('12,')
    memory.get_by_role('button', name='İskonto sonrası son fiyatı kullan', exact=True).click()
    expect(dialog.get_by_label('Miktar', exact=True)).to_have_value('12,')
    dialog.get_by_label('Miktar', exact=True).fill('1')
    dialog.get_by_label('Müşteri', exact=True).select_option(other['id'])
    expect(memory).to_contain_text('önceki satış fiyatı bulunamadı')
    expect(dialog.get_by_label('Birim satış fiyatı (₺)', exact=True)).to_have_value(re.compile(r'^90(?:[.,]0+)?$'))

    # A canceled old customer's response must not reappear or change the typed price.
    page.evaluate('''customer => {window.__memoryFetch=window.fetch;window.fetch=async(...args)=>{
        const response=await window.__memoryFetch(...args);const url=String(args[0]?.url||args[0]);
        if(url.includes('/last-customer-price?')&&url.includes(customer))await new Promise(resolve=>window.__releaseMemory=resolve);
        return response;};}''', customer['id'])
    dialog.get_by_label('Müşteri', exact=True).select_option(customer['id'])
    page.wait_for_function('() => typeof window.__releaseMemory === "function"')
    dialog.get_by_label('Müşteri', exact=True).select_option(other['id'])
    expect(memory).to_contain_text('önceki satış fiyatı bulunamadı')
    dialog.get_by_label('Birim satış fiyatı (₺)', exact=True).fill('88')
    page.evaluate('window.__releaseMemory();window.fetch=window.__memoryFetch;')
    page.wait_for_timeout(150)
    expect(memory).not_to_contain_text(source['number'])
    expect(dialog.get_by_label('Birim satış fiyatı (₺)', exact=True)).to_have_value('88')
    page.route('**/sales/last-customer-price?*', lambda route: route.fulfill(status=503), times=1)
    dialog.get_by_label('Müşteri', exact=True).select_option(customer['id'])
    expect(memory.get_by_role('alert')).to_contain_text('İşlem tamamlanamadı')
    memory.get_by_role('button', name='Yeniden dene', exact=True).click()
    expect(memory).to_contain_text(source['number'])
    expect(dialog.get_by_label('Birim satış fiyatı (₺)', exact=True)).to_have_value('88')
    page.screenshot(path=str(artifacts / 'blazor-price-memory-desktop.png'), animations='disabled')
    page.set_viewport_size({'width':390,'height':844})
    memory.scroll_into_view_if_needed()
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts / 'blazor-price-memory-phone.png'), animations='disabled')
    page.set_viewport_size({'width':1440,'height':1000})
    close()

    tiny = post('/products', {'sku':'M-TINY','name':'Çok küçük birim','kind':'Service','unitPrice':0.0001,'taxRate':0,'priceMode':'TaxExclusive'})
    post('/sales', {'customerId':customer['id'],'operationDate':today,'lines':[{'productId':tiny['id'],'quantity':1000000,'unitPrice':0.0001,'taxRate':0,'priceMode':'TaxExclusive','discountKind':'Amount','discountValue':99.99,'discountReason':'Sınır testi'}]})
    page.get_by_role('button', name='Sepetler', exact=True).click()
    dialog.get_by_role('button', name='Yeni boş satış', exact=True).click()
    dialog.get_by_label('Müşteri', exact=True).select_option(customer['id'])
    dialog.get_by_label('Ürün', exact=True).select_option(tiny['id'])
    expect(memory).to_contain_text('yuvarlanmış sıfır otomatik uygulanamaz')
    expect(memory.get_by_role('button', name='İskonto sonrası son fiyatı kullan', exact=True)).to_be_disabled()
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()

    # A fully returned source is excluded from prices, but still repeats original quantities.
    post(f'/sales/{source["id"]}/returns', {'operationDate': today, 'reason': 'Kalan iade', 'lines':[{'saleLineId':source['lines'][0]['id'],'quantity':1}]})
    post('/sales', {'customerId':other['id'],'operationDate':today,'lines':[{'productId':product['id'],'quantity':9,'unitPrice':150,'taxRate':10,'priceMode':'TaxExclusive'}]})
    repeat(source)
    expect(dialog.get_by_label('Miktar', exact=True)).to_have_value(re.compile(r'^2(?:[.,]0+)?$'))
    expect(memory).to_contain_text('önceki satış fiyatı bulunamadı')
    expect(dialog.locator('.draft-review')).to_contain_text('güncel stok 1')
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('Güncel stok')
    assert not posts and stock()['stockQuantity'] == 1
    close()
    current = stock()
    send('PUT', f'/products/{product["id"]}/status', {'isActive':False,'version':current['version'],'reason':'Arşiv testi'})
    repeat(source)
    expect(dialog.locator('.draft-review')).to_contain_text('arşivde veya bulunamadı')
    close()
    general = post('/sales', {'useGeneralCustomer':True,'operationDate':today,'reference':'PRIVATE GENERAL','immediatePayment':{'accountId':cash,'method':'Cash'},
        'lines':[{'productId':service['id'],'quantity':2,'unitPrice':50,'taxRate':20,'priceMode':'TaxInclusive'}]})
    repeat(general)
    expect(dialog.get_by_label('Müşteri', exact=True)).to_have_value('general')
    expect(dialog.get_by_label('Satış şekli', exact=True)).to_have_value('Immediate')
    expect(dialog.get_by_label('Tahsilat hesabı', exact=True)).to_have_value('')
    expect(dialog.get_by_label('Ödemeyi böl (karma ödeme)', exact=True)).not_to_be_checked()
    expect(memory).to_have_count(0)
    close()
    before = len(page.evaluate('(key) => JSON.parse(localStorage.getItem(key)).drafts', slot))
    detail(general)
    page.evaluate('''() => {window.__repeatSet=Storage.prototype.setItem;Storage.prototype.setItem=function(k,v){
        if(k.startsWith('islek.sale-drafts.v1.')&&!k.endsWith('.current'))throw new DOMException('full','QuotaExceededError');return window.__repeatSet.call(this,k,v);};}''')
    dialog.get_by_role('button', name='Bu satıştan yeni sepet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('Taslak kaydedilemedi')
    assert len(page.evaluate('(key) => JSON.parse(localStorage.getItem(key)).drafts', slot)) == before
    page.evaluate('() => { Storage.prototype.setItem=window.__repeatSet; }')
    close()
    pending_slot = f'islek.pendingSale.{user}.{tenant}'
    pending = {'key':str(uuid.uuid4()), 'payload':{'customerId':customer['id'],'operationDate':today,
        'lines':[{'productId':service['id'],'quantity':1,'unitPrice':50,'taxRate':20,'priceMode':'TaxInclusive'}]}}
    page.evaluate('args => sessionStorage.setItem(args.slot, JSON.stringify(args.pending))', {'slot':pending_slot,'pending':pending})
    detail(general)
    dialog.get_by_role('button', name='Bu satıştan yeni sepet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('bekleyen satışın sonucunu kontrol edin')
    assert len(page.evaluate('(key) => JSON.parse(localStorage.getItem(key)).drafts', slot)) == before
    page.evaluate('key => sessionStorage.removeItem(key)', pending_slot)
    close()
    # Twenty-cart limit is enforced before replacing the existing cart or opening a new one.
    seeded = page.evaluate('''async args => {const {DraftStore}=await import('/assets/sale-drafts.js');const store=new DraftStore(args.user,args.tenant);
        const content=store.list()[0].content, ids=[];while(store.list().length<20){const id=crypto.randomUUID();await store.save({id,title:'Sınır taslağı',status:'Held',content},0);ids.push(id);}return ids;}''', {'user':user,'tenant':tenant})
    detail(general)
    dialog.get_by_role('button', name='Bu satıştan yeni sepet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('Yeni sepet için önce Sepetler')
    close()
    page.evaluate('''async args => {const {DraftStore}=await import('/assets/sale-drafts.js');const store=new DraftStore(args.user,args.tenant);
        for(const id of args.ids){const d=store.get(id);if(d)await store.remove(id,d.revision);}}''', {'user':user,'tenant':tenant,'ids':seeded})
    assert not posts
    page.remove_listener('request', track)
    page.get_by_role('button', name='Ürünler', exact=True).click()
