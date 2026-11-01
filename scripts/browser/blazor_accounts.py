"""Account opening, ledger paging, transfers/POS fees and cash-count concurrency."""
from datetime import date, timedelta
import re
import uuid
from playwright.sync_api import expect


def run_focused(browser, base, artifacts):
    from blazor_settlement import run_focused as setup
    setup(browser, base, artifacts, workflow=run)


def run(page, base, original_tenant, artifacts):
    token=page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
    created=page.request.post(base+'/api/v1/tenants',data={'name':'Hesap Yönetimi Test İşletmesi'},headers={'X-CSRF-TOKEN':token})
    assert created.ok,created.text()
    tenant=created.json()['tenantId'];root=base+f'/api/v1/tenants/{tenant}'
    user=page.request.get(base+'/api/v1/auth/me').json()['userId']
    slots={k:f'islek.{v}.{user}.{tenant}' for k,v in [('account','pendingAccount'),('transfer','pendingTransfer'),('count','pendingCashCount')]}
    today=page.request.get(root+'/sales/receivables').json()['today']
    old=(date.fromisoformat(today)-timedelta(days=5)).isoformat()
    tomorrow=(date.fromisoformat(today)+timedelta(days=1)).isoformat()
    dialog=page.get_by_role('dialog');sent=[]
    def track(request):
        if request.method=='POST' and (request.url==root+'/financial-accounts' or request.url==root+'/account-transfers' or re.search('/cash-counts$',request.url)):
            sent.append((request.url,request.headers.get('idempotency-key'),request.post_data_json))
    page.on('request',track)
    def post(path,body):
        csrf=page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
        result=page.request.post(root+path,data=body,headers={'X-CSRF-TOKEN':csrf,'Idempotency-Key':str(uuid.uuid4())})
        assert result.ok,result.text();return result.json()
    def get(path):
        result=page.request.get(root+path);assert result.ok,result.text();return result.json()
    def balance(a):return get(f'/financial-accounts/{a}')['account']['balance']
    def click(name):dialog.get_by_role('button',name=name,exact=True).click()
    def close():click('Pencereyi kapat')
    def choose_business(name):
        page.get_by_role('button',name='İşletmelerim',exact=True).click()
        page.get_by_role('button',name=re.compile(r'İşletmeyi aç\s*:\s*'+re.escape(name))).click()
        page.get_by_role('button',name='Kasa ve banka',exact=True).click()
    def lost(path):
        def handle(route):
            response=route.fetch();assert response.ok,response.text();route.abort('failed')
        page.route('**'+path,handle,times=1)
    def opening(code,kind,amount):
        page.get_by_role('button',name='Hesap ekle',exact=True).click()
        dialog.get_by_label('Hesap kodu',exact=True).fill(code)
        dialog.get_by_label('Hesap adı',exact=True).fill(code+' <img src=x onerror=alert(1)>')
        dialog.get_by_label('Hesap türü',exact=True).select_option(kind)
        dialog.get_by_label('Açılış tarihi',exact=True).fill(old)
        dialog.get_by_label('Açılış bakiyesi (₺)',exact=True).fill(str(amount))
        dialog.get_by_label('Açılış açıklaması',exact=True).focus()
    def account(code,kind,amount=0,day=old):
        return post('/financial-accounts',{'code':code,'name':code,'kind':kind,'openingDate':day,'openingBalance':amount})['account']['id']
    def detail(code):
        while page.get_by_role('button',name='Önceki',exact=True).is_enabled():page.get_by_role('button',name='Önceki',exact=True).click();expect(page.get_by_role('status')).to_have_count(0)
        for _ in range(5):
            target=page.get_by_role('button',name=code+' hesap ayrıntıları',exact=True)
            if target.count():target.click();break
            page.get_by_role('button',name='Sonraki',exact=True).click();expect(page.get_by_role('status')).to_have_count(0)
        expect(dialog.get_by_role('heading',name='Hesap hareketleri',exact=True)).to_be_visible()
    def transfer(source,target,amount,commission=None,day=today):
        page.get_by_role('button',name='Transfer yap',exact=True).click()
        dialog.get_by_label('Kaynak hesap',exact=True).select_option(source)
        dialog.get_by_label('Hedef hesap',exact=True).select_option(target)
        dialog.get_by_label('Transfer tutarı (₺)',exact=True).fill(str(amount))
        if commission is not None:dialog.get_by_label('Komisyon tutarı (₺)',exact=True).fill(str(commission))
        dialog.get_by_label('Transfer tarihi',exact=True).fill(day)
        dialog.get_by_label('Transfer açıklaması',exact=True).focus()
    choose_business('Hesap Yönetimi Test İşletmesi')
    expect(page).to_have_url(base+'/accounts')
    expect(page.get_by_role('heading',name='Henüz hesap yok.',exact=True)).to_be_visible()
    page.get_by_role('button',name='Transfer yap',exact=True).click()
    expect(dialog.get_by_role('button',name='Transferi kaydet',exact=True)).to_be_disabled();close()
    opening('Z-CASH','Cash',-1);click('Hesabı kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('nakit kasa eksi açılamaz')
    dialog.get_by_label('Açılış bakiyesi (₺)',exact=True).fill('12,');click('Hesabı kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('Geçerli bir sayı');assert not sent
    dialog.get_by_label('Açılış bakiyesi (₺)',exact=True).fill('1000');lost('/financial-accounts');click('Hesabı kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
    first=sent[-1];cash=first[1];assert balance(cash)==1000
    close();page.reload();page.get_by_role('main').get_by_role('link',name='İşletmelerim',exact=True).click()
    page.get_by_role('button',name=re.compile(r'İşletmeyi aç\s*:\s*Hesap Yönetimi Test İşletmesi')).click()
    page.get_by_role('button',name='Kasa ve banka',exact=True).click()
    page.get_by_role('button',name='Hesap açılışı sonucunu kontrol et',exact=True).click();click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('heading',name='Hesap hareketleri',exact=True)).to_be_visible()
    assert sent[-1]==first and get('/financial-accounts')['totalCount']==1
    expect(dialog.locator('img')).to_have_count(0);close()
    opening('Z-BANK','Bank',-100);click('Hesabı kaydet')
    expect(dialog.get_by_role('heading',name='Hesap hareketleri',exact=True)).to_be_visible()
    bank=sent[-1][1];assert balance(bank)==-100;close()
    opening('z-bank','Cash',0);click('Hesabı kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('hesap kodu zaten kullanılıyor')
    assert page.evaluate('k=>sessionStorage.getItem(k)',slots['account']) is None
    click('Güncel hesap bilgilerini yükle');expect(dialog.get_by_label('Hesap kodu',exact=True)).to_have_value('z-bank');close()
    pos=account('Z-POS','Pos',500);future=account('Z-FUTURE','Bank',0,tomorrow)
    for i in range(100):account(f'A-PAGE-{i:03}','Bank')
    page.get_by_role('button',name='Yenile',exact=True).click()
    expect(page.locator('#accounts-region .statement-pagination')).to_contain_text('104 hesap')
    transfer(cash,bank,200)
    expect(dialog.get_by_label('Kaynak hesap',exact=True).locator('option')).to_have_count(105)
    expect(dialog.get_by_label('Hedef hesap',exact=True).locator(f'option[value="{cash}"]')).to_have_count(0)
    lost('/account-transfers');click('Transferi kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
    first_transfer=sent[-1];assert balance(cash)==800 and balance(bank)==100
    close();page.get_by_role('button',name='Transfer sonucunu kontrol et',exact=True).click();click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_text('İşletmenin toplam hesap bakiyesi değişmedi.',exact=True)).to_be_visible()
    assert sent[-1]==first_transfer and balance(cash)==800;close()
    transfer(cash,bank,900);click('Transferi kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('bakiyesi yetersiz')
    assert page.evaluate('k=>sessionStorage.getItem(k)',slots['transfer']) is None
    click('Güncel hesap bilgilerini yükle');expect(dialog.get_by_label('Transfer tutarı (₺)',exact=True)).to_have_value('900');close()
    transfer(pos,bank,100,100);count=len(sent);click('Transferi kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('transferden küçük');assert len(sent)==count
    dialog.get_by_label('Komisyon tutarı (₺)',exact=True).fill('3')
    dialog.get_by_label('Hedef hesap',exact=True).select_option(future)
    expect(dialog.get_by_label('Transfer tarihi',exact=True)).to_have_attribute('min',tomorrow)
    click('Transferi kaydet');assert len(sent)==count
    dialog.get_by_label('Hedef hesap',exact=True).select_option(cash)
    expect(dialog.get_by_label('Komisyon tutarı (₺)',exact=True)).to_have_count(0)
    dialog.get_by_label('Hedef hesap',exact=True).select_option(bank)
    expect(dialog.get_by_label('Komisyon tutarı (₺)',exact=True)).to_have_value('0')
    dialog.get_by_label('Komisyon tutarı (₺)',exact=True).fill('3')
    dialog.get_by_label('Transfer açıklaması',exact=True).fill('<svg onload=alert(1)> POS aktarımı')
    page.screenshot(path=str(artifacts/'blazor-account-transfer-desktop.png'),animations='disabled')
    page.set_viewport_size({'width':390,'height':844});assert page.evaluate('document.documentElement.scrollWidth<=innerWidth')
    page.screenshot(path=str(artifacts/'blazor-account-transfer-phone.png'),animations='disabled');page.set_viewport_size({'width':1440,'height':1000})
    lost('/account-transfers');click('Transferi kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı');pos_command=sent[-1]
    assert balance(pos)==400 and balance(bank)==197 and get('/pos-commission-expenses')['totalAmount']==3
    close();page.get_by_role('button',name='Transfer sonucunu kontrol et',exact=True).click();click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_text('POS aktarımı ve komisyon gideri',exact=True)).to_be_visible()
    assert sent[-1]==pos_command and get('/pos-commission-expenses')['totalCount']==1;close()
    # Both movement and commission pagination must expose records beyond the first page.
    for _ in range(50):post('/account-transfers',{'sourceAccountId':pos,'targetAccountId':bank,'amount':2,'commissionAmount':1,'operationDate':today})
    detail('Z-BANK');expect(dialog.locator('.statement-pagination')).to_contain_text('53 hareket')
    click('Sonraki');expect(dialog.locator('.statement-pagination')).to_contain_text('51–53')
    dialog.get_by_role('button',name='Transfer detayı',exact=True).last.click()
    expect(dialog.get_by_text('POS aktarımı ve komisyon gideri',exact=True)).to_be_visible();close()
    expect(dialog.get_by_role('heading',name='Hesap hareketleri',exact=True)).to_be_visible();close()
    page.get_by_role('button',name='POS komisyonları',exact=True).click()
    expect(dialog.locator('.report-totals')).to_contain_text('53,00')
    click('Sonraki');expect(dialog.locator('.statement-pagination')).to_contain_text('51–51')
    dialog.get_by_label('Başlangıç tarihi',exact=True).fill(tomorrow);dialog.get_by_label('Bitiş tarihi',exact=True).fill(old);click('Göster')
    expect(dialog.get_by_role('alert')).to_contain_text('Geçerli tarih aralığı')
    click('Tüm tarihler');dialog.get_by_label('Başlangıç tarihi',exact=True).fill(tomorrow);click('Göster')
    expect(dialog.get_by_text('Bu tarih aralığında POS komisyon gideri yok.',exact=True)).to_be_visible();close()
    # Read-only linked business expense stays accessible from account movements.
    expense=post('/business-expenses',{'accountId':cash,'category':'Other','amount':10,'operationDate':today,'description':'Hesap hareketi gideri'})
    detail('Z-CASH');click('Gider detayı');expect(dialog.get_by_role('heading',name=expense['number'],exact=True)).to_be_visible();close()
    expect(dialog.get_by_role('heading',name='Hesap hareketleri',exact=True)).to_be_visible()
    click('Gün sonu sayımı')
    expect(dialog.get_by_role('heading',name='Kullanıcı bazında nakit hareketleri',exact=True)).to_be_visible()
    dialog.get_by_label('Sayılan nakit (₺)',exact=True).fill('789');click('Sayımı kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('Kasa farkı için açıklama')
    dialog.get_by_label('Sayım açıklaması',exact=True).fill('Bir lira eksik')
    page.screenshot(path=str(artifacts/'blazor-cash-count-desktop.png'),animations='disabled')
    page.set_viewport_size({'width':390,'height':844});assert page.evaluate('document.documentElement.scrollWidth<=innerWidth')
    page.screenshot(path=str(artifacts/'blazor-cash-count-phone.png'),animations='disabled');page.set_viewport_size({'width':1440,'height':1000})
    count=len(sent)
    page.evaluate('''()=>{window.__financeSet=Storage.prototype.setItem;Storage.prototype.setItem=function(k,v){if(k.includes('pendingCashCount'))throw new DOMException('blocked','QuotaExceededError');return window.__financeSet.call(this,k,v);};}''')
    click('Sayımı kaydet');expect(dialog.get_by_role('alert')).to_contain_text('tarayıcı oturum depolaması gerekli');assert len(sent)==count
    page.evaluate('()=>Storage.prototype.setItem=window.__financeSet')
    lost(f'/financial-accounts/{cash}/cash-counts');click('Sayımı kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı');count_command=sent[-1]
    assert balance(cash)==790 and get(f'/financial-accounts/{cash}/cash-counts')['totalCount']==1
    post('/account-transfers',{'sourceAccountId':bank,'targetAccountId':cash,'amount':1,'operationDate':today})
    close();page.get_by_role('button',name='Kasa sayımı sonucunu kontrol et',exact=True).click();click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_text('Sayım sonrası bu tarihe etki eden hareketler eklendi. Yeniden sayım ve kontrol gerekiyor.',exact=True)).to_be_visible()
    assert sent[-1]==count_command and get(f'/financial-accounts/{cash}/cash-counts')['totalCount']==1 and balance(cash)==791
    # Another count and a zero-net pair of movements both invalidate the loaded revision.
    preview=get(f'/financial-accounts/{cash}/cash-counts/preview?date={today}')
    post(f'/financial-accounts/{cash}/cash-counts',{'operationDate':today,'countedAmount':791,'reason':None,'movementRevision':preview['movementRevision'],'expectedCountRevision':preview['countRevision']})
    dialog.get_by_label('Sayılan nakit (₺)',exact=True).fill('791');click('Yeniden sayım kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('Kasa hareketleri veya son sayım değişti')
    assert page.evaluate('k=>sessionStorage.getItem(k)',slots['count']) is None
    click('Güncel sayım bilgilerini yükle')
    expect(dialog.get_by_label('Sayılan nakit (₺)',exact=True)).to_be_visible()
    post('/account-transfers',{'sourceAccountId':bank,'targetAccountId':cash,'amount':1,'operationDate':today})
    post('/account-transfers',{'sourceAccountId':cash,'targetAccountId':bank,'amount':1,'operationDate':today})
    dialog.get_by_label('Sayılan nakit (₺)',exact=True).fill('791');click('Yeniden sayım kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('Kasa hareketleri veya son sayım değişti');click('Güncel sayım bilgilerini yükle')
    dialog.get_by_label('Sayılan nakit (₺)',exact=True).fill('791');click('Yeniden sayım kaydet')
    expect(dialog.get_by_role('heading',name='Son sayım · 3. kayıt',exact=True)).to_be_visible()
    assert balance(cash)==791
    # Cash-count history has its own 25-row page size.
    for _ in range(23):
        current=get(f'/financial-accounts/{cash}/cash-counts/preview?date={today}')
        post(f'/financial-accounts/{cash}/cash-counts',{'operationDate':today,'countedAmount':791,'reason':None,'movementRevision':current['movementRevision'],'expectedCountRevision':current['countRevision']})
    close();detail('Z-CASH');click('Gün sonu sayımı')
    expect(dialog.get_by_role('heading',name='Son sayım · 26. kayıt',exact=True)).to_be_visible()
    click('Sonraki');expect(dialog.locator('section.modal-body .receipt-line')).to_have_count(1)
    click('Önceki');expect(dialog.locator('section.modal-body .receipt-line')).to_have_count(25)
    dialog.get_by_label('Sayım tarihi',exact=True).fill(old)
    expect(dialog.get_by_role('button',name='Yeniden sayım kaydet',exact=True)).to_be_disabled();click('Günü göster')
    expect(dialog.get_by_role('button',name='Sayımı kaydet',exact=True)).to_be_enabled();close()
    # Legacy zero-fee transfer commands may omit commissionAmount and display metadata.
    old_transfer={'key':first_transfer[1],'payload':{k:v for k,v in first_transfer[2].items() if k!='commissionAmount'}}
    page.evaluate('args=>sessionStorage.setItem(args.slot,JSON.stringify(args.value))',{'slot':slots['transfer'],'value':old_transfer})
    page.get_by_role('button',name='Transfer yap',exact=True).click();click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_text('İşletmenin toplam hesap bakiyesi değişmedi.',exact=True)).to_be_visible()
    assert sent[-1]==(root+'/account-transfers',old_transfer['key'],old_transfer['payload']) and balance(cash)==791
    close()
    # Uncertain old commands retain their key and body; conflicts never create replacement commands.
    legacy={'key':pos_command[1],'payload':dict(pos_command[2],amount=99),'sourceCode':'Z-POS','targetCode':'Z-BANK'}
    page.evaluate('args=>sessionStorage.setItem(args.slot,JSON.stringify(args.value))',{'slot':slots['transfer'],'value':legacy})
    page.get_by_role('button',name='Transfer yap',exact=True).click();click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('alert')).to_contain_text('işlem anahtarı farklı')
    assert page.evaluate('k=>sessionStorage.getItem(k)',slots['transfer']) is not None
    page.evaluate('k=>sessionStorage.removeItem(k)',slots['transfer']);close()
    page.evaluate('k=>sessionStorage.setItem(k,"{broken")',slots['account'])
    page.get_by_role('button',name='Hesap ekle',exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('Bekleyen hesap işlemi okunamadı')
    assert page.evaluate('k=>sessionStorage.getItem(k)',slots['account'])=='{broken'
    page.evaluate('k=>sessionStorage.removeItem(k)',slots['account']);close()
    # A canceled account list read cannot reopen transfer in another business.
    page.evaluate('''()=>{window.__financeFetch=window.fetch;window.__holdFinance=true;window.fetch=async(...args)=>{const response=await window.__financeFetch(...args);if(window.__holdFinance&&String(args[0]?.url||args[0]).includes('/financial-accounts?offset=0&limit=100')){window.__holdFinance=false;await new Promise(resolve=>window.__releaseFinance=resolve);}return response;};}''')
    page.get_by_role('button',name='Transfer yap',exact=True).click();page.wait_for_function('()=>typeof window.__releaseFinance==="function"');close()
    choose_business('Blazor Birinci İşletme')
    page.evaluate('()=>{window.__releaseFinance();window.fetch=window.__financeFetch;}');page.wait_for_timeout(150);expect(dialog).to_have_count(0)
    assert page.request.get(base+f'/api/v1/tenants/{original_tenant}/financial-accounts/{cash}').status==404
    page.remove_listener('request',track)
    page.get_by_role('button',name='Ürünler',exact=True).click()
