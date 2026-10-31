"""Blazor barcode input plus real ZXing decoding from a synthetic canvas camera."""
from datetime import date
from pathlib import Path
import uuid
from playwright.sync_api import expect


def run(page, base, tenant, artifacts):
    root = base + f'/api/v1/tenants/{tenant}'
    dialog = page.get_by_role('dialog')
    rows = dialog.locator('[data-receipt-line]')
    barcode = dialog.get_by_label('Barkod', exact=True)
    status = dialog.locator('#barcode-status')
    sale_posts = []

    def track(request):
        if request.method == 'POST' and request.url == root + '/sales':
            sale_posts.append(request)
    page.on('request', track)

    def send(method, path, body):
        token = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        response = page.request.fetch(root + path, method=method, data=body, headers={'X-CSRF-TOKEN': token, 'Idempotency-Key': str(uuid.uuid4())})
        assert response.ok, response.text()
        return response.json()

    customer = send('POST', '/parties', {'code': 'BC-CUSTOMER', 'name': 'Barkod Müşterisi', 'isCustomer': True, 'isSupplier': False})
    stock = send('POST', '/products', {'sku': 'BC-STOCK', 'name': 'Barkod Stoklu Ürün', 'barcode': '0000123', 'kind': 'Stock',
        'unitPrice': 120, 'taxRate': 20, 'priceMode': 'TaxInclusive', 'initialStockQuantity': 10, 'initialUnitCost': 50,
        'initialStockDate': date.today().isoformat()})
    camera_product = send('POST', '/products', {'sku': 'BC-CAM', 'name': 'Kamera hizmeti', 'barcode': '4006381333931', 'kind': 'Service', 'unitPrice': 50, 'taxRate': 20, 'priceMode': 'TaxInclusive'})

    def new_form():
        page.get_by_role('button', name='Sepetler', exact=True).click()
        dialog.get_by_role('button', name='Yeni boş satış', exact=True).click()
        dialog.get_by_label('Müşteri', exact=True).select_option(customer['id'])
        expect(dialog.get_by_role('button', name='Satışı kaydet', exact=True)).to_be_enabled()

    def scan(code):
        barcode.fill(code)
        with page.expect_response(lambda response: '/products/by-barcode?' in response.url):
            barcode.press('Enter')
        expect(status).not_to_contain_text('Barkod aranıyor')
        expect(barcode).to_be_enabled()

    def discard():
        dialog.get_by_role('button', name='Vazgeç', exact=True).click()
        expect(dialog).to_have_count(0)

    def stopped():
        assert page.evaluate('window.__blazorStreams.every(s => s.getTracks().every(t => t.readyState === "ended"))')

    page.get_by_role('button', name='Satışlar', exact=True).click()
    new_form()
    scan('0000123')
    expect(rows).to_have_count(1)
    expect(rows.first.get_by_label('Ürün', exact=True)).to_have_value(stock['id'])
    rows.first.get_by_label('Birim satış fiyatı (₺)', exact=True).fill('99')
    rows.first.get_by_label('Satır iskontosu', exact=True).select_option('Percentage')
    rows.first.get_by_label('İskonto değeri', exact=True).fill('10')
    rows.first.get_by_label('İskonto nedeni', exact=True).fill('Okuyucu indirimi')
    scan('0000123')
    expect(rows.first.get_by_label('Miktar', exact=True)).to_have_value('2')
    expect(rows.first.get_by_label('Birim satış fiyatı (₺)', exact=True)).to_have_value('99')
    expect(rows.first.get_by_label('İskonto değeri', exact=True)).to_have_value('10')
    expect(status).to_contain_text('miktar 1 artırıldı')
    rows.first.get_by_label('Miktar', exact=True).fill('12,')
    scan('0000123')
    expect(status).to_contain_text('Miktar artırılamadı')
    expect(rows.first.get_by_label('Miktar', exact=True)).to_have_value('12,')
    rows.first.get_by_label('Miktar', exact=True).fill('2')
    scan('123')
    expect(status).to_contain_text('aktif ürün bulunamadı')
    page.route('**/products/by-barcode?*', lambda route: route.fulfill(status=503), times=1)
    scan('0000123')
    expect(status).to_contain_text('İşlem tamamlanamadı')
    assert not sale_posts
    assert page.request.get(root + f'/products/{stock["id"]}').json()['stockQuantity'] == 10
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    expect(dialog.get_by_role('region', name='Satış satırları')).to_be_visible()
    sold = page.request.get(root + '/sales').json()[0]
    assert sold['totalAmount'] == 178.20 and sold['lines'][0]['quantity'] == 2
    assert page.request.get(root + f'/products/{stock["id"]}').json()['stockQuantity'] == 8
    dialog.get_by_role('button', name='Tamam', exact=True).click()

    new_form()
    scan('0000123')
    dialog.get_by_role('button', name='Satır ekle', exact=True).click()
    rows.nth(1).get_by_label('Ürün', exact=True).select_option(stock['id'])
    rows.nth(1).get_by_label('Birim satış fiyatı (₺)', exact=True).fill('80')
    scan('0000123')
    expect(rows).to_have_count(3)
    expect(rows.nth(1).get_by_label('Birim satış fiyatı (₺)', exact=True)).to_have_value('80')
    # Cards created after opening the form are resolved by API, not just cached options.
    special = send('POST', '/products', {'sku': 'BC-SPECIAL', 'name': '<img src=x onerror=window.__barcodeXss=1>', 'barcode': '+Ab/12?&=#', 'kind': 'Service', 'unitPrice': 12.3456, 'taxRate': 20, 'priceMode': 'TaxExclusive'})
    scan('+Ab/12?&=#')
    expect(rows.nth(3).get_by_label('Ürün', exact=True)).to_have_value(special['id'])
    expect(dialog.locator('img')).to_have_count(0)
    assert page.evaluate('window.__barcodeXss === undefined')
    page.screenshot(path=str(artifacts / 'blazor-barcode-desktop.png'), animations='disabled')
    page.set_viewport_size({'width':390,'height':844})
    dialog.evaluate('(el) => el.scrollTop = 0')
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts / 'blazor-barcode-phone.png'), animations='disabled')
    page.set_viewport_size({'width':1440,'height':1000})
    discard()

    fixture = (Path(__file__).resolve().parents[2] / 'Islek.Tests/Fixtures/barcode-ean13.svg').read_text()
    page.evaluate('''fixture => {
        window.__blazorCameraMode='barcode'; window.__blazorStreams=[];
        window.__blazorOriginalMedia=navigator.mediaDevices.getUserMedia;
        Object.defineProperty(navigator.mediaDevices,'getUserMedia',{configurable:true,value:async constraints=>{
            window.__blazorCameraConstraints=constraints;
            const mode=window.__blazorCameraMode;
            if(mode==='denied')throw new DOMException('Denied','NotAllowedError');
            if(mode==='missing')throw new DOMException('Missing','NotFoundError');
            if(mode==='busy')throw new DOMException('Busy','NotReadableError');
            if(mode==='late')await new Promise(resolve=>window.__releaseBlazorCamera=resolve);
            const canvas=document.createElement('canvas');canvas.width=640;canvas.height=480;
            const ctx=canvas.getContext('2d');ctx.fillStyle='white';ctx.fillRect(0,0,640,480);
            let image;
            if(mode==='barcode'){image=new Image();image.src='data:image/svg+xml;charset=utf-8,'+encodeURIComponent(fixture);await image.decode();ctx.drawImage(image,0,65,640,343);}
            const stream=canvas.captureStream(10);window.__blazorStreams.push(stream);
            const timer=setInterval(()=>{if(image)ctx.drawImage(image,0,65,640,343);else ctx.fillRect(0,0,640,480);},100);
            stream.getTracks().forEach(track=>{const stop=track.stop.bind(track);track.stop=()=>{clearInterval(timer);stop();};});
            return stream;
        }});
    }''', fixture)
    new_form()
    for mode, message in [('denied','Kamera izni verilmedi'),('missing','Kamera bulunamadı'),('busy','Kamera açılamadı')]:
        page.evaluate('mode => window.__blazorCameraMode=mode', mode)
        dialog.get_by_role('button', name='Kamerayla okut', exact=True).click()
        expect(status).to_contain_text(message)
        expect(dialog.locator('#barcode-camera-region')).not_to_be_visible()
    page.evaluate('window.__blazorMedia=navigator.mediaDevices;Object.defineProperty(navigator,"mediaDevices",{configurable:true,value:undefined});')
    dialog.get_by_role('button', name='Kamerayla okut', exact=True).click()
    expect(status).to_contain_text('Kamera bu adreste kullanılamıyor')
    expect(barcode).to_be_enabled()
    page.evaluate('Object.defineProperty(navigator,"mediaDevices",{configurable:true,value:window.__blazorMedia})')
    page.evaluate('window.__blazorCameraMode="barcode"')
    dialog.get_by_role('button', name='Kamerayla okut', exact=True).click()
    expect(rows.first.get_by_label('Ürün', exact=True)).to_have_value(camera_product['id'], timeout=15000)
    expect(dialog.locator('#barcode-camera-region')).not_to_be_visible()
    stopped()
    assert page.evaluate('window.__blazorCameraConstraints.audio === false')
    page.wait_for_timeout(600)
    expect(rows.first.get_by_label('Miktar', exact=True)).to_have_value('1')
    discard()
    new_form()
    page.evaluate('window.__blazorCameraMode="blank"')
    dialog.get_by_role('button', name='Kamerayla okut', exact=True).click()
    expect(status).to_contain_text('Barkodun tamamını')
    dialog.get_by_role('button', name='Kamerayı kapat', exact=True).click()
    stopped()
    page.evaluate('window.__blazorCameraMode="late"')
    old_count = page.evaluate('window.__blazorStreams.length')
    dialog.get_by_role('button', name='Kamerayla okut', exact=True).click()
    page.wait_for_function('() => typeof window.__releaseBlazorCamera === "function"')
    dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
    expect(dialog).to_have_count(0)
    page.evaluate('window.__releaseBlazorCamera()')
    page.wait_for_function('count => window.__blazorStreams.length > count && window.__blazorStreams.every(s => s.getTracks().every(t => t.readyState === "ended"))', arg=old_count)
    new_form()
    page.evaluate('window.__blazorCameraMode="blank"')
    dialog.get_by_role('button', name='Kamerayla okut', exact=True).click()
    expect(status).to_contain_text('Barkodun tamamını')
    page.keyboard.press('Escape')
    expect(dialog).to_have_count(0)
    stopped()
    new_form()
    # A delayed response from a dismissed form cannot populate a fresh cart.
    page.evaluate('''() => {window.__blazorFetch=window.fetch;window.fetch=async(...args)=>{
        const response=await window.__blazorFetch(...args);
        if(String(args[0]?.url || args[0]).includes('/products/by-barcode?'))await new Promise(resolve=>window.__releaseBlazorLookup=resolve);
        return response;};}''')
    barcode.fill('0000123');barcode.press('Enter')
    page.wait_for_function('() => typeof window.__releaseBlazorLookup === "function"')
    expect(dialog.get_by_role('button', name='Satışı kaydet', exact=True)).to_be_disabled()
    dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
    expect(dialog).to_have_count(0)
    new_form()
    page.evaluate('window.__releaseBlazorLookup();window.fetch=window.__blazorFetch;')
    page.wait_for_timeout(150)
    expect(rows).to_have_count(1)
    expect(rows.first.get_by_label('Ürün', exact=True)).to_have_value('')
    # Hidden documents and timeout both stop the shared reader and every track.
    dialog.get_by_role('button', name='Kamerayla okut', exact=True).click()
    expect(status).to_contain_text('Barkodun tamamını')
    page.evaluate('Object.defineProperty(document,"hidden",{configurable:true,value:true});document.dispatchEvent(new Event("visibilitychange"));')
    stopped()
    page.evaluate('delete document.hidden')
    expect(dialog.locator('#barcode-camera-region')).not_to_be_visible()
    page.clock.install()
    dialog.get_by_role('button', name='Kamerayla okut', exact=True).click()
    expect(status).to_contain_text('Barkodun tamamını')
    page.clock.fast_forward(46000)
    expect(status).to_contain_text('Kamera süresi doldu')
    stopped()
    page.clock.resume()
    discard()
    assert len(sale_posts) == 1
    page.evaluate('Object.defineProperty(navigator.mediaDevices,"getUserMedia",{configurable:true,value:window.__blazorOriginalMedia})')
    page.remove_listener('request', track)
    page.get_by_role('button', name='Ürünler', exact=True).click()
