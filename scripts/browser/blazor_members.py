"""Team controls: live role changes, optimistic versions, revocation and uncertain writes."""
import re
import uuid
from playwright.sync_api import expect


def run_focused(browser, base, artifacts):
    from blazor_settlement import run_focused as setup
    setup(browser, base, artifacts, workflow=run)


def run(page, base, original_tenant, artifacts):
    with page.context.browser.new_context(locale='tr-TR') as staff_context:
        _run(page, base, original_tenant, artifacts, staff_context)


def _run(page, base, original_tenant, artifacts, staff_context):
    token=page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
    created=page.request.post(base+'/api/v1/tenants',data={'name':'Ekip Test İşletmesi'},headers={'X-CSRF-TOKEN':token})
    assert created.ok,created.text()
    tenant=created.json()['tenantId'];root=base+f'/api/v1/tenants/{tenant}'
    email=f'member-{uuid.uuid4().hex}@example.test';password='PilotPassword123!'
    csrf=staff_context.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
    registered=staff_context.request.post(base+'/api/v1/auth/register',data={'displayName':'İĞDIR <img src=x onerror=alert(1)> Çalışanı','email':email,'password':password},headers={'X-CSRF-TOKEN':csrf})
    assert registered.ok,registered.text();user=registered.json()['userId']
    owner=page.request.get(base+'/api/v1/auth/me').json()
    dialog=page.get_by_role('dialog');writes=[]
    def track(request):
        if request.method in ['POST','PUT','DELETE'] and '/memberships' in request.url:writes.append((request.method,request.url,request.post_data_json if request.method!='DELETE' else None))
    page.on('request',track)
    def send(method,path,body=None):
        csrf=page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
        response=page.request.fetch(root+path,method=method,data=body,headers={'X-CSRF-TOKEN':csrf})
        assert response.ok,response.text();return response.json() if response.status!=204 else None
    def members():return page.request.get(root+'/memberships').json()
    def current():return next(x for x in members() if x['userId']==user)
    def click(name):
        dialog.locator('#modal-title').click()
        dialog.get_by_role('button',name=name,exact=True).click()
    def close():click('Pencereyi kapat')
    def row():return page.get_by_role('row').filter(has_text='İĞDIR')
    def choose_business(name):
        page.get_by_role('button',name='İşletmelerim',exact=True).click()
        page.get_by_role('button',name=re.compile(r'İşletmeyi aç\s*:\s*'+re.escape(name))).click()
        page.get_by_role('button',name='Ekip',exact=True).click()
    def lost(method,suffix):
        handled=False
        def handle(route):
            nonlocal handled
            if handled or route.request.method!=method:return route.fallback()
            handled=True
            response=route.fetch();assert response.ok,response.text();route.abort('failed')
        page.route('**'+suffix,handle)
    def permissions():row().get_by_role('button',name='Kasiyer yetkileri',exact=True).click()
    page.route('**/memberships',lambda route:route.fulfill(status=503),times=1)
    choose_business('Ekip Test İşletmesi')
    expect(page).to_have_url(base+'/members');expect(page.get_by_role('alert')).to_contain_text('İşlem tamamlanamadı')
    page.get_by_role('button',name='Yeniden dene',exact=True).click()
    expect(page.locator('.results-meta')).to_contain_text('1 aktif ekip üyesi')
    expect(page.get_by_role('button',name='Erişimi kaldır',exact=True)).to_have_count(0)
    page.get_by_role('button',name='Kullanıcı kodum',exact=True).click()
    expect(dialog.locator('code')).to_have_text(owner['userId'])
    page.evaluate('''()=>Object.defineProperty(navigator,'clipboard',{configurable:true,value:{writeText:async text=>window.__copiedMember=text}})''')
    click('Kodu kopyala');expect(dialog.get_by_role('status')).to_contain_text('Kullanıcı kodu kopyalandı')
    assert page.evaluate('()=>window.__copiedMember')==owner['userId']
    page.evaluate('''()=>navigator.clipboard.writeText=async()=>{throw new Error('denied')}''')
    click('Kodu kopyala');expect(dialog.get_by_role('status')).to_contain_text('Kod kopyalanamadı');close()
    page.get_by_role('button',name='Çalışan ekle',exact=True).click()
    dialog.get_by_label('Çalışanın kullanıcı kodu',exact=True).fill('yanlış');click('Çalışanı ekle')
    expect(dialog.locator('.validation-errors')).to_contain_text('Geçerli kullanıcı kodunu');assert not writes
    dialog.get_by_label('Çalışanın kullanıcı kodu',exact=True).fill(str(uuid.uuid4()));click('Çalışanı ekle')
    expect(dialog.get_by_role('alert')).to_contain_text('Bu kullanıcı koduyla bir hesap bulunamadı')
    dialog.get_by_label('Çalışanın kullanıcı kodu',exact=True).fill(user)
    lost('POST','/memberships');click('Çalışanı ekle')
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
    count=len(writes);assert current()['role']=='Employee' and current()['isActive']
    click('Güncel üyeliği kontrol et')
    expect(dialog.get_by_text('Yeni üyelik işlemi gönderilmedi.',exact=False)).to_be_visible();click('Tamam')
    expect(row().get_by_text('Çalışan',exact=True)).to_be_visible();assert len(writes)==count
    page.get_by_label('Ekip içinde ara',exact=True).fill('igdir');expect(row()).to_be_visible()
    page.get_by_label('Ekip içinde ara',exact=True).fill('bulunamayan');expect(page.get_by_role('heading',name='Eşleşen ekip üyesi bulunamadı.',exact=True)).to_be_visible()
    page.get_by_label('Ekip içinde ara',exact=True).fill('')
    page.get_by_role('button',name='Çalışan ekle',exact=True).click();dialog.get_by_label('Çalışanın kullanıcı kodu',exact=True).fill(user);click('Çalışanı ekle')
    expect(dialog.get_by_role('alert')).to_contain_text('zaten işletmenin üyesi');close()
    permissions();expect(dialog.get_by_label('Çalışma rolü',exact=True).locator('option')).to_have_count(2)
    expect(dialog.get_by_label('Peşin satış ve tahsilat',exact=True)).to_be_disabled()
    dialog.get_by_label('Çalışma rolü',exact=True).select_option('Cashier');count=len(writes);click('Yetkileri kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('Yetki değişikliği nedenini')
    dialog.get_by_label('Yetki değişikliği nedeni',exact=True).fill('İlk yetki')
    click('Yetkileri kaydet');expect(dialog.locator('.validation-errors')).to_contain_text('peşin tahsilat veya veresiye')
    dialog.get_by_label('Veresiye satış',exact=True).check();dialog.get_by_label('En fazla iskonto (%)',exact=True).fill('100,01');click('Yetkileri kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('İskonto sınırı')
    dialog.get_by_label('En fazla iskonto (%)',exact=True).fill('12,');click('Yetkileri kaydet')
    expect(dialog.locator('.validation-errors')).to_contain_text('Geçerli bir sayı');assert len(writes)==count
    dialog.get_by_label('Çalışma rolü',exact=True).select_option('Employee')
    expect(dialog.get_by_label('En fazla iskonto (%)',exact=True)).to_have_value('0')
    dialog.get_by_label('Çalışma rolü',exact=True).select_option('Cashier')
    dialog.get_by_label('Veresiye satış',exact=True).check()
    dialog.get_by_label('En fazla iskonto (%)',exact=True).fill('12,5')
    for label in ['Peşin satış ve tahsilat','Kendi satışına ürün iadesi','Kendi satışına para iadesi','Satış fiyatı / KDV değiştirme']:dialog.get_by_label(label,exact=True).check()
    page.screenshot(path=str(artifacts/'blazor-member-permissions-desktop.png'),animations='disabled')
    page.set_viewport_size({'width':390,'height':844});assert page.evaluate('document.documentElement.scrollWidth<=innerWidth')
    page.screenshot(path=str(artifacts/'blazor-member-permissions-phone.png'),animations='disabled');page.set_viewport_size({'width':1440,'height':1000})
    click('Yetkileri kaydet');expect(dialog).to_have_count(0)
    m=current();assert m['role']=='Cashier' and m['maxDiscountPercent']==12.5 and all(m[k] for k in ['canCollectPayments','canSellOnCredit','canReturnSales','canRefundSales','canChangeSalePrices'])
    staff=staff_context.new_page();staff.goto(base+'/login')
    staff.get_by_label('E-posta adresi',exact=True).fill(email);staff.get_by_label('Parola',exact=True).fill(password);staff.get_by_role('button',name='Giriş yap',exact=True).click()
    staff.get_by_role('button',name=re.compile(r'İşletmeyi aç\s*:\s*Ekip Test İşletmesi')).click()
    expect(staff.get_by_role('button',name='Satışlar',exact=True)).to_be_visible()
    assert staff.request.get(root+'/memberships').status==403
    token=staff.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
    for method,path,body in [('POST','/memberships',{'userId':str(uuid.uuid4())}),('DELETE',f'/memberships/{m["id"]}',None),('PUT',f'/memberships/{m["id"]}/sales-permissions',{'role':'Employee','canCollectPayments':False,'canSellOnCredit':False,'canReturnSales':False,'canRefundSales':False,'canChangeSalePrices':False,'maxDiscountPercent':0,'version':m['version'],'reason':'Yetki testi'})]:
        assert staff.request.fetch(root+path,method=method,data=body,headers={'X-CSRF-TOKEN':token}).status==403
    assert staff.request.get(root+f'/memberships/{m["id"]}/sales-permissions/history').status==403
    staff.evaluate("()=>{const a=document.createElement('a');a.href='/members';document.body.append(a);a.click();a.remove();}")
    expect(staff.get_by_text('Ekip yönetimine erişmek için işletme sahibi yetkisi gerekir.',exact=True)).to_be_visible()
    staff.get_by_role('button',name='Satışlar',exact=True).click()
    # A stale permissions form must never overwrite another owner session's changes.
    permissions();expect(dialog.get_by_role('heading',name='Son değişiklikler',exact=True)).to_be_visible()
    existing=current();body={'role':'Cashier','canCollectPayments':True,'canSellOnCredit':False,'canReturnSales':False,'canRefundSales':False,'canChangeSalePrices':False,'maxDiscountPercent':7.25,'version':existing['version'],'reason':'Diğer oturumdan değişiklik'}
    send('PUT',f'/memberships/{existing["id"]}/sales-permissions',body)
    dialog.get_by_label('Yetki değişikliği nedeni',exact=True).fill('Eski form');click('Yetkileri kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('başka bir oturumda değişti')
    assert current()['maxDiscountPercent']==7.25
    click('Güncel yetkileri yükle');expect(dialog.get_by_label('En fazla iskonto (%)',exact=True)).to_have_value('7,25')
    expect(dialog.get_by_label('Yetki değişikliği nedeni',exact=True)).to_have_value('')
    dialog.get_by_label('Çalışma rolü',exact=True).select_option('Employee')
    expect(dialog.get_by_label('Peşin satış ve tahsilat',exact=True)).not_to_be_checked()
    expect(dialog.get_by_label('En fazla iskonto (%)',exact=True)).to_have_value('0')
    dialog.get_by_label('Yetki değişikliği nedeni',exact=True).fill('<img src=x onerror=alert(1)> Salt okunur')
    lost('PUT',f'/memberships/{m["id"]}/sales-permissions');click('Yetkileri kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı');count=len(writes)
    click('Güncel yetkileri yükle');expect(dialog.get_by_label('Çalışma rolü',exact=True)).to_have_value('Employee')
    expect(dialog.get_by_role('heading',name='Son değişiklikler',exact=True)).to_be_visible();assert len(writes)==count
    expect(dialog.locator('img')).to_have_count(0);close()
    # The already-open cashier page is invalidated on its next protected read.
    staff.get_by_role('button',name='Yenile',exact=True).click();expect(staff.get_by_role('heading',name='İşletmenizi seçin',exact=True)).to_be_visible()
    assert staff.request.get(root+'/sales').status==403
    row().get_by_role('button',name='Erişimi kaldır',exact=True).click();lost('DELETE',f'/memberships/{m["id"]}');click('Erişimi kaldır')
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı');count=len(writes);assert not current()['isActive']
    click('Güncel üyeliği kontrol et');expect(dialog.get_by_text('Üyenin erişimi zaten kapalı. İşlem yapılmadı.',exact=True)).to_be_visible();assert len(writes)==count;click('Tamam')
    expect(row().get_by_text('Pasif',exact=True)).to_be_visible()
    assert staff.request.get(root+'/products').status==403
    row().get_by_role('button',name='Etkinleştir',exact=True).click();lost('POST','/memberships');click('Erişimi etkinleştir')
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı');count=len(writes)
    click('Güncel üyeliği kontrol et');expect(dialog.get_by_text('Üyenin erişimi zaten etkin. İşlem yapılmadı.',exact=True)).to_be_visible();assert len(writes)==count;click('Tamam')
    restored=current();assert restored['role']=='Employee' and restored['maxDiscountPercent']==0 and not any(restored[k] for k in ['canCollectPayments','canSellOnCredit','canReturnSales','canRefundSales','canChangeSalePrices'])
    # A read after closing the dialog cannot reopen member permissions in another tenant.
    page.evaluate('''()=>{window.__memberFetch=window.fetch;window.__holdMember=true;window.fetch=async(...args)=>{const response=await window.__memberFetch(...args);if(window.__holdMember&&String(args[0]?.url||args[0]).includes('/sales-permissions/history')){window.__holdMember=false;await new Promise(resolve=>window.__releaseMember=resolve);}return response;};}''')
    permissions();page.wait_for_function('()=>typeof window.__releaseMember==="function"');close()
    choose_business('Blazor Birinci İşletme')
    page.evaluate('()=>{window.__releaseMember();window.fetch=window.__memberFetch;}');page.wait_for_timeout(150);expect(dialog).to_have_count(0)
    assert page.request.get(base+f'/api/v1/tenants/{original_tenant}/memberships/{m["id"]}/sales-permissions/history').status==404
    page.remove_listener('request',track);page.get_by_role('button',name='Ürünler',exact=True).click()
