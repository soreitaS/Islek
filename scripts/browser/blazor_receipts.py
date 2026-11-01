"""Goods receipt creation, exact replay, current catalogs, stock and supplier settlements."""
import re
import uuid
from playwright.sync_api import expect


def run_focused(browser, base, artifacts):
    from blazor_settlement import run_focused as setup
    setup(browser, base, artifacts, workflow=run)


def run(page, base, original_tenant, artifacts):
    token = page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
    created = page.request.post(base+'/api/v1/tenants', data={'name':'Mal Girişi Test İşletmesi'}, headers={'X-CSRF-TOKEN':token})
    assert created.ok, created.text()
    tenant = created.json()['tenantId']
    root = base+f'/api/v1/tenants/{tenant}'
    user = page.request.get(base+'/api/v1/auth/me').json()['userId']
    slot = f'islek.pendingReceipt.{user}.{tenant}'
    today = page.request.get(root+'/sales/receivables').json()['today']
    dialog = page.get_by_role('dialog')
    posts = []
    def track(request):
        if request.method=='POST' and request.url==root+'/goods-receipts':
            posts.append((request.headers.get('idempotency-key'),request.post_data_json))
    page.on('request', track)
    def send(method, path, body):
        csrf = page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
        response = page.request.fetch(root+path, method=method, data=body, headers={'X-CSRF-TOKEN':csrf,'Idempotency-Key':str(uuid.uuid4())})
        assert response.ok, response.text()
        return response.json()
    def post(path, body):
        return send('POST',path,body)
    def get(path):
        response=page.request.get(root+path)
        assert response.ok, response.text()
        return response.json()
    def click(name):
        dialog.get_by_role('button', name=name, exact=True).click()
    def close():
        click('Pencereyi kapat')
    def choose_business(name):
        page.get_by_role('button', name='İşletmelerim', exact=True).click()
        page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*'+re.escape(name))).click()
        page.get_by_role('button', name='Mal girişleri', exact=True).click()
        expect(page.get_by_role('heading', name='Mal girişleri', exact=True)).to_be_visible()
        assert '/receipts' in page.url
    choose_business('Mal Girişi Test İşletmesi')
    expect(page.get_by_role('heading', name='Mal girişi bulunamadı.', exact=True)).to_be_visible()
    page.get_by_role('button', name='Mal girişi', exact=True).click()
    expect(dialog.get_by_text('Mal girişi için tedarikçi türünde cari', exact=False)).to_be_visible()
    click('Tamam')
    # The usable cards are beyond the first hundred; services/customers must not be offered.
    for index in range(100):
        post('/parties', {'code':f'A-{index:03}','name':f'Müşteri {index}','isCustomer':True,'isSupplier':False})
        post('/products', {'sku':f'A-{index:03}','name':f'Hizmet {index}','kind':'Service','unitPrice':900,'taxRate':20,'priceMode':'TaxInclusive'})
    supplier=post('/parties', {'code':'Z-SUP','name':'İĞDIR <img src=x onerror=alert(1)> Tedarikçi','isCustomer':False,'isSupplier':True})
    product=post('/products', {'sku':'Z-STOCK','name':'<svg onload=alert(1)> Alınan ürün','kind':'Stock','unitPrice':999,'taxRate':20,'priceMode':'TaxInclusive'})
    other=post('/products', {'sku':'Z-OTHER','name':'İkinci stok ürünü','kind':'Stock','unitPrice':888,'taxRate':10,'priceMode':'TaxInclusive'})
    archived=post('/products', {'sku':'Z-ARCHIVE','name':'Arşiv ürün','kind':'Stock','unitPrice':1,'taxRate':0,'priceMode':'TaxExclusive'})
    send('PUT',f'/products/{archived["id"]}/status', {'isActive':False,'version':archived['version'],'reason':'Test'})
    def stock(p):
        return get(f'/products/{p["id"]}')['stockQuantity']
    def open_form():
        page.get_by_role('button', name='Mal girişi', exact=True).click()
        dialog.get_by_label('Tedarikçi', exact=True).select_option(supplier['id'])
    def line(index):
        return dialog.locator('fieldset.receipt-line').nth(index)
    def fill(index, p, qty, price, tax, mode='TaxExclusive'):
        row=line(index)
        row.get_by_label('Ürün', exact=True).select_option(p['id'])
        row.get_by_label('Miktar', exact=True).fill(str(qty))
        row.get_by_label('Birim alış fiyatı (₺)', exact=True).fill(str(price))
        row.get_by_label('KDV (%)', exact=True).fill(str(tax))
        row.get_by_label('Alış fiyatı', exact=True).select_option(mode)
        dialog.get_by_label('Belge / irsaliye no (isteğe bağlı)', exact=True).focus()
    def detail(receipt):
        page.get_by_role('button', name='Yenile', exact=True).click()
        page.get_by_role('button', name=receipt['number']+' ayrıntıları', exact=True).click()
        expect(dialog.get_by_role('heading', name=receipt['number'], exact=True)).to_be_visible()
        expect(dialog.get_by_role('heading', name='Tedarikçi ödeme geçmişi', exact=True)).to_be_visible()
    open_form()
    expect(dialog.get_by_label('Tedarikçi', exact=True).locator('option')).to_have_count(2)
    expect(line(0).get_by_label('Ürün', exact=True).locator('option')).to_have_count(3)
    line(0).get_by_label('Ürün', exact=True).select_option(product['id'])
    expect(line(0).get_by_label('Birim alış fiyatı (₺)', exact=True)).to_have_value('')
    expect(line(0).get_by_label('Alış fiyatı', exact=True)).to_have_value('TaxExclusive')
    fill(0,product,'12,',100,20)
    click('Mal girişini kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('Geçerli bir sayı')
    fill(0,product,1000001,100,20)
    click('Mal girişini kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('Pozitif miktar')
    fill(0,product,2.5,100,101)
    click('Mal girişini kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('KDV')
    fill(0,product,'2,5','100,00',20)
    click('Satır ekle')
    fill(1,product,'1,25',120,20,'TaxInclusive')
    click('Satır ekle')
    fill(2,other,1,'0,06',10)
    click('Satır ekle')
    line(3).get_by_role('button', name='Satırı kaldır', exact=True).click()
    expect(dialog.locator('.receipt-preview')).to_contain_text('₺450,07')
    assert not posts and stock(product)==0 and stock(other)==0
    dialog.get_by_label('Belge / irsaliye no (isteğe bağlı)', exact=True).fill('<img src=x onerror=alert(1)> TEST-IRSALIYE')
    page.screenshot(path=str(artifacts/'blazor-receipt-form-desktop.png'), animations='disabled')
    page.set_viewport_size({'width':390,'height':844})
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts/'blazor-receipt-form-phone.png'), animations='disabled')
    page.set_viewport_size({'width':1440,'height':1000})
    def lost(route):
        response=route.fetch();assert response.ok,response.text();route.abort('failed')
    page.route('**/goods-receipts',lost,times=1)
    click('Mal girişini kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
    source=get('/goods-receipts')[0]
    assert source['totalAmount']==450.07 and source['netAmount']==375.06 and source['taxAmount']==75.01
    assert stock(product)==3.75 and stock(other)==1
    assert get('/goods-receipts/supplier-balances')[0]['payable']==450.07
    assert get(f'/products/{product["id"]}')['unitPrice']==999
    first=posts[-1]
    current=get(f'/products/{product["id"]}')
    send('PUT',f'/products/{product["id"]}/status',{'isActive':False,'version':current['version'],'reason':'Yanıt kaybından sonra arşiv'})
    close()
    page.reload()
    page.get_by_role('main').get_by_role('link',name='İşletmelerim',exact=True).click()
    page.get_by_role('button',name=re.compile(r'İşletmeyi aç\s*:\s*Mal Girişi Test İşletmesi')).click()
    page.get_by_role('button',name='Mal girişleri',exact=True).click()
    page.get_by_role('button',name='Mal girişi sonucunu kontrol et',exact=True).click()
    expect(dialog.get_by_text('Z-STOCK',exact=False).first).to_be_visible()
    click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('heading',name=source['number'],exact=True)).to_be_visible()
    expect(dialog.get_by_role('heading',name='Tedarikçi ödeme geçmişi',exact=True)).to_be_visible()
    assert posts[-1]==first and len(get('/goods-receipts'))==1 and stock(product)==3.75
    assert page.evaluate('key=>sessionStorage.getItem(key)',slot) is None
    expect(dialog.locator('img,svg[onload]')).to_have_count(0)
    close()
    page.get_by_label('Mal girişleri içinde ara',exact=True).fill('igdir')
    expect(page.locator('tbody tr')).to_have_count(1)
    page.get_by_label('Mal girişleri içinde ara',exact=True).fill('')
    current=get(f'/products/{product["id"]}')
    send('PUT',f'/products/{product["id"]}/status',{'isActive':True,'version':current['version'],'reason':'Yeniden etkinleştir'})
    open_form()
    fill(0,product,1,10,0)
    before=len(posts)
    page.evaluate('''()=>{window.__receiptSet=Storage.prototype.setItem;Storage.prototype.setItem=function(k,v){if(k.startsWith('islek.pendingReceipt.'))throw new DOMException('blocked','QuotaExceededError');return window.__receiptSet.call(this,k,v);};}''')
    click('Mal girişini kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('tarayıcı oturum depolaması gerekli')
    assert len(posts)==before and stock(product)==3.75
    page.evaluate('()=>{Storage.prototype.setItem=window.__receiptSet;}')
    current=get(f'/products/{product["id"]}')
    send('PUT',f'/products/{product["id"]}/status',{'isActive':False,'version':current['version'],'reason':'Form açıldıktan sonra arşiv'})
    click('Mal girişini kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('aktif bir stok ürünü')
    assert page.evaluate('key=>sessionStorage.getItem(key)',slot) is None
    click('Güncel mal girişi bilgilerini yükle')
    expect(line(0).get_by_label('Birim alış fiyatı (₺)',exact=True)).to_have_value('10')
    line(0).get_by_label('Ürün',exact=True).select_option(other['id'])
    click('Mal girişini kaydet')
    expect(dialog.get_by_role('heading',name=re.compile(r'MG-'))).to_be_visible()
    assert get('/goods-receipts')[0]['totalAmount']==11 and stock(other)==2
    close()
    open_form()
    fill(0,other,2,0,10)
    click('Mal girişini kaydet')
    expect(dialog.get_by_role('heading',name=re.compile(r'MG-'))).to_be_visible()
    assert get('/goods-receipts')[0]['totalAmount']==0 and stock(other)==4
    close()
    # Legacy payloads have no UI labels but retain their exact key/body on replay.
    legacy={'key':str(uuid.uuid4()),'payload':{'supplierId':supplier['id'],'operationDate':today,'reference':'Eski UI kaydı','lines':[{'productId':other['id'],'quantity':1,'unitPrice':5,'taxRate':0,'priceMode':'TaxExclusive'}]}}
    page.evaluate('args=>sessionStorage.setItem(args.slot,JSON.stringify(args.value))',{'slot':slot,'value':legacy})
    page.get_by_role('button',name='Yenile',exact=True).click()
    page.get_by_role('button',name='Mal girişi sonucunu kontrol et',exact=True).click()
    click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('heading',name=re.compile(r'MG-'))).to_be_visible()
    assert posts[-1]==(legacy['key'],legacy['payload']) and stock(other)==5
    close()
    # Existing post-receipt documents appear read-only until their forms are migrated.
    cash=post('/financial-accounts',{'code':'RECEIPT-CASH','name':'Mal giriş kasası','kind':'Cash','openingDate':'2000-01-01','openingBalance':1000})['account']['id']
    payment=post(f'/goods-receipts/{source["id"]}/payments',{'amount':450.07,'method':'Cash','accountId':cash,'operationDate':today,'reference':'Ödeme geçmişi'})
    returned=post(f'/goods-receipts/{source["id"]}/returns',{'operationDate':today,'reason':'Alış iadesi geçmişi','lines':[{'receiptLineId':source['lines'][0]['id'],'quantity':1}]})
    refund=post(f'/goods-receipts/{source["id"]}/refunds',{'amount':50,'method':'Cash','accountId':cash,'operationDate':today,'reference':'Para iadesi geçmişi'})
    page.route(f'**/goods-receipts/{source["id"]}/payments',lambda route:route.fulfill(status=503),times=1)
    page.get_by_role('button',name=source['number']+' ayrıntıları',exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('İşlem tamamlanamadı')
    click('Yeniden dene')
    expect(dialog.get_by_text(payment['number'],exact=False)).to_be_visible()
    expect(dialog.get_by_text(returned['number'],exact=False)).to_be_visible()
    expect(dialog.get_by_text(refund['number'],exact=False)).to_be_visible()
    expect(dialog.get_by_text('₺70,00',exact=True)).to_be_visible()
    assert stock(product)==2.75
    page.screenshot(path=str(artifacts/'blazor-receipt-detail-desktop.png'),animations='disabled')
    close()
    page.route('**/goods-receipts?limit=100',lambda route:route.fulfill(status=503),times=1)
    page.get_by_role('button',name='Yenile',exact=True).click()
    expect(page.get_by_role('alert')).to_contain_text('İşlem tamamlanamadı')
    expect(page.locator('tbody tr')).to_have_count(0)
    page.get_by_role('button',name='Yenile',exact=True).click()
    expect(page.locator('tbody tr')).to_have_count(4)
    # Corrupt pending commands cannot silently turn a missing price into a free receipt.
    bad={'key':str(uuid.uuid4()),'payload':{'supplierId':supplier['id'],'operationDate':today,'lines':[{'productId':other['id'],'quantity':1,'taxRate':0,'priceMode':'TaxExclusive'}]}}
    page.evaluate('args=>sessionStorage.setItem(args.slot,JSON.stringify(args.value))',{'slot':slot,'value':bad})
    count_before=len(posts)
    page.get_by_role('button',name='Mal girişi',exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('Bekleyen mal girişi okunamadı')
    expect(dialog.get_by_label('Tedarikçi',exact=True)).to_have_count(0)
    assert len(posts)==count_before and page.evaluate('key=>sessionStorage.getItem(key)',slot) is not None
    page.evaluate('key=>sessionStorage.removeItem(key)',slot)
    close()
    page.evaluate('href=>{const a=document.createElement("a");a.href=href;document.body.append(a);a.click();a.remove();}',base+f'/receipts?id={source["id"]}')
    expect(dialog.get_by_role('heading',name=source['number'],exact=True)).to_be_visible()
    close()
    # Closing while the paged catalog loads cannot reopen a form in another tenant.
    page.evaluate('''tenant=>{window.__receiptFetch=window.fetch;window.fetch=async(...args)=>{const response=await window.__receiptFetch(...args);
        if(String(args[0]?.url||args[0]).includes('/tenants/'+tenant+'/products?'))await new Promise(resolve=>window.__releaseReceipt=resolve);return response;};}''',tenant)
    page.get_by_role('button',name='Mal girişi',exact=True).click()
    page.wait_for_function('()=>typeof window.__releaseReceipt==="function"')
    close()
    assert page.request.get(base+f'/api/v1/tenants/{original_tenant}/goods-receipts/{source["id"]}').status==404
    choose_business('Blazor Birinci İşletme')
    page.evaluate('()=>{window.__releaseReceipt();window.fetch=window.__receiptFetch;}')
    page.wait_for_timeout(150)
    expect(dialog).to_have_count(0)
    page.get_by_label('Mal girişleri içinde ara',exact=True).fill('Z-SUP')
    expect(page.get_by_text('İĞDIR <img src=x onerror=alert(1)> Tedarikçi',exact=True)).to_have_count(0)
    page.remove_listener('request',track)
    page.get_by_role('button',name='Ürünler',exact=True).click()
