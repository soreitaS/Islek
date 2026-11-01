"""Due-date revisions, snapshot links and browser-native sharing without contacting WhatsApp."""
import re
import uuid
from urllib.parse import urlparse, parse_qs
from playwright.sync_api import expect


def run_focused(browser, base, artifacts):
    from blazor_settlement import run_focused as setup
    setup(browser, base, artifacts, workflow=run)


def run(page, base, tenant, artifacts):
    root = base + f'/api/v1/tenants/{tenant}'
    dialog = page.get_by_role('dialog')
    user = page.request.get(base+'/api/v1/auth/me').json()['userId']
    today = page.request.get(root+'/sales/receivables').json()['today']
    commands = []
    def track(request):
        if request.method == 'POST' and re.search(r'/sales/[^/]+/(due-date|shares|reminder/link)$', request.url):
            commands.append((request.url, request.headers.get('idempotency-key'), request.post_data_json))
    page.on('request', track)
    def post(path, body):
        token = page.request.get(base+'/api/v1/auth/csrf').json()['requestToken']
        result = page.request.post(root+path, data=body, headers={'X-CSRF-TOKEN':token,'Idempotency-Key':str(uuid.uuid4())})
        assert result.ok, result.text()
        return result.json()
    def get(path):
        result = page.request.get(root+path)
        assert result.ok, result.text()
        return result.json()
    customer = post('/parties', {'code':'SH-CUSTOMER','name':'Paylaşım Müşterisi','phone':'+905551234567','isCustomer':True,'isSupplier':False})
    service = post('/products', {'sku':'SH-SERVICE','name':'Paylaşım Hizmeti','kind':'Service','unitPrice':100,'taxRate':0,'priceMode':'TaxInclusive'})
    cash = post('/financial-accounts', {'code':'SH-CASH','name':'Paylaşım Kasası','kind':'Cash','openingDate':'2000-01-01','openingBalance':0})['account']['id']
    def new_sale():
        return post('/sales', {'customerId':customer['id'],'operationDate':today,'reference':'PRIVATE-SHARE-REFERENCE','lines':[
            {'productId':service['id'],'quantity':2,'unitPrice':100,'taxRate':0,'priceMode':'TaxInclusive'}]})
    source = new_sale()
    path = f'/sales/{source["id"]}'
    def click(name):
        dialog.get_by_role('button', name=name, exact=True).click()
    def close():
        click('Pencereyi kapat')
    def detail(sale=source):
        page.get_by_role('button', name='Yenile', exact=True).click()
        page.get_by_role('button', name=sale['number']+' ayrıntıları', exact=True).click()
        expect(dialog.get_by_role('heading', name=sale['number'], exact=True)).to_be_visible()
    def lost(endpoint):
        def handle(route):
            result = route.fetch()
            assert result.ok, result.text()
            route.abort('failed')
        page.route('**'+endpoint, handle, times=1)
    def reload_workspace():
        page.reload()
        page.get_by_role('main').get_by_role('link', name='İşletmelerim', exact=True).click()
        page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
        page.get_by_role('button', name='Satışlar', exact=True).click()
    page.get_by_role('button', name='Satışlar', exact=True).click()
    detail()
    click('Vade düzenle')
    dialog.get_by_label('Vade değişiklik nedeni', exact=True).fill('Aynı vade')
    click('Vadeyi kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('Vade değişmedi')
    assert not commands
    dialog.get_by_label('Yeni vade tarihi (isteğe bağlı)', exact=True).fill('2099-01-15')
    dialog.get_by_label('Vade değişiklik nedeni', exact=True).fill('<svg onload=alert(1)> İlk vade')
    lost(path+'/due-date')
    click('Vadeyi kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
    first = commands[-1]
    assert get(path+'/due-date')['revision'] == 1
    close()
    expect(dialog.get_by_role('heading', name=source['number'], exact=True)).to_be_visible()
    close()
    reload_workspace()
    expect(page.get_by_text('Vade sonucunu kontrol et:', exact=False)).to_be_visible()
    detail()
    click('Vade sonucunu kontrol et')
    click('Kaydı kontrol et / tekrar dene')
    expect(dialog.get_by_role('heading', name=source['number'], exact=True)).to_be_visible()
    assert commands[-1] == first and get(path+'/due-date')['revision'] == 1
    click('Vade düzenle')
    expect(dialog.get_by_text('<svg onload=alert(1)> İlk vade', exact=True)).to_be_visible()
    expect(dialog.locator('svg[onload]')).to_have_count(0)
    dialog.get_by_label('Yeni vade tarihi (isteğe bağlı)', exact=True).fill('2099-02-15')
    dialog.get_by_label('Vade değişiklik nedeni', exact=True).fill('Eski sürüm')
    post(path+'/due-date', {'dueDate':'2099-03-15','expectedRevision':1,'reason':'Diğer oturum'})
    click('Vadeyi kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('başka bir oturumda değişti')
    click('Güncel vade bilgisini yükle')
    expect(dialog.get_by_label('Yeni vade tarihi (isteğe bağlı)', exact=True)).to_have_value('2099-03-15')
    dialog.get_by_label('Yeni vade tarihi (isteğe bağlı)', exact=True).fill('')
    dialog.get_by_label('Vade değişiklik nedeni', exact=True).fill('Vadeyi kaldır')
    click('Vadeyi kaydet')
    expect(dialog.get_by_role('heading', name=source['number'], exact=True)).to_be_visible()
    assert get(path+'/due-date')['dueDate'] is None and get(path+'/due-date')['revision'] == 3
    assert get(path)['remainingAmount'] == 200
    click('Vade düzenle')
    dialog.get_by_label('Yeni vade tarihi (isteğe bağlı)', exact=True).fill('2099-01-01')
    dialog.get_by_label('Vade değişiklik nedeni', exact=True).fill('Depolama testi')
    before = len(commands)
    page.evaluate('''() => {window.__commSet=Storage.prototype.setItem;Storage.prototype.setItem=function(k,v){
        if(k.startsWith('islek.pendingSaleDueDate.'))throw new DOMException('blocked','QuotaExceededError');return window.__commSet.call(this,k,v);};}''')
    click('Vadeyi kaydet')
    expect(dialog.get_by_role('alert')).to_contain_text('tarayıcı oturum depolaması gerekli')
    assert len(commands) == before and get(path+'/due-date')['revision'] == 3
    page.evaluate('() => {Storage.prototype.setItem=window.__commSet;}')
    page.screenshot(path=str(artifacts/'blazor-due-date-desktop.png'), animations='disabled')
    page.set_viewport_size({'width':390,'height':844})
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts/'blazor-due-date-phone.png'), animations='disabled')
    page.set_viewport_size({'width':1440,'height':1000})
    close()
    expect(dialog.get_by_role('heading', name=source['number'], exact=True)).to_be_visible()
    click('Paylaşım bağlantıları')
    lost(path+'/shares')
    click('Paylaşım bağlantısı oluştur')
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
    first = commands[-1]
    close()
    expect(dialog.get_by_role('heading', name=source['number'], exact=True)).to_be_visible()
    click('Paylaşım sonucunu kontrol et')
    expect(dialog.get_by_label('Bağlantı geçerliliği', exact=True)).to_be_disabled()
    click('Önceki bağlantıyı doğrula')
    expect(dialog.get_by_role('button', name='Paylaşım bağlantısı oluştur', exact=True)).to_be_visible()
    assert commands[-1] == first and get(path+'/shares')['totalCount'] == 1
    link = get(path+'/shares')['entries'][0]
    assert link['url'].startswith('https://sales.example.test/s/')
    public = page.context.browser.new_context()
    content = public.request.get(base+link['path'])
    assert content.status == 200 and 'PRIVATE-SHARE-REFERENCE' not in content.text() and 'maliyet' not in content.text().lower()
    post(path+'/due-date', {'dueDate':'2099-04-15','expectedRevision':3,'reason':'Paylaşım sonrası vade'})
    assert '15.04.2099' not in public.request.get(base+link['path']).text()
    page.evaluate('''() => {window.__shareOpen=window.open;window.__opened=[];window.open=(...args)=>{window.__opened.push(args);return null;};
        Object.defineProperty(navigator,'clipboard',{configurable:true,value:{writeText:async text=>{window.__copied=text;}}});}''')
    click('Bağlantıyı kopyala')
    page.wait_for_function('() => Boolean(window.__copied)')
    assert page.evaluate('window.__copied') == link['url']
    click('WhatsApp’ta aç')
    url = page.evaluate('window.__opened.at(-1)[0]')
    assert urlparse(url).netloc == 'web.whatsapp.com' and parse_qs(urlparse(url).query)['phone'] == ['905551234567']
    page.evaluate("() => {Object.defineProperty(navigator,'userAgentData',{configurable:true,value:{mobile:true}});}")
    click('WhatsApp’ta aç')
    assert page.evaluate('window.__opened.at(-1)[0]').startswith('https://wa.me/905551234567?text=')
    page.evaluate('() => {delete navigator.userAgentData;}')
    click('Bağlantıyı iptal et')
    expect(dialog.get_by_text('İptal edilmiş', exact=True)).to_be_visible()
    assert public.request.get(base+link['path']).status == 404
    public.close()
    # More than one page, with local-only fallback when the public address is unavailable.
    for _ in range(26):
        post(path+'/shares', {'days':1})
    click('Bağlantıları yenile')
    expect(dialog.locator('.share-link-list article')).to_have_count(25)
    click('Sonraki')
    expect(dialog.locator('.share-link-list article')).to_have_count(2)
    click('Önceki')
    page.screenshot(path=str(artifacts/'blazor-shares-desktop.png'), animations='disabled')
    close()
    expect(dialog.get_by_role('heading', name=source['number'], exact=True)).to_be_visible()
    def local_only(route):
        response = route.fetch(); body = response.json(); body['publicBaseConfigured'] = False
        for row in body['entries']: row['url'] = None
        route.fulfill(response=response, json=body)
    page.route('**'+path+'/shares?*', local_only, times=1)
    click('Paylaşım bağlantıları')
    expect(dialog.get_by_text('Yayın adresi henüz tanımlı değil.', exact=False)).to_be_visible()
    expect(dialog.get_by_role('button', name='WhatsApp’ta aç', exact=True)).to_have_count(0)
    expect(dialog.get_by_role('button', name='Yerel bağlantıyı kopyala', exact=True).first).to_be_visible()
    close()
    expect(dialog.get_by_role('heading', name=source['number'], exact=True)).to_be_visible()
    def no_reminder_base(route):
        response = route.fetch(); body = response.json(); body['publicBaseConfigured'] = False
        route.fulfill(response=response, json=body)
    page.route('**'+path+'/reminder', no_reminder_base, times=1)
    click('Hatırlatma hazırla')
    expect(dialog.get_by_role('button', name='Güncel satış özeti bağlantısı ekle', exact=True)).to_be_disabled()
    expect(dialog.get_by_role('button', name='WhatsApp’ta aç', exact=True)).to_be_enabled()
    close()
    expect(dialog.get_by_role('heading', name=source['number'], exact=True)).to_be_visible()
    click('Hatırlatma hazırla')
    message = dialog.get_by_label('Hatırlatma mesajı', exact=True)
    expect(message).to_have_value(re.compile(r'.*200,00 TL.*15.04.2099.*', re.S))
    message.fill('Özel hatırlatma mesajım')
    click('Görselle paylaş')
    click('WhatsApp’ı aç')
    assert parse_qs(urlparse(page.evaluate('window.__opened.at(-1)[0]')).query)['text'] == ['Özel hatırlatma mesajım']
    close()
    expect(message).to_have_value('Özel hatırlatma mesajım')
    click('Mesajı kopyala')
    page.wait_for_function("() => window.__copied === 'Özel hatırlatma mesajım'")
    page.evaluate("() => {navigator.clipboard.writeText=async()=>{throw new Error('blocked');};}")
    click('Mesajı kopyala')
    expect(dialog.locator('[data-share-status]')).to_contain_text('Metin seçildi')
    assert message.evaluate('(x)=>x.selectionStart===0 && x.selectionEnd===x.value.length')
    before = get(path+'/shares')['totalCount']
    lost(path+'/reminder/link')
    click('Güncel satış özeti bağlantısı ekle')
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
    assert get(path+'/shares')['totalCount'] == before+1
    post(path+'/payments', {'amount':50,'method':'Cash','accountId':cash,'operationDate':today})
    click('Bağlantı sonucunu kontrol et')
    expect(dialog.get_by_role('alert')).to_contain_text('Alacak bilgileri değişti')
    assert get(path+'/shares')['totalCount'] == before+1
    click('Bilgileri yenile')
    expect(message).to_have_value(re.compile(r'.*150,00 TL.*', re.S))
    message.fill('Kontrollü güncel mesaj')
    click('Güncel satış özeti bağlantısı ekle')
    expect(message).to_have_value(re.compile(r'Kontrollü güncel mesaj.*https://sales.example.test/s/', re.S))
    page.set_viewport_size({'width':390,'height':844})
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts/'blazor-reminder-phone.png'), animations='disabled')
    page.set_viewport_size({'width':1440,'height':1000})
    post(path+'/payments', {'amount':150,'method':'Cash','accountId':cash,'operationDate':today})
    click('Bilgileri yenile')
    expect(dialog.get_by_role('alert')).to_contain_text('açık alacak kalmadığı')
    expect(dialog.get_by_role('button', name='WhatsApp’ta aç', exact=True)).to_have_count(0)
    close()
    expect(dialog.get_by_role('heading', name=source['number'], exact=True)).to_be_visible()
    click('Görsel / PDF paylaş')
    page.evaluate('''() => {Object.defineProperty(navigator,'canShare',{configurable:true,value:()=>true});
        Object.defineProperty(navigator,'share',{configurable:true,value:async data=>{window.__nativeShare={names:data.files.map(f=>f.name),size:data.files[0].size,type:data.files[0].type,text:data.text};
        if(window.__abortShare)throw new DOMException('Canceled','AbortError');}});
        window.__revoke=URL.revokeObjectURL;window.__revoked=[];URL.revokeObjectURL=function(url){window.__revoked.push(url);window.__revoke.call(this,url);};}''')
    click('Görseli hazırla')
    expect(dialog.get_by_role('button', name='WhatsApp / paylaş', exact=True)).to_be_visible(timeout=45000)
    assert page.evaluate('window.__nativeShare === undefined')
    png_url = dialog.get_by_role('link', name='Görseli indir', exact=True).get_attribute('href')
    with page.expect_download() as download:
        dialog.get_by_role('link', name='Görseli indir', exact=True).click()
    assert open(download.value.path(),'rb').read(8) == b'\x89PNG\r\n\x1a\n'
    click('WhatsApp / paylaş')
    page.wait_for_function('() => Boolean(window.__nativeShare)')
    assert page.evaluate('window.__nativeShare.type') == 'image/png' and page.evaluate('window.__nativeShare.size') > 1000
    page.evaluate('window.__abortShare=true')
    click('WhatsApp / paylaş')
    expect(dialog.locator('[data-share-status]')).to_contain_text('Paylaşım iptal edildi')
    click('PDF hazırla')
    expect(dialog.get_by_role('link', name='PDF indir', exact=True)).to_be_visible(timeout=45000)
    assert page.evaluate('url => window.__revoked.includes(url)', png_url)
    with page.expect_download() as download:
        dialog.get_by_role('link', name='PDF indir', exact=True).click()
    assert open(download.value.path(),'rb').read(5) == b'%PDF-'
    pdf_url = dialog.get_by_role('link', name='PDF indir', exact=True).get_attribute('href')
    page.screenshot(path=str(artifacts/'blazor-file-share-desktop.png'), animations='disabled')
    close()
    expect(dialog.get_by_role('heading', name=source['number'], exact=True)).to_be_visible()
    assert page.evaluate('url => window.__revoked.includes(url)', pdf_url)
    # Unsupported browser and export errors leave the download/print fallback available.
    click('Görsel / PDF paylaş')
    page.route('**'+path+'/summary/file/png', lambda route: route.fulfill(status=503), times=1)
    click('Görseli hazırla')
    expect(dialog.get_by_role('alert')).to_contain_text('İşlem tamamlanamadı')
    page.evaluate("() => {Object.defineProperty(navigator,'canShare',{configurable:true,value:()=>false});}")
    click('Görseli hazırla')
    expect(dialog.get_by_role('link', name='Görseli indir', exact=True)).to_be_visible(timeout=45000)
    expect(dialog.get_by_text('Bu tarayıcı dosyayı doğrudan paylaşamıyor.', exact=False)).to_be_visible()
    expect(dialog.get_by_role('button', name='WhatsApp / paylaş', exact=True)).to_have_count(0)
    close()
    expect(dialog.get_by_role('heading', name=source['number'], exact=True)).to_be_visible()
    click('Görsel / PDF paylaş')
    page.evaluate('''() => {window.__fileFetch=window.fetch;window.fetch=async(...args)=>{const response=await window.__fileFetch(...args);
        const url=String(args[0]?.url||args[0]);if(url.includes('/summary/file/png'))await new Promise(resolve=>window.__releaseFile=resolve);return response;};}''')
    click('Görseli hazırla')
    page.wait_for_function('() => typeof window.__releaseFile === "function"', timeout=45000)
    close()
    expect(dialog.get_by_role('heading', name=source['number'], exact=True)).to_be_visible()
    page.evaluate('() => {window.__releaseFile();window.fetch=window.__fileFetch;}')
    page.wait_for_timeout(150)
    expect(dialog.get_by_role('heading', name=source['number'], exact=True)).to_be_visible()
    close()
    # A legacy pending command opened from another sale keeps its original target.
    other = new_sale()
    slot = f'islek.pendingSaleShare.{user}.{tenant}'
    legacy = {'key':str(uuid.uuid4()),'saleId':other['id'],'saleNumber':other['number'],'payload':{'days':7}}
    page.evaluate('args=>sessionStorage.setItem(args.slot,JSON.stringify(args.value))', {'slot':slot,'value':legacy})
    detail()
    click('Paylaşım sonucunu kontrol et')
    expect(dialog.get_by_role('paragraph').filter(has_text=other['number']).first).to_be_visible()
    click('Önceki bağlantıyı doğrula')
    expect(dialog.get_by_role('button', name='Paylaşım bağlantısı oluştur', exact=True)).to_be_visible()
    assert commands[-1][1]==legacy['key'] and commands[-1][0].endswith(f'/sales/{other["id"]}/shares')
    assert get(f'/sales/{other["id"]}/shares')['totalCount']==1
    close()
    expect(dialog.get_by_role('heading', name=source['number'], exact=True)).to_be_visible()
    close()
    assert get(path)['totalAmount'] == 200 and get(path)['remainingAmount'] == 0
    page.evaluate('() => {window.open=window.__shareOpen;URL.revokeObjectURL=window.__revoke;}')
    page.remove_listener('request', track)
    page.get_by_role('button', name='Ürünler', exact=True).click()
