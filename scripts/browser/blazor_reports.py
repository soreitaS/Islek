"""Overview and sales reports: original sale costs, dated returns, paging and scoped links."""
from datetime import date, timedelta
import re
import uuid
from playwright.sync_api import expect


def run_focused(browser, base, artifacts):
    from blazor_settlement import run_focused as setup
    setup(browser, base, artifacts, workflow=run)


def run(page, base, original_tenant, artifacts):
    csrf=page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
    created=page.request.post(base+'/api/v1/tenants',data={'name':'Rapor Test İşletmesi'},headers={'X-CSRF-TOKEN':csrf})
    assert created.ok,created.text()
    tenant=created.json()['tenantId'];root=base+f'/api/v1/tenants/{tenant}'
    today=page.request.get(root+'/sales/receivables').json()['today']
    yesterday=(date.fromisoformat(today)-timedelta(days=1)).isoformat()
    old=(date.fromisoformat(today)-timedelta(days=5)).isoformat()
    tomorrow=(date.fromisoformat(today)+timedelta(days=1)).isoformat()
    dialog=page.get_by_role('dialog')
    def send(method,path,body):
        token=page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
        result=page.request.fetch(root+path,method=method,data=body,headers={'X-CSRF-TOKEN':token,'Idempotency-Key':str(uuid.uuid4())})
        assert result.ok,result.text();return result.json()
    def post(path,body):return send('POST',path,body)
    def get(path):
        result=page.request.get(root+path);assert result.ok,result.text();return result.json()
    def click(name):dialog.get_by_role('button',name=name,exact=True).click()
    def close():click('Pencereyi kapat')
    def choose_business(name):
        page.get_by_role('button',name='İşletmelerim',exact=True).click()
        page.get_by_role('button',name=re.compile(r'İşletmeyi aç\s*:\s*'+re.escape(name))).click()
        page.get_by_role('button',name='Genel bakış',exact=True).click()
    def ready():expect(page.get_by_role('region',name='Kart özeti',exact=True).get_by_text('Yükleniyor',exact=True)).to_have_count(0)
    def product(sku,kind='Service',**extra):return post('/products',dict({'sku':sku,'name':sku+' <img src=x onerror=alert(1)>','kind':kind,'unitPrice':100,'taxRate':0,'priceMode':'TaxExclusive'},**extra))
    def sale(lines,day=today,due=None):return post('/sales',{'customerId':customer['id'],'operationDate':day,'dueDate':due,'lines':lines})
    def part(p,qty,price,tax=0,mode='TaxExclusive',**extra):return dict({'productId':p['id'],'quantity':qty,'unitPrice':price,'taxRate':tax,'priceMode':mode},**extra)
    page.route('**/products/stock-alerts?limit=5',lambda route:route.fulfill(status=503),times=1)
    choose_business('Rapor Test İşletmesi')
    expect(page).to_have_url(base+'/overview');expect(page.get_by_role('alert')).to_contain_text('İşlem tamamlanamadı')
    page.get_by_role('button',name='Yeniden dene',exact=True).click();ready()
    expect(page.get_by_role('heading',name='İlk ürününle başlayalım.',exact=True)).to_be_visible()
    page.get_by_role('button',name='Ürün ekle',exact=True).click()
    dialog.get_by_label('Ürün adı',exact=True).fill('Rapor hizmeti')
    dialog.get_by_label('Ürün kodu',exact=True).fill('REP-SERVICE');dialog.get_by_label('Kart türü',exact=True).select_option('Service')
    dialog.get_by_label('Birim fiyat (₺)',exact=True).fill('50');dialog.get_by_label('KDV oranı (%)',exact=True).fill('0');click('Ürünü kaydet')
    expect(dialog).to_have_count(0);ready();expect(page.get_by_text('Rapor hizmeti',exact=True)).to_be_visible()
    page.get_by_role('button',name='Cari ekle',exact=True).click()
    dialog.get_by_label('Cari adı / unvanı',exact=True).fill('<img src=x onerror=alert(1)> Rapor müşterisi')
    dialog.get_by_label('Cari kodu',exact=True).fill('REP-CUSTOMER');dialog.get_by_label('Müşteri',exact=True).check();click('Cariyi kaydet')
    expect(dialog).to_have_count(0);ready()
    customer=next(x for x in get('/parties?limit=100') if x['code']=='REP-CUSTOMER')
    service=next(x for x in get('/products?limit=100') if x['sku']=='REP-SERVICE')
    p=product('REP-STOCK','Stock',unitPrice=100,taxRate=20,priceMode='TaxInclusive',initialStockQuantity=20,initialUnitCost=30,initialStockDate=old,minimumStockQuantity=25)
    source=sale([part(p,2,100,20,'TaxInclusive',discountKind='Percentage',discountValue=10,discountReason='Özgün iskonto')],yesterday)
    post(f'/sales/{source["id"]}/returns',{'operationDate':today,'reason':'Dönemsel iade','lines':[{'saleLineId':source['lines'][0]['id'],'quantity':1}]})
    sale([part(service,1,50)])
    # Editing the current product price must not replace posted revenue or historical costs.
    current=get(f'/products/{p["id"]}')
    send('PUT',f'/products/{p["id"]}',{'version':current['version'],'name':current['name'],'category':current['category'],'brand':current['brand'],'unitPrice':999,'taxRate':99,'priceMode':'TaxInclusive','reason':'Rapor eski tutarı korumalı'})
    page.get_by_role('button',name='Verileri yenile',exact=True).click();ready()
    page.route('**/reports/sales?*',lambda route:route.fulfill(status=503),times=1)
    page.get_by_role('button',name='Satış raporu',exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('İşlem tamamlanamadı');click('Yeniden dene')
    dialog.get_by_label('Başlangıç tarihi',exact=True).fill(today);dialog.get_by_label('Bitiş tarihi',exact=True).fill(today);click('Göster')
    today_report=get(f'/reports/sales?from={today}&to={today}')
    assert today_report['totals']['netSales']==-25 and today_report['totals']['netCost']==-30 and today_report['totals']['grossProfit']==5 and today_report['totals']['grossMarginPercent'] is None
    expect(dialog.locator('.report-totals')).to_contain_text('-₺25,00');expect(dialog.locator('.report-totals')).to_contain_text('₺5,00')
    click('Tüm tarihler');all_report=get('/reports/sales')
    assert all_report['totals']['netSales']==125 and all_report['totals']['netCost']==30 and all_report['totals']['grossProfit']==95
    expect(dialog.locator('.report-totals')).to_contain_text('₺125,00');expect(dialog.locator('.report-totals')).to_contain_text('₺95,00')
    expect(dialog.locator('img,svg[onload]')).to_have_count(0)
    # More than fifty sold products: totals must cover every page, not just rendered rows.
    extras=[product(f'REP-EXTRA-{i:02}') for i in range(50)]
    sale([part(x,1,1) for x in extras])
    click('Tüm tarihler');expect(dialog.locator('.statement-pagination')).to_contain_text('52 ürün')
    expect(dialog.locator('.report-totals')).to_contain_text('₺175,00')
    click('Sonraki');expect(dialog.locator('.statement-pagination')).to_contain_text('51–52')
    expect(dialog.locator('.report-totals')).to_contain_text('₺175,00')
    dialog.get_by_label('Başlangıç tarihi',exact=True).fill(tomorrow);dialog.get_by_label('Bitiş tarihi',exact=True).fill(today);click('Göster')
    expect(dialog.get_by_role('alert')).to_contain_text('Geçerli tarih aralığı')
    click('Tüm tarihler');dialog.get_by_label('Başlangıç tarihi',exact=True).fill(tomorrow);click('Göster')
    expect(dialog.get_by_text('Bu tarih aralığında satış veya iade yok.',exact=True)).to_be_visible()
    close()
    page.get_by_role('button',name='Satışlar',exact=True).click();page.get_by_role('button',name='Satış raporu',exact=True).click()
    click('Tüm tarihler');expect(dialog.locator('.statement-pagination')).to_contain_text('52 ürün')
    page.screenshot(path=str(artifacts/'blazor-sales-report-desktop.png'),animations='disabled')
    page.set_viewport_size({'width':390,'height':844});assert page.evaluate('document.documentElement.scrollWidth<=innerWidth')
    page.screenshot(path=str(artifacts/'blazor-sales-report-phone.png'),animations='disabled');page.set_viewport_size({'width':1440,'height':1000});close()
    expect(page.get_by_role('button',name='Diğer satış işlemleri',exact=True)).to_have_count(0)
    for i in range(60):product(f'UNUSED-{i:02}')
    late=product('Z-LATE-STOCK','Stock')
    for i in range(101):post('/parties',{'code':f'COUNT-{i:03}','name':f'Çift rollü cari {i}','isCustomer':True,'isSupplier':True})
    overdue=sale([part(service,1,11)],yesterday,yesterday)
    sale([part(service,1,12)],today,today)
    sale([part(service,1,13)],today,(date.fromisoformat(today)+timedelta(days=3)).isoformat())
    sale([part(service,1,14)],today,(date.fromisoformat(today)+timedelta(days=10)).isoformat())
    sale([part(service,1,15)])
    page.get_by_role('button',name='Genel bakış',exact=True).click();ready()
    counts=get('/overview/card-counts')
    assert counts=={'productCount':113,'partyCount':102,'customerCount':102,'supplierCount':101},counts
    summary=page.get_by_role('region',name='Kart özeti',exact=True)
    for label,key in [('Ürün kartları','productCount'),('Müşteri kartları','customerCount'),('Tedarikçi kartları','supplierCount')]:
        expect(summary.get_by_role('article',name=label,exact=True).locator('strong')).to_have_text(str(counts[key]))
    expect(page.get_by_text('Adetler tüm kayıtlı kartları kapsar. Bir cari hem müşteri hem tedarikçi olabilir.',exact=True)).to_be_visible()
    page.route('**/overview/card-counts',lambda route:route.fulfill(status=503),times=1)
    page.get_by_role('button',name='Verileri yenile',exact=True).click()
    expect(page.get_by_role('alert')).to_contain_text('İşlem tamamlanamadı')
    expect(summary.locator('strong')).to_have_text(['—','—','—'])
    page.get_by_role('button',name='Yeniden dene',exact=True).click();ready()
    expect(summary.get_by_role('article',name='Ürün kartları',exact=True).locator('strong')).to_have_text('113')
    alerts=get('/products/stock-alerts?limit=5');assert alerts['lowCount']==1 and alerts['outOfStockCount']==1
    expect(page.get_by_role('region',name='Stok uyarıları',exact=True)).to_contain_text(late['sku'])
    page.get_by_role('button',name=re.compile('ürün azalıyor')).click()
    expect(dialog.get_by_label('Stok durumu',exact=True)).to_have_value('Low')
    expect(dialog.locator('strong').filter(has_text='REP-STOCK')).to_be_visible();close()
    page.get_by_role('button',name='Z-LATE-STOCK stok ayrıntıları',exact=True).click()
    expect(dialog.get_by_role('button',name='Stok sayımı',exact=True)).to_be_visible();close()
    due=page.get_by_role('region',name='Vade özeti',exact=True)
    due.get_by_role('button',name=re.compile('^Geciken')).click()
    expect(dialog.get_by_label('Vade durumu',exact=True)).to_have_value('Overdue')
    expect(dialog.get_by_text(overdue['number'],exact=True)).to_be_visible();close()
    due.get_by_role('button',name=re.compile('^Önümüzdeki 7 gün')).click()
    expect(dialog.get_by_label('Vade durumu',exact=True)).to_have_value('Upcoming');close()
    page.get_by_role('button',name='Dönem özeti',exact=True).click()
    expect(dialog.get_by_role('region',name='Dönem sonucu',exact=True)).to_be_visible();close()
    page.screenshot(path=str(artifacts/'blazor-overview-desktop.png'),animations='disabled')
    page.set_viewport_size({'width':390,'height':844});assert page.evaluate('document.documentElement.scrollWidth<=innerWidth')
    page.screenshot(path=str(artifacts/'blazor-overview-phone.png'),animations='disabled');page.set_viewport_size({'width':1440,'height':1000})
    page.get_by_role('button',name='Tüm ürünler',exact=True).click();expect(page).to_have_url(base+'/products')
    page.get_by_role('button',name='Genel bakış',exact=True).click();ready()
    # A held overview response must not reveal the prior tenant after navigation.
    page.evaluate('''()=>{window.__overviewFetch=window.fetch;window.__holdOverview=true;window.fetch=async(...args)=>{const response=await window.__overviewFetch(...args);if(window.__holdOverview&&String(args[0]?.url||args[0]).includes('/overview/card-counts')){window.__holdOverview=false;await new Promise(resolve=>window.__releaseOverview=resolve);}return response;};}''')
    page.get_by_role('button',name='Verileri yenile',exact=True).click();page.wait_for_function('()=>typeof window.__releaseOverview==="function"')
    choose_business('Blazor Birinci İşletme')
    page.evaluate('()=>{window.__releaseOverview();window.fetch=window.__overviewFetch;}');ready()
    expect(page.get_by_role('region',name='Kart özeti',exact=True).locator('strong')).to_have_text(['0','0','0'])
    expect(page.get_by_text('Z-LATE-STOCK',exact=False)).to_have_count(0)
    assert page.request.get(base+f'/api/v1/tenants/{original_tenant}/sales/{source["id"]}').status==404
    page.get_by_role('button',name='Ürünler',exact=True).click()
