"""Supplier payments: real account debits, debt, replay and competing payments."""
from datetime import date, timedelta
import re
import uuid
from playwright.sync_api import expect


def run_focused(browser, base, artifacts):
    from blazor_settlement import run_focused as setup
    setup(browser, base, artifacts, workflow=run)


def run(page, base, original_tenant, artifacts):
    csrf=page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
    created=page.request.post(base+'/api/v1/tenants',data={'name':'Tedarikçi Ödeme Test İşletmesi'},headers={'X-CSRF-TOKEN':csrf})
    assert created.ok,created.text()
    tenant=created.json()['tenantId'];root=base+f'/api/v1/tenants/{tenant}'
    user=page.request.get(base+'/api/v1/auth/me').json()['userId']
    slot=f'islek.pendingSupplierPayment.{user}.{tenant}'
    today=page.request.get(root+'/sales/receivables').json()['today']
    receipt_date=(date.fromisoformat(today)-timedelta(days=5)).isoformat()
    tomorrow=(date.fromisoformat(today)+timedelta(days=1)).isoformat()
    dialog=page.get_by_role('dialog');sent=[]
    def track(request):
        if request.method=='POST' and re.search('/goods-receipts/[^/]+/payments$',request.url):
            sent.append((request.url,request.headers.get('idempotency-key'),request.post_data_json))
    page.on('request',track)
    def send(method,path,body,key=None):
        token=page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
        response=page.request.fetch(root+path,method=method,data=body,headers={'X-CSRF-TOKEN':token,'Idempotency-Key':key or str(uuid.uuid4())})
        assert response.ok,response.text();return response.json()
    def post(path,body):return send('POST',path,body)
    def get(path):
        response=page.request.get(root+path);assert response.ok,response.text();return response.json()
    supplier=post('/parties',{'code':'PAY-SUP','name':'<img src=x onerror=alert(1)> Ödeme Tedarikçisi','isCustomer':False,'isSupplier':True})
    product=post('/products',{'sku':'PAY-STOCK','name':'Ödeme Stok Ürünü','kind':'Stock','unitPrice':30,'taxRate':0,'priceMode':'TaxExclusive'})
    def receipt():return post('/goods-receipts',{'supplierId':supplier['id'],'operationDate':receipt_date,'lines':[{'productId':product['id'],'quantity':10,'unitPrice':10,'taxRate':0,'priceMode':'TaxExclusive'}]})
    source=receipt();other=receipt()
    def state(r):return get(f'/goods-receipts/{r["id"]}')
    def payments(r):return get(f'/goods-receipts/{r["id"]}/payments')['payments']
    def stock():return get(f'/products/{product["id"]}')['stockQuantity']
    def choose_business(name):
        page.get_by_role('button',name='İşletmelerim',exact=True).click()
        page.get_by_role('button',name=re.compile(r'İşletmeyi aç\s*:\s*'+re.escape(name))).click()
        page.get_by_role('button',name='Mal girişleri',exact=True).click()
    def click(name):dialog.get_by_role('button',name=name,exact=True).click()
    def close():click('Pencereyi kapat')
    def detail(r):
        page.get_by_role('button',name='Yenile',exact=True).click()
        page.get_by_role('button',name=r['number']+' ayrıntıları',exact=True).click()
        expect(dialog.get_by_role('heading',name='Tedarikçi ödeme geçmişi',exact=True)).to_be_visible()
    def fill(amount,method='Cash',account=None):
        dialog.get_by_label('Ödeme tutarı (₺)',exact=True).fill(str(amount))
        dialog.get_by_label('Ödeme yöntemi',exact=True).select_option(method)
        if account:dialog.get_by_label('Ödeme hesabı',exact=True).select_option(account)
        dialog.get_by_label('Açıklama / referans (isteğe bağlı)',exact=True).focus()
    def lost(r):
        def handle(route):
            response=route.fetch();assert response.ok,response.text();route.abort('failed')
        page.route(f'**/goods-receipts/{r["id"]}/payments',handle,times=1)
    choose_business('Tedarikçi Ödeme Test İşletmesi')
    detail(source);click('Ödeme yap')
    expect(dialog.get_by_text('Bu yönteme uygun hesap yok.',exact=False)).to_be_visible()
    expect(dialog.get_by_role('button',name='Ödemeyi kaydet',exact=True)).to_be_disabled()
    close()
    # Relevant cash/bank accounts are beyond a full page of ineligible POS accounts.
    for index in range(100):
        post('/financial-accounts',{'code':f'A-POS-{index:03}','name':f'POS {index}','kind':'Pos','openingDate':'2000-01-01','openingBalance':0})
    def account(code,kind,balance=0,opening='2000-01-01'):
        return post('/financial-accounts',{'code':code,'name':code,'kind':kind,'openingDate':opening,'openingBalance':balance})['account']['id']
    cash=account('Z-CASH','Cash',1000);empty=account('Z-EMPTY','Cash');bank=account('Z-BANK','Bank',500);future=account('Z-FUTURE','Bank',500,tomorrow)
    page.route('**/sales/available-accounts?*',lambda route:route.fulfill(status=503),times=1)
    click('Ödeme yap')
    expect(dialog.get_by_role('alert')).to_contain_text('İşlem tamamlanamadı')
    click('Güncel ödeme bilgilerini yükle')
    fill(101,account=cash);click('Ödemeyi kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('kalan borcu aşmayan')
    fill('12,',account=cash);click('Ödemeyi kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('Geçerli bir sayı')
    assert not sent and stock()==20
    fill(30,'Card',future)
    expect(dialog.get_by_label('Ödeme tarihi',exact=True)).to_have_attribute('min',tomorrow)
    click('Ödemeyi kaydet');assert not sent
    fill(30,account=cash)
    dialog.get_by_label('Açıklama / referans (isteğe bağlı)',exact=True).fill('<svg onload=alert(1)> İlk ödeme')
    page.screenshot(path=str(artifacts/'blazor-supplier-payment-desktop.png'),animations='disabled')
    page.set_viewport_size({'width':390,'height':844})
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts/'blazor-supplier-payment-phone.png'),animations='disabled')
    page.set_viewport_size({'width':1440,'height':1000})
    lost(source);click('Ödemeyi kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
    first=sent[-1];assert len(payments(source))==1 and state(source)['remainingAmount']==70
    close();expect(dialog.get_by_role('heading',name=source['number'],exact=True)).to_be_visible();close()
    page.reload();page.get_by_role('main').get_by_role('link',name='İşletmelerim',exact=True).click()
    page.get_by_role('button',name=re.compile(r'İşletmeyi aç\s*:\s*Tedarikçi Ödeme Test İşletmesi')).click()
    page.get_by_role('button',name='Mal girişleri',exact=True).click()
    page.get_by_role('button',name='Mal girişi detayını aç',exact=True).click()
    click('Tedarikçi ödemesi sonucunu kontrol et');click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('heading',name='Tedarikçi ödeme geçmişi',exact=True)).to_be_visible()
    assert sent[-1]==first and len(payments(source))==1 and stock()==20
    expect(dialog.locator('img,svg[onload]')).to_have_count(0)
    assert get(f'/financial-accounts/{cash}')['account']['balance']==970
    click('Ödeme yap');fill(70,account=empty);click('Ödemeyi kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('bakiyesi bu ödeme için yetersiz')
    assert page.evaluate('key=>sessionStorage.getItem(key)',slot) is None
    click('Güncel ödeme bilgilerini yükle')
    fill(40,'Card',bank)
    expect(dialog.get_by_label('Ödeme hesabı',exact=True).locator('option')).to_have_count(3)
    expect(dialog.get_by_text('Kartla tedarikçi ödemesi banka hesabından kaydedilir.',exact=True)).to_be_visible()
    click('Ödemeyi kaydet')
    expect(dialog.get_by_role('heading',name='Tedarikçi ödeme geçmişi',exact=True)).to_be_visible()
    assert state(source)['remainingAmount']==30 and get(f'/financial-accounts/{bank}')['account']['balance']==460
    click('Ödeme yap');fill(30,'Bank',bank);lost(source);click('Ödemeyi kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
    final=sent[-1];close()
    click('Tedarikçi ödemesi sonucunu kontrol et');click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('heading',name='Tedarikçi ödeme geçmişi',exact=True)).to_be_visible()
    assert sent[-1]==final and len(payments(source))==3 and state(source)['remainingAmount']==0
    expect(dialog.get_by_role('button',name='Ödeme yap',exact=True)).to_have_count(0)
    assert get(f'/financial-accounts/{bank}')['account']['balance']==430 and stock()==20
    close();detail(other);click('Ödeme yap');fill(10,account=cash)
    before=len(sent)
    page.evaluate('''()=>{window.__supplierSet=Storage.prototype.setItem;Storage.prototype.setItem=function(k,v){if(k.startsWith('islek.pendingSupplierPayment.'))throw new DOMException('blocked','QuotaExceededError');return window.__supplierSet.call(this,k,v);};}''')
    click('Ödemeyi kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('tarayıcı oturum depolaması gerekli')
    assert len(sent)==before and state(other)['paidAmount']==0
    page.evaluate('()=>{Storage.prototype.setItem=window.__supplierSet;}')
    post(f'/goods-receipts/{other["id"]}/payments',{'amount':95,'method':'Cash','accountId':cash,'operationDate':today})
    click('Ödemeyi kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('kalan borcunu aşıyor')
    assert page.evaluate('key=>sessionStorage.getItem(key)',slot) is None
    click('Güncel ödeme bilgilerini yükle')
    expect(dialog.get_by_label('Ödeme tutarı (₺)',exact=True)).to_have_value(re.compile(r'^5(?:[.,]0+)?$'))
    dialog.get_by_label('Ödeme hesabı',exact=True).select_option(cash);click('Ödemeyi kaydet')
    expect(dialog.get_by_role('heading',name='Tedarikçi ödeme geçmişi',exact=True)).to_be_visible()
    assert state(other)['remainingAmount']==0 and get(f'/financial-accounts/{cash}')['account']['balance']==870
    assert get('/goods-receipts/supplier-balances')[0]['payable']==0 and stock()==20
    close()
    target=receipt()
    legacy={'key':str(uuid.uuid4()),'receiptId':target['id'],'payload':{'amount':20,'method':'Bank','accountId':bank,'operationDate':today,'reference':'Eski UI ödemesi'}}
    page.evaluate('args=>sessionStorage.setItem(args.slot,JSON.stringify(args.value))',{'slot':slot,'value':legacy})
    detail(source);click('Tedarikçi ödemesi sonucunu kontrol et')
    expect(dialog.get_by_text(target['number'],exact=True)).to_be_visible()
    click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('heading',name=target['number'],exact=True)).to_be_visible()
    assert sent[-1]==(root+f'/goods-receipts/{target["id"]}/payments',legacy['key'],legacy['payload'])
    assert state(target)['paidAmount']==20 and state(source)['paidAmount']==100 and stock()==30
    close()
    # A reused key with a different command remains locked; no new key is generated.
    legacy['payload']['amount']=21
    page.evaluate('args=>sessionStorage.setItem(args.slot,JSON.stringify(args.value))',{'slot':slot,'value':legacy})
    detail(target);click('Tedarikçi ödemesi sonucunu kontrol et');click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('alert')).to_contain_text('işlem anahtarı farklı')
    assert page.evaluate('key=>sessionStorage.getItem(key)',slot) is not None and len(payments(target))==1
    page.evaluate('key=>sessionStorage.removeItem(key)',slot);close()
    expect(dialog.get_by_role('heading',name='Tedarikçi ödeme geçmişi',exact=True)).to_be_visible()
    close()
    missing_account={'key':str(uuid.uuid4()),'receiptId':target['id'],'payload':{'amount':1,'method':'Cash','operationDate':today}}
    page.evaluate('args=>sessionStorage.setItem(args.slot,JSON.stringify(args.value))',{'slot':slot,'value':missing_account})
    detail(target);click('Tedarikçi ödemesi sonucunu kontrol et');click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('alert')).to_contain_text('Bir hesap seçin')
    assert page.evaluate('key=>sessionStorage.getItem(key)',slot) is None and len(payments(target))==1
    click('Güncel ödeme bilgilerini yükle')
    expect(dialog.get_by_label('Ödeme hesabı',exact=True)).to_have_value('')
    close();expect(dialog.get_by_role('heading',name='Tedarikçi ödeme geçmişi',exact=True)).to_be_visible();close()
    # Broken storage is retained and never replaced by a fresh payment command.
    page.evaluate('key=>sessionStorage.setItem(key,"{broken")',slot)
    detail_button=page.get_by_role('button',name=target['number']+' ayrıntıları',exact=True)
    detail_button.click()
    expect(dialog.get_by_role('alert')).to_contain_text('Bekleyen tedarikçi ödemesi okunamadı')
    expect(dialog.get_by_role('button',name='Ödeme yap',exact=True)).to_have_count(0)
    assert page.evaluate('key=>sessionStorage.getItem(key)',slot)=='{broken'
    page.evaluate('key=>sessionStorage.removeItem(key)',slot);click('Yeniden dene')
    expect(dialog.get_by_role('heading',name='Tedarikçi ödeme geçmişi',exact=True)).to_be_visible()
    # A canceled read cannot reopen payment in another business.
    page.evaluate('''id=>{window.__supplierFetch=window.fetch;window.__holdSupplier=true;window.fetch=async(...args)=>{const response=await window.__supplierFetch(...args);
        if(window.__holdSupplier&&String(args[0]?.url||args[0]).includes('/goods-receipts/'+id+'/payments')){window.__holdSupplier=false;await new Promise(resolve=>window.__releaseSupplier=resolve);}return response;};}''',target['id'])
    click('Ödeme yap');page.wait_for_function('()=>typeof window.__releaseSupplier==="function"')
    close();expect(dialog.get_by_role('heading',name='Tedarikçi ödeme geçmişi',exact=True)).to_be_visible();close()
    choose_business('Blazor Birinci İşletme')
    page.evaluate('()=>{window.__releaseSupplier();window.fetch=window.__supplierFetch;}')
    page.wait_for_timeout(150);expect(dialog).to_have_count(0)
    assert page.request.get(base+f'/api/v1/tenants/{original_tenant}/goods-receipts/{target["id"]}/payments').status==404
    page.remove_listener('request',track)
    page.get_by_role('button',name='Ürünler',exact=True).click()
