"""Purchase returns against real inventory, immutable invoice amounts and competing writes."""
from datetime import date, timedelta
import re
import uuid
from playwright.sync_api import expect


def run_focused(browser, base, artifacts):
    from blazor_settlement import run_focused as setup
    setup(browser, base, artifacts, workflow=run)


def run(page, base, original_tenant, artifacts):
    token=page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
    created=page.request.post(base+'/api/v1/tenants',data={'name':'Alış İadesi Test İşletmesi'},headers={'X-CSRF-TOKEN':token})
    assert created.ok,created.text()
    tenant=created.json()['tenantId'];root=base+f'/api/v1/tenants/{tenant}'
    user=page.request.get(base+'/api/v1/auth/me').json()['userId']
    slot=f'islek.pendingPurchaseReturn.{user}.{tenant}'
    today=page.request.get(root+'/sales/receivables').json()['today']
    old=(date.fromisoformat(today)-timedelta(days=5)).isoformat()
    tomorrow=(date.fromisoformat(today)+timedelta(days=1)).isoformat()
    dialog=page.get_by_role('dialog');sent=[]
    def track(request):
        if request.method=='POST' and re.search('/goods-receipts/[^/]+/returns$',request.url):
            sent.append((request.url,request.headers.get('idempotency-key'),request.post_data_json))
    page.on('request',track)
    def send(method,path,body):
        csrf=page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
        result=page.request.fetch(root+path,method=method,data=body,headers={'X-CSRF-TOKEN':csrf,'Idempotency-Key':str(uuid.uuid4())})
        assert result.ok,result.text();return result.json()
    def post(path,body):return send('POST',path,body)
    def get(path):
        result=page.request.get(root+path);assert result.ok,result.text();return result.json()
    party=post('/parties',{'code':'RET-SUP','name':'<img src=x onerror=alert(1)> İade Tedarikçisi','isCustomer':True,'isSupplier':True})
    def product(sku):return post('/products',{'sku':sku,'name':sku+' Ürünü','kind':'Stock','unitPrice':99,'taxRate':0,'priceMode':'TaxExclusive'})
    p=product('RET-STOCK');q=product('RET-TINY');r=product('RET-OTHER')
    def receive(lines,day=today):return post('/goods-receipts',{'supplierId':party['id'],'operationDate':day,'lines':lines})
    def part(p,qty,price,tax=0,mode='TaxExclusive'):return {'productId':p['id'],'quantity':qty,'unitPrice':price,'taxRate':tax,'priceMode':mode}
    source=receive([part(p,3,10,20),part(p,2,20,10,'TaxInclusive'),part(q,3,0.02,10)],old)
    replenished=receive([part(p,5,30)])
    def stock(p):return get(f'/products/{p["id"]}')['stockQuantity']
    def state(invoice):return get(f'/goods-receipts/{invoice["id"]}')
    def returns(invoice):return get(f'/goods-receipts/{invoice["id"]}/returns')['returns']
    def click(name):dialog.get_by_role('button',name=name,exact=True).click()
    def close():click('Pencereyi kapat')
    def choose_business(name):
        page.get_by_role('button',name='İşletmelerim',exact=True).click()
        page.get_by_role('button',name=re.compile(r'İşletmeyi aç\s*:\s*'+re.escape(name))).click()
        page.get_by_role('button',name='Mal girişleri',exact=True).click()
    def detail(invoice):
        page.get_by_role('button',name='Yenile',exact=True).click()
        page.get_by_role('button',name=invoice['number']+' ayrıntıları',exact=True).click()
        expect(dialog.get_by_role('heading',name='Alış iadesi geçmişi',exact=True)).to_be_visible()
    def amount(sku,position):return dialog.get_by_label(f'{sku} · {sku} Ürünü · Satır {position}',exact=True)
    def lost(invoice):
        def handle(route):
            result=route.fetch();assert result.ok,result.text();route.abort('failed')
        page.route(f'**/goods-receipts/{invoice["id"]}/returns',handle,times=1)
    # A sale leaves two units: individual line limits pass but their combined return does not.
    sale=post('/sales',{'customerId':party['id'],'operationDate':today,'lines':[{'productId':p['id'],'quantity':8,'unitPrice':1,'taxRate':0,'priceMode':'TaxExclusive'}]})
    choose_business('Alış İadesi Test İşletmesi');detail(source);click('Tedarikçiye iade')
    dialog.get_by_label('İade nedeni',exact=True).fill('Miktar kontrolü')
    click('Alış iadesini kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('En az bir satırda')
    amount('RET-STOCK',1).fill('3,0001');click('Alış iadesini kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('kalan iade edilebilir miktar')
    amount('RET-STOCK',1).fill('1,5');amount('RET-STOCK',2).fill('1');click('Alış iadesini kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('toplam iade miktarı mevcut stoğu aşıyor')
    amount('RET-STOCK',1).fill('12,');click('Alış iadesini kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('Geçerli bir sayı')
    assert not sent and stock(p)==2
    close();expect(dialog.get_by_role('heading',name='Alış iadesi geçmişi',exact=True)).to_be_visible();close()
    post(f'/sales/{sale["id"]}/returns',{'operationDate':today,'reason':'Stok geri','lines':[{'saleLineId':sale['lines'][0]['id'],'quantity':8}]})
    card=get(f'/products/{p["id"]}')
    send('PUT',f'/products/{p["id"]}',{'name':p['name'],'unitPrice':500,'taxRate':99,'priceMode':'TaxInclusive','version':card['version'],'reason':'Kart fiyatı değişti','category':None,'brand':None})
    detail(source);click('Tedarikçiye iade')
    expect(dialog.get_by_label('Birim alış fiyatı (₺)',exact=True)).to_have_count(0)
    expect(dialog.get_by_text('Özgün alış fiyatı: ₺10,00',exact=False)).to_be_visible()
    amount('RET-STOCK',1).fill('1');amount('RET-STOCK',2).fill('0,5')
    dialog.get_by_label('İade nedeni',exact=True).fill('<svg onload=alert(1)> Kısmi alış iadesi')
    page.screenshot(path=str(artifacts/'blazor-purchase-return-desktop.png'),animations='disabled')
    page.set_viewport_size({'width':390,'height':844})
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts/'blazor-purchase-return-phone.png'),animations='disabled')
    page.set_viewport_size({'width':1440,'height':1000})
    lost(source);click('Alış iadesini kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
    first=sent[-1]
    assert stock(p)==8.5 and stock(q)==3 and state(source)['remainingAmount']==54.07
    assert returns(source)[0]['totalAmount']==22
    # The replay is older than a newer stock movement and still must find the existing document.
    receive([part(p,1,30)],tomorrow)
    card=get(f'/products/{p["id"]}')
    send('PUT',f'/products/{p["id"]}/status',{'isActive':False,'version':card['version'],'reason':'İadeden sonra arşiv'})
    close();expect(dialog.get_by_role('heading',name='Alış iadesi geçmişi',exact=True)).to_be_visible();close()
    page.reload();page.get_by_role('main').get_by_role('link',name='İşletmelerim',exact=True).click()
    page.get_by_role('button',name=re.compile(r'İşletmeyi aç\s*:\s*Alış İadesi Test İşletmesi')).click()
    page.get_by_role('button',name='Mal girişleri',exact=True).click()
    page.get_by_role('button',name='İade için mal girişini aç',exact=True).click()
    click('Alış iadesi sonucunu kontrol et');click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('heading',name='Alış iadesi geçmişi',exact=True)).to_be_visible()
    assert sent[-1]==first and len(returns(source))==1 and stock(p)==9.5
    expect(dialog.locator('svg[onload],img')).to_have_count(0)
    # Unselected future-dated stock must not restrict the separate tiny product's return date.
    for index,total in enumerate([0.02,0.03,0.02]):
        click('Tedarikçiye iade')
        if index==0:
            amount('RET-STOCK',1).fill('1')
            dialog.get_by_label('İade nedeni',exact=True).fill('Tarih kontrolü')
            dialog.get_by_label('İade tarihi',exact=True).fill(today)
            expect(dialog.get_by_label('İade tarihi',exact=True)).to_have_attribute('min',tomorrow)
            before=len(sent);click('Alış iadesini kaydet');assert len(sent)==before
            amount('RET-STOCK',1).fill('0')
        amount('RET-TINY',3).fill('1')
        dialog.get_by_label('İade nedeni',exact=True).fill('Kuruş paylaşımı')
        dialog.get_by_label('İade tarihi',exact=True).fill(today)
        expect(dialog.get_by_label('İade tarihi',exact=True)).to_have_attribute('min',old if index==0 else today)
        click('Alış iadesini kaydet')
        expect(dialog.get_by_role('heading',name='Alış iadesi geçmişi',exact=True)).to_be_visible()
        posted=next(x for x in returns(source) if x['id']==sent[-1][1])
        assert posted['totalAmount']==total and len(sent[-1][2]['lines'])==1
    assert stock(q)==0 and state(source)['remainingAmount']==54
    cash=post('/financial-accounts',{'code':'RETURN-CASH','name':'İade kasası','kind':'Cash','openingDate':'2000-01-01','openingBalance':1000})['account']['id']
    post(f'/goods-receipts/{source["id"]}/payments',{'amount':54,'method':'Cash','accountId':cash,'operationDate':today})
    close();detail(source);click('Tedarikçiye iade')
    amount('RET-STOCK',1).fill('2');amount('RET-STOCK',2).fill('1,5')
    dialog.get_by_label('İade nedeni',exact=True).fill('Kalanların tam iadesi')
    lost(source);click('Alış iadesini kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
    full=sent[-1];assert state(source)['refundDueAmount']==54 and stock(p)==6
    close();click('Alış iadesi sonucunu kontrol et');click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('heading',name='Alış iadesi geçmişi',exact=True)).to_be_visible()
    assert sent[-1]==full and len(returns(source))==5 and state(source)['returnedAmount']==76.07
    expect(dialog.get_by_role('button',name='Tedarikçiye iade',exact=True)).to_have_count(0)
    assert stock(p)==6 and get(f'/financial-accounts/{cash}')['account']['balance']==946
    close()
    # Another stock movement can invalidate the return date after the form was opened.
    detail(replenished);click('Tedarikçiye iade');amount('RET-STOCK',1).fill('1')
    dialog.get_by_label('İade nedeni',exact=True).fill('Eşzamanlı stok tarihi')
    day_after=(date.fromisoformat(today)+timedelta(days=2)).isoformat()
    card=get(f'/products/{p["id"]}')
    send('PUT',f'/products/{p["id"]}/status',{'isActive':True,'version':card['version'],'reason':'Yeni tarihli stok'})
    receive([part(p,1,30)],day_after)
    click('Alış iadesini kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('son stok işleminden önce olamaz')
    assert page.evaluate('key=>sessionStorage.getItem(key)',slot) is None and stock(p)==7
    click('Güncel iade bilgilerini yükle')
    expect(dialog.get_by_label('İade tarihi',exact=True)).to_have_value(day_after)
    close();expect(dialog.get_by_role('heading',name='Alış iadesi geçmişi',exact=True)).to_be_visible();close()
    # Competing sale consumes stock after the return form was loaded.
    stale_stock=receive([part(r,2,10)])
    detail(stale_stock);click('Tedarikçiye iade');amount('RET-OTHER',1).fill('1')
    dialog.get_by_label('İade nedeni',exact=True).fill('Eşzamanlı stok')
    post('/sales',{'customerId':party['id'],'operationDate':today,'lines':[{'productId':r['id'],'quantity':2,'unitPrice':1,'taxRate':0,'priceMode':'TaxExclusive'}]})
    click('Alış iadesini kaydet');expect(dialog.get_by_role('alert')).to_contain_text('stok yetersiz')
    assert page.evaluate('key=>sessionStorage.getItem(key)',slot) is None
    click('Güncel iade bilgilerini yükle');amount('RET-OTHER',1).fill('1')
    dialog.get_by_label('İade nedeni',exact=True).fill('Güncel stok kontrolü');before=len(sent)
    click('Alış iadesini kaydet');expect(dialog.locator('.validation-errors')).to_contain_text('mevcut stoğu aşıyor');assert len(sent)==before
    close();expect(dialog.get_by_role('heading',name='Alış iadesi geçmişi',exact=True)).to_be_visible();close()
    stale_qty=receive([part(r,2,10)])
    detail(stale_qty);click('Tedarikçiye iade');amount('RET-OTHER',1).fill('1')
    dialog.get_by_label('İade nedeni',exact=True).fill('Eşzamanlı iade')
    post(f'/goods-receipts/{stale_qty["id"]}/returns',{'operationDate':today,'reason':'Diğer oturum','lines':[{'receiptLineId':stale_qty['lines'][0]['id'],'quantity':2}]})
    click('Alış iadesini kaydet');expect(dialog.get_by_role('alert')).to_contain_text('kalan iade edilebilir miktarı aşıyor')
    click('Güncel iade bilgilerini yükle');expect(dialog.get_by_role('button',name='Alış iadesini kaydet',exact=True)).to_be_disabled()
    close();expect(dialog.get_by_role('heading',name='Alış iadesi geçmişi',exact=True)).to_be_visible();close()
    target=receive([part(r,2,10)])
    detail(target);click('Tedarikçiye iade');amount('RET-OTHER',1).fill('1')
    dialog.get_by_label('İade nedeni',exact=True).fill('Depolama testi');before=len(sent)
    page.evaluate('''()=>{window.__returnSet=Storage.prototype.setItem;Storage.prototype.setItem=function(k,v){if(k.startsWith('islek.pendingPurchaseReturn.'))throw new DOMException('blocked','QuotaExceededError');return window.__returnSet.call(this,k,v);};}''')
    click('Alış iadesini kaydet');expect(dialog.get_by_role('alert')).to_contain_text('tarayıcı oturum depolaması gerekli')
    assert len(sent)==before and stock(r)==2
    page.evaluate('()=>{Storage.prototype.setItem=window.__returnSet;}')
    close();expect(dialog.get_by_role('heading',name='Alış iadesi geçmişi',exact=True)).to_be_visible();close()
    legacy={'key':str(uuid.uuid4()),'receiptId':target['id'],'payload':{'operationDate':today,'reason':'Eski UI iadesi','lines':[{'receiptLineId':target['lines'][0]['id'],'quantity':1}]}}
    page.evaluate('args=>sessionStorage.setItem(args.slot,JSON.stringify(args.value))',{'slot':slot,'value':legacy})
    detail(source);click('Alış iadesi sonucunu kontrol et');click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('heading',name=target['number'],exact=True)).to_be_visible()
    assert sent[-1]==(root+f'/goods-receipts/{target["id"]}/returns',legacy['key'],legacy['payload']) and stock(r)==1
    close()
    legacy['payload']['lines'][0]['quantity']=0.5
    page.evaluate('args=>sessionStorage.setItem(args.slot,JSON.stringify(args.value))',{'slot':slot,'value':legacy})
    detail(target);click('Alış iadesi sonucunu kontrol et');click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('alert')).to_contain_text('işlem anahtarı farklı')
    assert page.evaluate('key=>sessionStorage.getItem(key)',slot) is not None and stock(r)==1
    page.evaluate('key=>sessionStorage.removeItem(key)',slot);close()
    expect(dialog.get_by_role('heading',name='Alış iadesi geçmişi',exact=True)).to_be_visible();close()
    duplicate={'key':str(uuid.uuid4()),'receiptId':target['id'],'payload':{'operationDate':today,'reason':'Bozuk tekrar','lines':[{'receiptLineId':target['lines'][0]['id'],'quantity':0.1}]*2}}
    page.evaluate('args=>sessionStorage.setItem(args.slot,JSON.stringify(args.value))',{'slot':slot,'value':duplicate})
    page.get_by_role('button',name=target['number']+' ayrıntıları',exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('Bekleyen alış iadesi okunamadı')
    assert page.evaluate('key=>sessionStorage.getItem(key)',slot) is not None and stock(r)==1
    page.evaluate('key=>sessionStorage.removeItem(key)',slot);click('Yeniden dene')
    expect(dialog.get_by_role('heading',name='Alış iadesi geçmişi',exact=True)).to_be_visible()
    # Cancellation and tenant isolation preserve the financial source.
    page.evaluate('''id=>{window.__purchaseFetch=window.fetch;window.__holdPurchase=true;window.fetch=async(...args)=>{const response=await window.__purchaseFetch(...args);
        if(window.__holdPurchase&&String(args[0]?.url||args[0]).includes('/goods-receipts/'+id+'/returns')){window.__holdPurchase=false;await new Promise(resolve=>window.__releasePurchase=resolve);}return response;};}''',target['id'])
    click('Tedarikçiye iade');page.wait_for_function('()=>typeof window.__releasePurchase==="function"');close()
    expect(dialog.get_by_role('heading',name='Alış iadesi geçmişi',exact=True)).to_be_visible();close()
    choose_business('Blazor Birinci İşletme')
    page.evaluate('()=>{window.__releasePurchase();window.fetch=window.__purchaseFetch;}');page.wait_for_timeout(150)
    expect(dialog).to_have_count(0)
    assert page.request.get(base+f'/api/v1/tenants/{original_tenant}/goods-receipts/{target["id"]}/returns').status==404
    page.remove_listener('request',track)
    page.get_by_role('button',name='Ürünler',exact=True).click()
