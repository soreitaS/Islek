"""Paid expenses: filters, ledger debits, pending replay and historical cash limits."""
from datetime import date, timedelta
import re
import uuid
from playwright.sync_api import expect


def run_focused(browser, base, artifacts):
    from blazor_settlement import run_focused as setup
    setup(browser, base, artifacts, workflow=run)


def run(page, base, original_tenant, artifacts):
    token=page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
    created=page.request.post(base+'/api/v1/tenants',data={'name':'Gider Test İşletmesi'},headers={'X-CSRF-TOKEN':token})
    assert created.ok,created.text()
    tenant=created.json()['tenantId'];root=base+f'/api/v1/tenants/{tenant}'
    user=page.request.get(base+'/api/v1/auth/me').json()['userId'];slot=f'islek.pendingExpense.{user}.{tenant}'
    today=page.request.get(root+'/sales/receivables').json()['today']
    old=(date.fromisoformat(today)-timedelta(days=5)).isoformat()
    yesterday=(date.fromisoformat(today)-timedelta(days=1)).isoformat()
    tomorrow=(date.fromisoformat(today)+timedelta(days=1)).isoformat()
    dialog=page.get_by_role('dialog');sent=[]
    def track(request):
        if request.method=='POST' and request.url==root+'/business-expenses':sent.append((request.url,request.headers.get('idempotency-key'),request.post_data_json))
    page.on('request',track)
    def post(path,body):
        csrf=page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
        result=page.request.post(root+path,data=body,headers={'X-CSRF-TOKEN':csrf,'Idempotency-Key':str(uuid.uuid4())})
        assert result.ok,result.text();return result.json()
    def get(path):
        result=page.request.get(root+path);assert result.ok,result.text();return result.json()
    def account(code,kind,balance=0,day=old):
        return post('/financial-accounts',{'code':code,'name':code,'kind':kind,'openingDate':day,'openingBalance':balance})['account']['id']
    def expense(a,amount=1,category='Rent',day=today,description='Test gideri'):
        return post('/business-expenses',{'accountId':a,'category':category,'amount':amount,'operationDate':day,'description':description})
    def balance(a):return get(f'/financial-accounts/{a}')['account']['balance']
    def click(name):dialog.get_by_role('button',name=name,exact=True).click()
    def close():click('Pencereyi kapat')
    def choose_business(name):
        page.get_by_role('button',name='İşletmelerim',exact=True).click()
        page.get_by_role('button',name=re.compile(r'İşletmeyi aç\s*:\s*'+re.escape(name))).click()
        page.get_by_role('button',name='Giderler',exact=True).click()
    def fill(amount,a,category='Rent',day=today,description='Gider açıklaması'):
        dialog.get_by_label('Gider kategorisi',exact=True).select_option(category)
        dialog.get_by_label('Gider açıklaması',exact=True).fill(description)
        dialog.get_by_label('Ödenen hesap',exact=True).select_option(a)
        dialog.get_by_label('Gider tutarı (₺)',exact=True).fill(str(amount))
        dialog.get_by_label('Gider / ödeme tarihi',exact=True).fill(day)
        dialog.get_by_label('Belge / referans (isteğe bağlı)',exact=True).focus()
    def lost():
        def handle(route):
            response=route.fetch();assert response.ok,response.text();route.abort('failed')
        page.route('**/business-expenses',handle,times=1)
    def add():page.get_by_role('button',name='Gider ekle',exact=True).click()
    page.route('**/business-expenses?*',lambda route:route.fulfill(status=503),times=1)
    choose_business('Gider Test İşletmesi')
    expect(page).to_have_url(base+'/expenses');expect(page.get_by_role('alert')).to_contain_text('İşlem tamamlanamadı')
    page.get_by_role('button',name='Yeniden dene',exact=True).click()
    expect(page.get_by_text('Bu filtrelerde işletme gideri bulunamadı.',exact=True)).to_be_visible()
    month_start=date.fromisoformat(today).replace(day=1).isoformat()
    expect(page.get_by_label('Başlangıç tarihi',exact=True)).to_have_value(month_start)
    add();expect(dialog.get_by_role('button',name='Gideri kaydet',exact=True)).to_be_disabled()
    dialog.get_by_label('Gider açıklaması',exact=True).fill('Hesap oluştururken korunacak gider')
    dialog.get_by_label('Gider tutarı (₺)',exact=True).fill('40');click('Hesap oluştur')
    dialog.get_by_label('Hesap kodu',exact=True).fill('Z-BANK')
    dialog.get_by_label('Hesap adı',exact=True).fill('<img src=x onerror=alert(1)> Gider bankası')
    dialog.get_by_label('Hesap türü',exact=True).select_option('Bank');dialog.get_by_label('Açılış tarihi',exact=True).fill(old)
    click('Hesabı kaydet')
    expect(dialog.get_by_label('Gider açıklaması',exact=True)).to_have_value('Hesap oluştururken korunacak gider')
    expect(dialog.get_by_label('Gider tutarı (₺)',exact=True)).to_have_value('40')
    bank=dialog.get_by_label('Ödenen hesap',exact=True).input_value();assert bank
    click('Gideri kaydet')
    expect(dialog.get_by_text('Kesinleşmiş işletme gideri · TRY',exact=True)).to_be_visible()
    assert balance(bank)==-40 and get('/business-expenses')['totalCount']==1;first=sent[-1];close()
    # POS pages must not hide eligible cash/bank accounts after the first hundred entries.
    for i in range(100):account(f'A-POS-{i:03}','Pos')
    cash=account('Z-CASH','Cash',1000);empty=account('Z-EMPTY','Cash');future=account('Z-FUTURE','Bank',day=tomorrow)
    stock=post('/products',{'sku':'EXP-STOCK','name':'Giderden etkilenmeyen stok','kind':'Stock','unitPrice':10,'taxRate':0,'priceMode':'TaxExclusive','initialStockQuantity':5,'initialUnitCost':3,'initialStockDate':old})
    page.route('**/financial-accounts?*',lambda route:route.fulfill(status=503),times=1)
    add();expect(dialog.get_by_role('alert')).to_contain_text('İşlem tamamlanamadı');click('Güncel gider bilgilerini yükle')
    expect(dialog.get_by_label('Ödenen hesap',exact=True).locator('option')).to_have_count(5)
    fill(0,cash);count=len(sent);click('Gideri kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('pozitif');assert len(sent)==count
    fill('1,001',cash);click('Gideri kaydet');expect(dialog.locator('.validation-errors')).to_contain_text('iki ondalıklı')
    fill('12,',cash);click('Gideri kaydet');expect(dialog.locator('.validation-errors')).to_contain_text('Geçerli bir sayı')
    fill(10,future);expect(dialog.get_by_label('Gider / ödeme tarihi',exact=True)).to_have_attribute('min',tomorrow)
    click('Gideri kaydet');assert len(sent)==count
    fill('100,25',cash,'Electricity',description='<svg onload=alert(1)> Elektrik faturası')
    dialog.get_by_label('Belge / referans (isteğe bağlı)',exact=True).fill('<img src=x onerror=alert(1)> Referans')
    page.screenshot(path=str(artifacts/'blazor-expense-form-desktop.png'),animations='disabled')
    page.set_viewport_size({'width':390,'height':844});assert page.evaluate('document.documentElement.scrollWidth<=innerWidth')
    page.screenshot(path=str(artifacts/'blazor-expense-form-phone.png'),animations='disabled');page.set_viewport_size({'width':1440,'height':1000})
    lost();click('Gideri kaydet');expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
    cash_command=sent[-1];assert balance(cash)==899.75 and get('/business-expenses')['totalCount']==2
    expense(cash,50,'Other');assert balance(cash)==849.75
    close();page.reload();page.get_by_role('main').get_by_role('link',name='İşletmelerim',exact=True).click()
    page.get_by_role('button',name=re.compile(r'İşletmeyi aç\s*:\s*Gider Test İşletmesi')).click();page.get_by_role('button',name='Giderler',exact=True).click()
    page.get_by_role('button',name='Gider sonucunu kontrol et',exact=True).click();click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_text('Kesinleşmiş işletme gideri · TRY',exact=True)).to_be_visible()
    assert sent[-1]==cash_command and balance(cash)==849.75 and get('/business-expenses')['totalCount']==3
    expect(dialog.locator('img,svg[onload]')).to_have_count(0);expect(dialog.get_by_text('Kaydeden',exact=True)).to_be_visible();close()
    add();fill(1,empty);click('Gideri kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('bakiyesini eksiye düşürüyor')
    assert page.evaluate('k=>sessionStorage.getItem(k)',slot) is None
    click('Güncel gider bilgilerini yükle');expect(dialog.get_by_label('Gider tutarı (₺)',exact=True)).to_have_value('1')
    # A backdated expense can fit that day's opening balance yet make a later closing negative.
    fill(900,cash,day=yesterday);click('Gideri kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('bakiyesini eksiye düşürüyor')
    assert page.evaluate('k=>sessionStorage.getItem(k)',slot) is None and balance(cash)==849.75
    click('Güncel gider bilgilerini yükle');expect(dialog.get_by_label('Gider tutarı (₺)',exact=True)).to_have_value('900')
    # Storage failures must never send an expense, debit an account or replace an uncertain command.
    fill(1,bank);count=len(sent)
    page.evaluate('''()=>{window.__expenseSet=Storage.prototype.setItem;Storage.prototype.setItem=function(k,v){if(k.includes('pendingExpense'))throw new DOMException('blocked','QuotaExceededError');return window.__expenseSet.call(this,k,v);};}''')
    click('Gideri kaydet');expect(dialog.get_by_role('alert')).to_contain_text('tarayıcı oturum depolaması gerekli');assert len(sent)==count
    page.evaluate('()=>Storage.prototype.setItem=window.__expenseSet');close()
    for _ in range(50):expense(bank)
    page.get_by_role('button',name='Yenile',exact=True).click()
    expect(page.locator('#expenses-region .statement-pagination')).to_contain_text('53 gider')
    expect(page.locator('#expenses-region .expense-totals')).to_contain_text('240,25')
    page.get_by_role('button',name='Sonraki',exact=True).click();expect(page.locator('#expenses-region .statement-pagination')).to_contain_text('51–53')
    page.get_by_role('button',name=re.compile('gider ayrıntıları$')).first.click();expect(dialog.get_by_text('Kesinleşmiş işletme gideri · TRY',exact=True)).to_be_visible();close()
    expect(page.locator('#expenses-region .statement-pagination')).to_contain_text('51–53')
    page.get_by_label('Kategori',exact=True).select_option('Rent');page.get_by_role('button',name='Göster',exact=True).click()
    expect(page.locator('#expenses-region .statement-pagination')).to_contain_text('51 gider')
    expect(page.locator('#expenses-region .expense-totals')).to_contain_text('90,00')
    page.get_by_role('button',name='Sonraki',exact=True).click();expect(page.locator('#expenses-region .statement-pagination')).to_contain_text('51–51')
    expect(page.get_by_label('Kategori',exact=True)).to_have_value('Rent')
    page.get_by_label('Başlangıç tarihi',exact=True).fill(tomorrow);page.get_by_label('Bitiş tarihi',exact=True).fill(yesterday);page.get_by_role('button',name='Göster',exact=True).click()
    expect(page.get_by_role('alert')).to_contain_text('Geçerli tarih aralığı')
    page.get_by_role('button',name='Tüm kayıtlar',exact=True).click();expect(page.locator('#expenses-region .statement-pagination')).to_contain_text('53 gider')
    # POS fees remain separate; the linked period report includes both expense sources once.
    pos=account('Z-POS','Pos',50)
    post('/account-transfers',{'sourceAccountId':pos,'targetAccountId':bank,'amount':20,'commissionAmount':2,'operationDate':today})
    page.get_by_role('button',name='POS komisyonları',exact=True).click();expect(dialog.locator('.report-totals')).to_contain_text('2,00');close()
    page.get_by_role('button',name='Dönem özeti',exact=True).click()
    expect(dialog.get_by_role('region',name='Dönem sonucu',exact=True)).to_contain_text('-₺242,25')
    expect(dialog.get_by_role('region',name='Gider kategorileri',exact=True)).to_contain_text('Elektrik')
    dialog.get_by_label('Başlangıç tarihi',exact=True).fill(tomorrow);dialog.get_by_label('Bitiş tarihi',exact=True).fill(yesterday);click('Göster')
    expect(dialog.get_by_role('alert')).to_contain_text('Geçerli tarih aralığı');click('Tüm tarihler')
    expect(dialog.get_by_role('region',name='Dönem sonucu',exact=True)).to_contain_text('-₺242,25');close()
    assert get(f'/products/{stock["id"]}')['stockQuantity']==5
    # Legacy commands can be completed without display metadata; the command body stays intact.
    legacy={'key':str(uuid.uuid4()),'payload':{'accountId':bank,'category':'Maintenance','amount':5,'operationDate':today,'description':'Eski UI gideri'}}
    page.evaluate('args=>sessionStorage.setItem(args.slot,JSON.stringify(args.value))',{'slot':slot,'value':legacy})
    add();click('Kaydı kontrol et / tekrar dene');expect(dialog.get_by_text('Kesinleşmiş işletme gideri · TRY',exact=True)).to_be_visible()
    assert sent[-1]==(root+'/business-expenses',legacy['key'],legacy['payload']);close()
    legacy['payload']['amount']=6
    page.evaluate('args=>sessionStorage.setItem(args.slot,JSON.stringify(args.value))',{'slot':slot,'value':legacy})
    add();click('Kaydı kontrol et / tekrar dene');expect(dialog.get_by_role('alert')).to_contain_text('işlem anahtarı farklı')
    assert page.evaluate('k=>sessionStorage.getItem(k)',slot) is not None
    page.evaluate('k=>sessionStorage.removeItem(k)',slot);close()
    page.evaluate('k=>sessionStorage.setItem(k,"{broken")',slot);add()
    expect(dialog.get_by_role('alert')).to_contain_text('Bekleyen gider kaydı okunamadı');assert page.evaluate('k=>sessionStorage.getItem(k)',slot)=='{broken'
    page.evaluate('k=>sessionStorage.removeItem(k)',slot);close()
    # A canceled account read cannot open a form in a different tenant.
    page.evaluate('''()=>{window.__expenseFetch=window.fetch;window.__holdExpense=true;window.fetch=async(...args)=>{const response=await window.__expenseFetch(...args);if(window.__holdExpense&&String(args[0]?.url||args[0]).includes('/financial-accounts?offset=0&limit=100')){window.__holdExpense=false;await new Promise(resolve=>window.__releaseExpense=resolve);}return response;};}''')
    add();page.wait_for_function('()=>typeof window.__releaseExpense==="function"');close()
    choose_business('Blazor Birinci İşletme')
    page.evaluate('()=>{window.__releaseExpense();window.fetch=window.__expenseFetch;}');page.wait_for_timeout(150);expect(dialog).to_have_count(0)
    assert page.request.get(base+f'/api/v1/tenants/{original_tenant}/business-expenses/{first[1]}').status==404
    page.remove_listener('request',track);page.get_by_role('button',name='Ürünler',exact=True).click()
