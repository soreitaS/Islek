"""Incoming supplier refunds: account credits, due balance, replay and concurrent writes."""
from datetime import date, timedelta
import re
import uuid
from playwright.sync_api import expect


def run_focused(browser, base, artifacts):
    from blazor_settlement import run_focused as setup
    setup(browser, base, artifacts, workflow=run)


def run(page, base, original_tenant, artifacts):
    csrf = page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
    created = page.request.post(base+'/api/v1/tenants', data={'name':'Gelen İade Test İşletmesi'}, headers={'X-CSRF-TOKEN':csrf})
    assert created.ok, created.text()
    tenant = created.json()['tenantId']; root = base+f'/api/v1/tenants/{tenant}'
    user = page.request.get(base+'/api/v1/auth/me').json()['userId']
    slot = f'islek.pendingSupplierRefund.{user}.{tenant}'
    today = page.request.get(root+'/sales/receivables').json()['today']
    old = (date.fromisoformat(today)-timedelta(days=5)).isoformat()
    tomorrow = (date.fromisoformat(today)+timedelta(days=1)).isoformat()
    dialog = page.get_by_role('dialog'); sent = []
    def track(request):
        if request.method == 'POST' and re.search('/goods-receipts/[^/]+/refunds$', request.url):
            sent.append((request.url, request.headers.get('idempotency-key'), request.post_data_json))
    page.on('request', track)
    def post(path, body):
        token = page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
        response = page.request.post(root+path, data=body, headers={'X-CSRF-TOKEN':token,'Idempotency-Key':str(uuid.uuid4())})
        assert response.ok, response.text(); return response.json()
    def get(path):
        response = page.request.get(root+path); assert response.ok, response.text(); return response.json()
    def account(code, kind, opening='2000-01-01', balance=0):
        return post('/financial-accounts', {'code':code,'name':code,'kind':kind,'openingDate':opening,'openingBalance':balance})['account']['id']
    supplier = post('/parties', {'code':'REF-SUP','name':'<img src=x onerror=alert(1)> Gelen İade','isCustomer':False,'isSupplier':True})
    product = post('/products', {'sku':'REF-STOCK','name':'Gelen İade Stok','kind':'Stock','unitPrice':30,'taxRate':0,'priceMode':'TaxExclusive'})
    funding = account('A-FUND','Bank',balance=1000)
    def receipt():
        return post('/goods-receipts', {'supplierId':supplier['id'],'operationDate':old,'lines':[{'productId':product['id'],'quantity':10,'unitPrice':10,'taxRate':0,'priceMode':'TaxExclusive'}]})
    def pay(r, amount=100, day=today):
        return post(f'/goods-receipts/{r["id"]}/payments', {'amount':amount,'method':'Bank','accountId':funding,'operationDate':day})
    def returned(r, quantity=10, day=today):
        return post(f'/goods-receipts/{r["id"]}/returns', {'operationDate':day,'reason':'Ürün geri verildi','lines':[{'receiptLineId':r['lines'][0]['id'],'quantity':quantity}]})
    def refund(r, amount, day=today):
        return post(f'/goods-receipts/{r["id"]}/refunds', {'amount':amount,'method':'Bank','accountId':funding,'operationDate':day})
    def state(r): return get(f'/goods-receipts/{r["id"]}')
    def refunds(r): return get(f'/goods-receipts/{r["id"]}/refunds')['refunds']
    def stock(): return get(f'/products/{product["id"]}')['stockQuantity']
    def balance(a): return get(f'/financial-accounts/{a}')['account']['balance']
    def click(name): dialog.get_by_role('button',name=name,exact=True).click()
    def close(): click('Pencereyi kapat')
    def detail(r):
        page.get_by_role('button',name='Yenile',exact=True).click()
        page.get_by_role('button',name=r['number']+' ayrıntıları',exact=True).click()
        expect(dialog.get_by_role('heading',name='Tedarikçiden para iadesi geçmişi',exact=True)).to_be_visible()
    def choose_business(name):
        page.get_by_role('button',name='İşletmelerim',exact=True).click()
        page.get_by_role('button',name=re.compile(r'İşletmeyi aç\s*:\s*'+re.escape(name))).click()
        page.get_by_role('button',name='Mal girişleri',exact=True).click()
    def fill(amount, method='Cash', account_id=None):
        dialog.get_by_label('Gelen tutar (₺)',exact=True).fill(str(amount))
        dialog.get_by_label('İade yöntemi',exact=True).select_option(method)
        if account_id: dialog.get_by_label('Hesap',exact=True).select_option(account_id)
        dialog.get_by_label('Açıklama / referans (isteğe bağlı)',exact=True).focus()
    def lost(r):
        def handle(route):
            response=route.fetch(); assert response.ok,response.text(); route.abort('failed')
        page.route(f'**/goods-receipts/{r["id"]}/refunds',handle,times=1)
    source=receipt(); unpaid=receipt(); pay(source); returned(source)
    choose_business('Gelen İade Test İşletmesi')
    detail(unpaid)
    expect(dialog.get_by_role('button',name='Tedarikçiden para iadesi',exact=True)).to_have_count(0)
    close(); detail(source); click('Tedarikçiden para iadesi')
    expect(dialog.get_by_text('Bu yönteme uygun hesap yok.',exact=False)).to_be_visible()
    expect(dialog.get_by_role('button',name='Gelen iadeyi kaydet',exact=True)).to_be_disabled()
    close()
    for index in range(100): account(f'B-POS-{index:03}','Pos')
    cash=account('Z-CASH','Cash'); bank=account('Z-BANK','Bank'); future=account('Z-FUTURE','Bank',tomorrow)
    page.route('**/sales/available-accounts?*',lambda route:route.fulfill(status=503),times=1)
    click('Tedarikçiden para iadesi')
    expect(dialog.get_by_role('alert')).to_contain_text('İşlem tamamlanamadı')
    click('Güncel iade bilgilerini yükle')
    expect(dialog.get_by_label('İade yöntemi',exact=True).locator('option')).to_have_count(2)
    fill(101,account_id=cash); click('Gelen iadeyi kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('geri alınacak tutarı aşmayan')
    fill('12,',account_id=cash); click('Gelen iadeyi kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('Geçerli bir sayı')
    fill(0,account_id=cash); click('Gelen iadeyi kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('pozitif')
    fill(30,'Bank',future)
    expect(dialog.get_by_label('Paranın geldiği tarih',exact=True)).to_have_attribute('min',tomorrow)
    click('Gelen iadeyi kaydet'); assert not sent
    fill(30,account_id=cash)
    dialog.get_by_label('Paranın geldiği tarih',exact=True).fill(old)
    click('Gelen iadeyi kaydet'); assert not sent
    dialog.get_by_label('Paranın geldiği tarih',exact=True).fill(today)
    dialog.get_by_label('Açıklama / referans (isteğe bağlı)',exact=True).fill('<svg onload=alert(1)> Nakit iade')
    page.screenshot(path=str(artifacts/'blazor-supplier-refund-desktop.png'),animations='disabled')
    page.set_viewport_size({'width':390,'height':844})
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts/'blazor-supplier-refund-phone.png'),animations='disabled')
    page.set_viewport_size({'width':1440,'height':1000})
    before_stock=stock(); lost(source); click('Gelen iadeyi kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
    first=sent[-1]; assert len(refunds(source))==1 and state(source)['refundDueAmount']==70 and balance(cash)==30
    close(); expect(dialog.get_by_role('heading',name=source['number'],exact=True)).to_be_visible(); close()
    page.reload(); page.get_by_role('main').get_by_role('link',name='İşletmelerim',exact=True).click()
    page.get_by_role('button',name=re.compile(r'İşletmeyi aç\s*:\s*Gelen İade Test İşletmesi')).click()
    page.get_by_role('button',name='Mal girişleri',exact=True).click()
    page.get_by_role('button',name='Para iadesi için mal girişini aç',exact=True).click()
    click('Tedarikçiden para iadesi sonucunu kontrol et'); click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('heading',name='Tedarikçiden para iadesi geçmişi',exact=True)).to_be_visible()
    assert sent[-1]==first and balance(cash)==30 and stock()==before_stock
    expect(dialog.locator('img,svg[onload]')).to_have_count(0)
    expect(dialog.locator('.refund-history')).to_contain_text('Kaydeden:')
    click('Tedarikçiden para iadesi'); fill(70,'Bank',bank); lost(source); click('Gelen iadeyi kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
    final=sent[-1]; close(); click('Tedarikçiden para iadesi sonucunu kontrol et'); click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('heading',name=source['number'],exact=True)).to_be_visible()
    assert sent[-1]==final and len(refunds(source))==2 and state(source)['refundDueAmount']==0 and balance(bank)==70
    expect(dialog.get_by_role('button',name='Tedarikçiden para iadesi',exact=True)).to_have_count(0)
    assert stock()==before_stock; close()
    # Concurrent refund consumes the due amount after the form was loaded.
    other=receipt(); pay(other); returned(other)
    detail(other); click('Tedarikçiden para iadesi'); fill(20,account_id=cash)
    count=len(sent)
    page.evaluate('''()=>{window.__refundSet=Storage.prototype.setItem;Storage.prototype.setItem=function(k,v){if(k.startsWith('islek.pendingSupplierRefund.'))throw new DOMException('blocked','QuotaExceededError');return window.__refundSet.call(this,k,v);};}''')
    click('Gelen iadeyi kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('tarayıcı oturum depolaması gerekli')
    assert len(sent)==count and state(other)['refundedAmount']==0
    page.evaluate('()=>Storage.prototype.setItem=window.__refundSet')
    refund(other,95); click('Gelen iadeyi kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('geri alınacak tutarını aşıyor')
    assert page.evaluate('key=>sessionStorage.getItem(key)',slot) is None
    click('Güncel iade bilgilerini yükle')
    expect(dialog.get_by_label('Gelen tutar (₺)',exact=True)).to_have_value(re.compile(r'^5(?:[.,]0+)?$'))
    dialog.get_by_label('Hesap',exact=True).select_option(cash); click('Gelen iadeyi kaydet')
    expect(dialog.get_by_role('heading',name=other['number'],exact=True)).to_be_visible()
    assert balance(cash)==35 and state(other)['refundDueAmount']==0; close()
    # A later product return raises the source date while the form is open.
    target=receipt(); pay(target); returned(target,5)
    detail(target); click('Tedarikçiden para iadesi'); fill(10,account_id=cash)
    returned(target,5,tomorrow); click('Gelen iadeyi kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('kaynak tedarikçi ödemesi/ürün iadesi tarihlerinden önce')
    assert page.evaluate('key=>sessionStorage.getItem(key)',slot) is None and not refunds(target)
    click('Güncel iade bilgilerini yükle')
    expect(dialog.get_by_label('Paranın geldiği tarih',exact=True)).to_have_value(tomorrow)
    close(); expect(dialog.get_by_role('heading',name=target['number'],exact=True)).to_be_visible(); close()
    # Shared legacy command lacks display metadata; another receipt must not change its source.
    legacy={'key':str(uuid.uuid4()),'receiptId':target['id'],'payload':{'amount':10,'method':'Bank','accountId':bank,'operationDate':tomorrow,'reference':'Eski UI iadesi'}}
    page.evaluate('args=>sessionStorage.setItem(args.slot,JSON.stringify(args.value))',{'slot':slot,'value':legacy})
    detail(source); click('Tedarikçiden para iadesi sonucunu kontrol et'); click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('heading',name=target['number'],exact=True)).to_be_visible()
    assert sent[-1]==(root+f'/goods-receipts/{target["id"]}/refunds',legacy['key'],legacy['payload'])
    assert balance(bank)==80 and state(target)['refundDueAmount']==90; close()
    legacy['payload']['amount']=11
    page.evaluate('args=>sessionStorage.setItem(args.slot,JSON.stringify(args.value))',{'slot':slot,'value':legacy})
    detail(target); click('Tedarikçiden para iadesi sonucunu kontrol et'); click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('alert')).to_contain_text('işlem anahtarı farklı')
    assert page.evaluate('key=>sessionStorage.getItem(key)',slot) is not None and len(refunds(target))==1
    page.evaluate('key=>sessionStorage.removeItem(key)',slot); close()
    expect(dialog.get_by_role('heading',name=target['number'],exact=True)).to_be_visible(); close()
    missing={'key':str(uuid.uuid4()),'receiptId':target['id'],'payload':{'amount':1,'method':'Cash','operationDate':tomorrow}}
    page.evaluate('args=>sessionStorage.setItem(args.slot,JSON.stringify(args.value))',{'slot':slot,'value':missing})
    detail(target); click('Tedarikçiden para iadesi sonucunu kontrol et'); click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('alert')).to_contain_text('Bir hesap seçin')
    assert page.evaluate('key=>sessionStorage.getItem(key)',slot) is None
    click('Güncel iade bilgilerini yükle'); expect(dialog.get_by_label('Hesap',exact=True)).to_have_value('')
    close(); expect(dialog.get_by_role('heading',name=target['number'],exact=True)).to_be_visible(); close()
    page.evaluate('key=>sessionStorage.setItem(key,"{broken")',slot)
    page.get_by_role('button',name=target['number']+' ayrıntıları',exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('Bekleyen tedarikçiden para iadesi okunamadı')
    assert page.evaluate('key=>sessionStorage.getItem(key)',slot)=='{broken'
    page.evaluate('key=>sessionStorage.removeItem(key)',slot); click('Yeniden dene')
    expect(dialog.get_by_role('heading',name=target['number'],exact=True)).to_be_visible()
    # The canceled response cannot reopen the refund screen in another business.
    page.evaluate('''id=>{window.__refundFetch=window.fetch;window.__holdRefund=true;window.fetch=async(...args)=>{const response=await window.__refundFetch(...args);if(window.__holdRefund&&String(args[0]?.url||args[0]).includes('/goods-receipts/'+id+'/refunds')){window.__holdRefund=false;await new Promise(resolve=>window.__releaseRefund=resolve);}return response;};}''',target['id'])
    click('Tedarikçiden para iadesi'); page.wait_for_function('()=>typeof window.__releaseRefund==="function"')
    close(); expect(dialog.get_by_role('heading',name=target['number'],exact=True)).to_be_visible(); close()
    choose_business('Blazor Birinci İşletme')
    page.evaluate('()=>{window.__releaseRefund();window.fetch=window.__refundFetch;}')
    page.wait_for_timeout(150); expect(dialog).to_have_count(0)
    assert page.request.get(base+f'/api/v1/tenants/{original_tenant}/goods-receipts/{target["id"]}/refunds').status==404
    page.remove_listener('request',track)
    page.get_by_role('button',name='Ürünler',exact=True).click()
