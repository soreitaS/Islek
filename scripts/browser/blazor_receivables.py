"""All due buckets, server totals, old sales, pagination and refresh after financial actions."""
from datetime import date, timedelta
import re
import uuid
from playwright.sync_api import expect


def run_focused(browser, base, artifacts):
    from blazor_settlement import run_focused as setup
    setup(browser, base, artifacts, workflow=run)


def run(page, base, original_tenant, artifacts):
    csrf = page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
    created = page.request.post(base+'/api/v1/tenants', data={'name':'Vade Test İşletmesi'}, headers={'X-CSRF-TOKEN':csrf})
    assert created.ok, created.text()
    tenant = created.json()['tenantId']
    root = base+f'/api/v1/tenants/{tenant}'
    dialog = page.get_by_role('dialog')
    today = date.fromisoformat(page.request.get(root+'/sales/receivables').json()['today'])
    operation_date = (today-timedelta(days=20)).isoformat()
    ui_posts = []
    def track(request):
        if request.method == 'POST' and re.search(r'/sales(?:$|/[^/]+/(payments|returns|refunds)$)', request.url):
            ui_posts.append(request.url)
    page.on('request', track)
    def post(path, body):
        token = page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
        response = page.request.post(root+path, data=body, headers={'X-CSRF-TOKEN':token,'Idempotency-Key':str(uuid.uuid4())})
        assert response.ok, response.text()
        return response.json()
    def data(filter='All', offset=0):
        response = page.request.get(root+f'/sales/receivables?filter={filter}&offset={offset}&limit=50')
        assert response.ok, response.text()
        return response.json()
    customer = post('/parties', {'code':'DUE-CUSTOMER','name':'<img src=x onerror=alert(1)> Vade Müşterisi','isCustomer':True,'isSupplier':False})
    service = post('/products', {'sku':'DUE-SERVICE','name':'Vade Hizmeti','kind':'Service','unitPrice':100,'taxRate':0,'priceMode':'TaxInclusive'})
    cash = post('/financial-accounts', {'code':'DUE-CASH','name':'Vade Kasası','kind':'Cash','openingDate':'2000-01-01','openingBalance':0})['account']['id']
    def sale(days, price=100, paid=False):
        return post('/sales', {'customerId':customer['id'],'operationDate':operation_date,'dueDate':None if days is None or paid else (today+timedelta(days=days)).isoformat(),
            **({'immediatePayment':{'accountId':cash,'method':'Cash'}} if paid else {}),
            'lines':[{'productId':service['id'],'quantity':1,'unitPrice':price,'taxRate':0,'priceMode':'TaxInclusive'}]})
    overdue = sale(-2)
    post(f'/sales/{overdue["id"]}/payments', {'amount':20,'method':'Cash','accountId':cash,'operationDate':today.isoformat()})
    current, tomorrow, edge, future, unscheduled = [sale(x) for x in [0,1,7,8,None]]
    returned = sale(-1)
    post(f'/sales/{returned["id"]}/returns', {'operationDate':today.isoformat(),'reason':'Kapanan satış','lines':[{'saleLineId':returned['lines'][0]['id'],'quantity':1}]})
    for _ in range(50):
        sale(-1, price=1)
    # Closed newer records push all the target sales outside the normal latest-100 list.
    for _ in range(101):
        sale(None, price=1, paid=True)
    latest = page.request.get(root+'/sales?limit=100').json()
    assert all(x['id']!=overdue['id'] for x in latest)
    assert data()['totalCount']==56 and data()['selectedAmount']==630

    def choose_business(name):
        page.get_by_role('button', name='İşletmelerim', exact=True).click()
        page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*'+re.escape(name))).click()
        page.get_by_role('button', name='Satışlar', exact=True).click()
    def click(name):
        dialog.get_by_role('button', name=name, exact=True).click()
    def apply(filter):
        dialog.get_by_label('Vade durumu', exact=True).select_option(filter)
        click('Göster')
        labels = {'All':'Tüm açık satışlar','Overdue':'Geciken','DueToday':'Bugün','Upcoming':'Önümüzdeki 7 gün','Future':'Daha ileri','Unscheduled':'Vadesiz'}
        expect(dialog.locator('[data-receivables-selected] strong').first).to_have_text(labels[filter])
    def row(s):
        return dialog.locator('tbody tr').filter(has_text=s['number'])
    def verify(filter, offset=0):
        expected = data(filter, offset)
        expect(dialog.locator('tbody tr')).to_have_count(len(expected['entries']))
        selected = dialog.locator('[data-receivables-selected]')
        expect(selected).to_contain_text(f'{expected["totalCount"]} satış')
        money = '₺'+f'{expected["selectedAmount"]:,.2f}'.replace(',','_').replace('.',',').replace('_','.')
        expect(selected).to_contain_text(money)
        actual = dialog.locator('tbody tr td:first-child strong').all_text_contents()
        assert actual==[x['number'] for x in expected['entries']]
        expect(dialog.locator('[data-receivables-summary]')).to_contain_text(f'{expected["summary"]["count"]}')
        return expected

    choose_business('Vade Test İşletmesi')
    page.get_by_role('button', name='Vade takibi', exact=True).click()
    verify('All')
    expect(dialog.locator('img')).to_have_count(0)
    expect(dialog.get_by_text('<img src=x onerror=alert(1)> Vade Müşterisi', exact=False).first).to_be_visible()
    for filter in ['Overdue','DueToday','Upcoming','Future','Unscheduled']:
        apply(filter)
        expected = verify(filter)
        assert all(x['status']==filter for x in expected['entries'])
    apply('Upcoming')
    expect(row(tomorrow)).to_contain_text('1 gün kaldı')
    expect(row(edge)).to_contain_text('7 gün kaldı')
    apply('DueToday')
    expect(row(current)).to_contain_text('Bugün vadesi geliyor')
    apply('Overdue')
    expect(row(overdue)).to_contain_text('2 gün gecikmiş')
    page.screenshot(path=str(artifacts/'blazor-receivables-desktop.png'), animations='disabled')
    page.set_viewport_size({'width':390,'height':844})
    if page.evaluate('document.documentElement.scrollWidth > innerWidth'):
        print('Vade mobil ölçüleri:', page.evaluate('''() => ({width:innerWidth,scroll:document.documentElement.scrollWidth,
            nodes:[...document.querySelectorAll('body *')].filter(x=>x.getBoundingClientRect().right>innerWidth+1).slice(0,12).map(x=>({tag:x.tagName,cls:x.className,right:x.getBoundingClientRect().right}))})'''), flush=True)
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts/'blazor-receivables-phone.png'), animations='disabled')
    page.set_viewport_size({'width':1440,'height':1000})
    click('Sonraki')
    last = verify('Overdue',50)['entries'][0]
    assert not ui_posts
    click(last['number']+' satışını aç')
    expect(dialog.get_by_role('heading', name=last['number'], exact=True)).to_be_visible()
    click('Tahsilat al')
    dialog.get_by_label('Tahsilat hesabı', exact=True).select_option(cash)
    click('Tahsilatı kaydet')
    expect(dialog.get_by_role('heading', name=last['number'], exact=True)).to_be_visible()
    click('Tamam')
    verify('Overdue')
    expect(dialog.get_by_role('button', name='Önceki', exact=True)).to_be_disabled()
    assert data('Overdue')['totalCount']==50
    click(overdue['number']+' satışını aç')
    expect(dialog.get_by_role('heading', name=overdue['number'], exact=True)).to_be_visible()
    click('Tahsilat al')
    dialog.get_by_label('Tahsilat tutarı (₺)', exact=True).fill('30')
    dialog.get_by_label('Tahsilat hesabı', exact=True).select_option(cash)
    click('Tahsilatı kaydet')
    expect(dialog.get_by_role('heading', name=overdue['number'], exact=True)).to_be_visible()
    click('Tamam')
    verify('Overdue')
    expect(row(overdue)).to_contain_text('₺50,00')
    click(overdue['number']+' için hatırlatma hazırla')
    expect(dialog.get_by_label('Hatırlatma mesajı', exact=True)).to_have_value(re.compile(r'.*50,00 TL.*', re.S))
    click('Pencereyi kapat')
    verify('Overdue')
    click(overdue['number']+' satışını aç')
    click('Ürün iadesi')
    dialog.get_by_label('DUE-SERVICE · Vade Hizmeti · Satır 1', exact=True).fill('0,5')
    dialog.get_by_label('İade nedeni', exact=True).fill('Kalan borcu kapatan iade')
    click('İadeyi kaydet')
    expect(dialog.get_by_role('heading', name=overdue['number'], exact=True)).to_be_visible()
    click('Tamam')
    verify('Overdue')
    expect(row(overdue)).to_have_count(0)
    assert data('Overdue')['selectedAmount']==49
    apply('Future')
    click(future['number']+' satışını aç')
    click('Vade düzenle')
    dialog.get_by_label('Yeni vade tarihi (isteğe bağlı)', exact=True).fill((today-timedelta(days=1)).isoformat())
    dialog.get_by_label('Vade değişiklik nedeni', exact=True).fill('Takip filtresini güncelle')
    click('Vadeyi kaydet')
    expect(dialog.get_by_role('heading', name=future['number'], exact=True)).to_be_visible()
    click('Tamam')
    expect(dialog.get_by_role('heading', name='Bu durumda açık satış yok.', exact=True)).to_be_visible()
    expect(dialog.locator('[data-receivables-selected]')).to_contain_text('0 satış')
    # Failed reads hide stale rows and retry the exact selected filter/page.
    page.route('**/sales/receivables?filter=Upcoming&*', lambda route: route.fulfill(status=503), times=1)
    apply_filter = dialog.get_by_label('Vade durumu', exact=True)
    apply_filter.select_option('Upcoming')
    click('Göster')
    expect(dialog.get_by_role('alert')).to_contain_text('İşlem tamamlanamadı')
    expect(dialog.locator('tbody tr')).to_have_count(0)
    click('Yeniden dene')
    verify('Upcoming')
    # Late GET after Escape must not reopen the list or leak it into another tenant.
    page.evaluate('''() => {window.__dueFetch=window.fetch;window.fetch=async(...args)=>{const response=await window.__dueFetch(...args);
        if(String(args[0]?.url||args[0]).includes('/sales/receivables?'))await new Promise(resolve=>window.__releaseDue=resolve);return response;};}''')
    click('Listeyi yenile')
    page.wait_for_function('() => typeof window.__releaseDue === "function"')
    page.keyboard.press('Escape')
    expect(dialog).to_have_count(0)
    choose_business('Blazor Birinci İşletme')
    page.evaluate('() => {window.__releaseDue();window.fetch=window.__dueFetch;}')
    page.wait_for_timeout(150)
    expect(dialog).to_have_count(0)
    page.get_by_role('button', name='Vade takibi', exact=True).click()
    expect(dialog.locator('[data-receivables-selected]')).to_be_visible()
    expect(dialog.get_by_text('DUE-CUSTOMER', exact=False)).to_have_count(0)
    click('Kapat')
    page.remove_listener('request', track)
    page.get_by_role('button', name='Ürünler', exact=True).click()
