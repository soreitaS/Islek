"""Run through smoke-ui.py --blazor-only: real browser/API/temporary PostgreSQL."""
from datetime import date
import re
import uuid
from playwright.sync_api import expect


def run(browser, base, artifacts):
    context = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR')
    page = context.new_page()
    errors = []
    page.on('pageerror', lambda error: errors.append(str(error)))
    page.on('console', lambda message: errors.append(message.text) if message.type == 'error' and
            ('Content Security Policy' in message.text or 'Unhandled exception' in message.text) else None)
    business_requests = []
    page.on('request', lambda request: business_requests.append(request.url) if '/products?' in request.url else None)
    password = 'PilotPassword123!'
    email = f'blazor-{uuid.uuid4().hex}@example.test'
    page.goto(base + '/products')
    try:
        expect(page.get_by_role('heading', name='Giriş gerekli')).to_be_visible(timeout=30000)
    except AssertionError:
        print('Blazor başlangıç hataları:', errors, page.locator('body').inner_text(), flush=True)
        raise
    assert not business_requests, 'İşletme seçilmeden ürün isteği gönderildi.'
    assert "'wasm-unsafe-eval'" in page.request.get(base + '/login').headers['content-security-policy']
    assert "'wasm-unsafe-eval'" in page.request.get(base).headers['content-security-policy']
    assert 'wasm-unsafe-eval' not in page.request.get(base+'/api/v1/auth/csrf').headers['content-security-policy']
    # The API's fallback authorization policy may challenge an anonymous unknown path.
    assert page.request.get(base + '/api/v1/not-a-route').status in (401, 404)
    assert page.request.get(base + '/missing.js').status in (401, 404)
    assert page.request.get(base + '/api/v1/tenants', headers={}).status == 401

    page.goto(base + '/login')
    expect(page.locator('.auth-story')).to_be_visible()
    page.screenshot(path=str(artifacts / 'blazor-login-desktop.png'), full_page=True, animations='disabled')
    page.set_viewport_size({'width': 390, 'height': 844})
    expect(page.locator('.auth-story')).to_be_hidden()
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts / 'blazor-login-phone.png'), full_page=True, animations='disabled')
    page.set_viewport_size({'width': 1440, 'height': 1000})
    page.goto(base + '/register')
    page.get_by_label('Adınız soyadınız', exact=True).fill('Blazor İşletme Sahibi')
    page.get_by_label('E-posta adresi', exact=True).fill(email)
    page.get_by_label('Parola', exact=True).fill(password)
    page.get_by_role('button', name='Hesabımı oluştur', exact=True).click()
    expect(page.get_by_text('Hesabınız oluşturuldu. E-posta ve parolanızla giriş yapabilirsiniz.', exact=True)).to_be_visible()
    page.get_by_role('main').get_by_role('link', name='Giriş yap', exact=True).last.click()
    page.get_by_label('E-posta adresi', exact=True).fill(email)
    page.get_by_label('Parola', exact=True).fill(password)
    page.get_by_role('button', name='Giriş yap', exact=True).click()
    expect(page.get_by_role('heading', name='İşine bir yer açalım.', exact=True)).to_be_visible()
    assert page.request.get(base + '/api/v1/not-a-route').status == 404
    assert page.request.get(base + '/missing.js').status == 404
    assert not business_requests
    page.get_by_label('İşletme adı', exact=True).fill('Blazor Birinci İşletme')
    page.get_by_role('button', name='İşletme oluştur', exact=True).click()
    expect(page.get_by_role('heading', name='Ürünler', exact=True)).to_be_visible()
    expect(page.get_by_role('heading', name='Henüz bir ürün kartın yok.', exact=True)).to_be_visible()
    tenants = page.request.get(base + '/api/v1/tenants').json()
    first = tenants[0]['tenantId']

    # Old hash bookmarks may restore only a preference validated against current memberships.
    user_id=page.request.get(base+'/api/v1/auth/me').json()['userId']
    preference=f'islek.tenant.{user_id}'
    page.evaluate('args=>sessionStorage.setItem(args.key,args.id)',{'key':preference,'id':first})
    page.goto(base+'/#products')
    expect(page).to_have_url(base+'/products')
    expect(page.get_by_role('heading',name='Ürünler',exact=True)).to_be_visible()
    before=len(business_requests)
    page.evaluate('args=>sessionStorage.setItem(args.key,args.id)',{'key':preference,'id':str(uuid.uuid4())})
    page.goto(base+'/#sales')
    expect(page).to_have_url(base+'/tenants')
    assert len(business_requests)==before
    page.get_by_role('button',name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
    page.evaluate('key=>sessionStorage.removeItem(key)',preference)

    def post(path, body):
        token = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        result = page.request.post(base + path, data=body, headers={'X-CSRF-TOKEN': token})
        assert result.ok, result.text()
        return result.json() if result.status != 204 else None

    # Real CSRF protection is still enforced in the shared API.
    assert page.request.post(base + '/api/v1/tenants', data={'name': 'CSRF denied'}).status == 400
    page.get_by_role('button', name='Ürün ekle', exact=True).click()
    expect(page.get_by_role('dialog')).to_be_visible()
    page.get_by_label('Ürün adı', exact=True).fill('Blazor Stoklu Ürün')
    page.get_by_label('Ürün kodu', exact=True).fill('BZ-001')
    page.get_by_label('Birim fiyat (₺)', exact=True).fill('123.4567')
    page.get_by_label('Başlangıç stok miktarı', exact=True).fill('10.5')
    page.get_by_label('Başlangıç stok miktarı', exact=True).press('Tab')
    page.get_by_label('KDV hariç birim maliyet (₺)', exact=True).fill('60.1250')
    page.get_by_label('Başlangıç stok tarihi', exact=True).fill(date.today().isoformat())
    page.get_by_role('button', name='Ürünü kaydet', exact=True).click()
    expect(page.get_by_text('Ürün kaydedildi.', exact=True)).to_be_visible()
    expect(page.locator('.price-cell').first).to_contain_text('₺123,4567')
    expect(page.locator('.name-cell').first).to_contain_text('Stok: 10,5 Adet')
    products = page.request.get(base + f'/api/v1/tenants/{first}/products').json()
    assert len(products) == 1 and products[0]['stockQuantity'] == 10.5 and products[0]['unitPrice'] == 123.4567

    # Switching stock -> service clears stock fields in the serialized request.
    page.get_by_role('button', name='Ürün ekle', exact=True).click()
    malicious = '<img src=x onerror="window.__blazor_xss=1">'
    page.get_by_label('Ürün adı', exact=True).fill(malicious)
    page.get_by_label('Ürün kodu', exact=True).fill('BZ-002')
    page.get_by_label('Başlangıç stok miktarı', exact=True).fill('3')
    page.get_by_label('Kart türü', exact=True).select_option('Service')
    expect(page.get_by_label('Başlangıç stok miktarı', exact=True)).to_have_count(0)
    page.get_by_role('button', name='Ürünü kaydet', exact=True).click()
    expect(page.get_by_text(malicious, exact=True)).to_be_visible()
    assert page.locator('table img').count() == 0
    assert page.evaluate('window.__blazor_xss === undefined')
    page.get_by_label('Ürün ara', exact=True).fill('BZ-001')
    expect(page.locator('tbody tr')).to_have_count(1)
    page.get_by_label('Ürün ara', exact=True).fill('')

    page.get_by_role('button', name='Hizmetler', exact=True).click()
    expect(page.locator('tbody tr')).to_have_count(1)
    expect(page.get_by_text(malicious, exact=True)).to_be_visible()
    page.get_by_role('button', name='Ürünler', exact=True).last.click()
    expect(page.locator('tbody tr')).to_have_count(1)
    page.get_by_role('button', name='Aktif kartlar', exact=True).click()
    page.get_by_role('button', name='Blazor Stoklu Ürün ayrıntıları', exact=True).click()
    expect(page.get_by_role('dialog')).to_be_visible()
    expect(page.get_by_role('dialog')).to_contain_text('10,5 Adet')
    page.keyboard.press('Escape')
    expect(page.get_by_role('dialog')).to_have_count(0)

    # A reload restores only the authenticated user; tenant data stays gated until selection.
    before = len(business_requests)
    page.reload()
    expect(page.get_by_role('heading', name='İşletmenizi seçin', exact=True)).to_be_visible(timeout=30000)
    assert len(business_requests) == before
    page.get_by_role('main').get_by_role('link', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name='Yeni işletme', exact=True).click()
    page.get_by_label('İşletme adı', exact=True).fill('Blazor İkinci İşletme')
    page.get_by_role('button', name='İşletme oluştur', exact=True).click()
    expect(page.get_by_role('heading', name='Henüz bir ürün kartın yok.', exact=True)).to_be_visible()
    expect(page.get_by_text('Blazor Stoklu Ürün', exact=True)).to_have_count(0)
    page.get_by_role('button', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
    expect(page.get_by_text('Blazor Stoklu Ürün', exact=True)).to_be_visible()
    page.set_viewport_size({'width': 390, 'height': 844})
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts / 'blazor-products-phone.png'), full_page=True, animations='disabled')
    page.get_by_role('button', name='Ana menüyü aç', exact=True).click()
    expect(page.locator('.workspace')).to_have_class('workspace menu-open')
    page.screenshot(path=str(artifacts / 'blazor-menu-phone.png'), full_page=True, animations='disabled')
    page.get_by_role('button', name='Menüyü kapat', exact=True).click(position={'x': 370, 'y': 100})
    expect(page.locator('.workspace')).to_have_class(re.compile(r'workspace\s*'))
    page.get_by_role('button', name='Ürün ekle', exact=True).click()
    expect(page.get_by_role('dialog')).to_be_visible()
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts / 'blazor-product-form-phone.png'), full_page=True, animations='disabled')
    page.get_by_role('button', name='Vazgeç', exact=True).click()
    expect(page.get_by_role('dialog')).to_have_count(0)
    page.set_viewport_size({'width': 1440, 'height': 1000})
    page.screenshot(path=str(artifacts / 'blazor-products-desktop.png'), full_page=True, animations='disabled')

    # Existing UI and Blazor share CSS and the same layout dimensions/colors.
    reference = context.new_page()
    reference.goto(base)
    reference.locator('.tenant-card').filter(has_text='Blazor Birinci İşletme').click()
    reference.get_by_role('button', name='Ürünler', exact=True).first.click()
    expect(reference.get_by_text('Blazor Stoklu Ürün', exact=True)).to_be_visible()
    def design(page):
        return page.evaluate('''() => {
            const side = document.querySelector('.sidebar'), top = document.querySelector('.topbar');
            return { sidebarWidth: side.getBoundingClientRect().width, sidebarColor: getComputedStyle(side).backgroundColor,
              topbarHeight: top.getBoundingClientRect().height, canvas: getComputedStyle(document.documentElement).backgroundColor,
              mainLeft: document.querySelector('.main').getBoundingClientRect().left,
              buttonColor: getComputedStyle(document.querySelector('.heading-actions .button:not(.secondary)')).backgroundColor };
        }''')
    assert design(page) == design(reference), (design(page), design(reference))
    reference.screenshot(path=str(artifacts / 'legacy-products-reference.png'), full_page=True, animations='disabled')
    reference.close()
    page.get_by_role('button', name='Ürün ekle', exact=True).click()
    expect(page.get_by_role('dialog')).to_be_visible()
    page.screenshot(path=str(artifacts / 'blazor-product-form-desktop.png'), full_page=True, animations='disabled')
    page.keyboard.press('Escape')
    expect(page.get_by_role('dialog')).to_have_count(0)

    from blazor_products import run as product_management
    product_management(page, base, first, artifacts)

    from blazor_stock import run as stock_management
    stock_management(page, base, first, artifacts)

    from blazor_csv import run as csv_management
    csv_management(page, base, first, artifacts)

    from blazor_parties import run as party_management
    party_management(page, base, first, artifacts)

    from blazor_statement import run as statement_management
    statement_management(page, base, first, artifacts)

    from blazor_openings import run as opening_management
    opening_management(page, base, first, artifacts)

    from blazor_collections import run as collection_management
    collection_management(page, base, first, artifacts)

    from blazor_sales import run as sale_management
    sale_fixture = sale_management(page, base, first, artifacts)

    from blazor_drafts import run as draft_management
    draft_management(page, base, first, artifacts)

    from blazor_barcode import run as barcode_management
    barcode_management(page, base, first, artifacts)

    from blazor_memory import run as memory_management
    memory_management(page, base, first, artifacts)

    from blazor_settlement import run as settlement_management
    settlement_management(page, base, first, artifacts)

    from blazor_sharing import run as sharing_management
    sharing_management(page, base, first, artifacts)

    from blazor_receivables import run as receivables_management
    receivables_management(page, base, first, artifacts)

    from blazor_receipts import run as receipt_management
    receipt_management(page, base, first, artifacts)

    from blazor_supplier_payments import run as supplier_payments_management
    supplier_payments_management(page, base, first, artifacts)

    from blazor_purchase_returns import run as purchase_returns_management
    purchase_returns_management(page, base, first, artifacts)

    from blazor_supplier_refunds import run as supplier_refunds_management
    supplier_refunds_management(page, base, first, artifacts)

    from blazor_accounts import run as accounts_management
    accounts_management(page, base, first, artifacts)

    from blazor_expenses import run as expenses_management
    expenses_management(page, base, first, artifacts)

    from blazor_reports import run as reports_management
    reports_management(page, base, first, artifacts)

    from blazor_members import run as members_management
    members_management(page, base, first, artifacts)

    # Employee sees products, never an owner action. Revocation clears the visible catalog.
    staff_context = browser.new_context(locale='tr-TR')
    staff = staff_context.new_page()
    staff.on('pageerror', lambda error: errors.append(str(error)))
    staff_email = f'blazor-staff-{uuid.uuid4().hex}@example.test'
    staff.goto(base + '/login')
    expect(staff.get_by_role('heading', name='Yeniden merhaba.', exact=True)).to_be_visible(timeout=30000)
    csrf = staff.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
    registration = staff.request.post(base + '/api/v1/auth/register', data={'displayName': 'Çalışan', 'email': staff_email, 'password': password}, headers={'X-CSRF-TOKEN': csrf})
    assert registration.status == 201, registration.text()
    member = post(f'/api/v1/tenants/{first}/memberships', {'userId': registration.json()['userId']})
    staff.get_by_label('E-posta adresi', exact=True).fill(staff_email)
    staff.get_by_label('Parola', exact=True).fill(password)
    staff.get_by_role('button', name='Giriş yap', exact=True).click()
    staff.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
    expect(staff.get_by_text('Blazor Stoklu Ürün', exact=True)).to_be_visible()
    expect(staff.get_by_role('button', name='Ürün ekle', exact=True)).to_have_count(0)
    expect(staff.get_by_role('button', name='CSV içe aktar', exact=True)).to_have_count(0)
    expect(staff.get_by_role('button', name='CSV dışa aktar', exact=True)).to_have_count(0)
    expect(staff.get_by_role('button', name='CSV aktarımı', exact=True)).to_have_count(0)
    assert staff.request.get(base + f'/api/v1/tenants/{first}/card-exports/products').status == 403
    token = staff.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
    assert staff.request.post(base + f'/api/v1/tenants/{first}/card-imports/products/preview', headers={'X-CSRF-TOKEN': token}, data={'csv': 'Kod;Ad\n'}).status == 403
    staff.get_by_role('button', name='Blazor Stoklu Ürün ayrıntıları', exact=True).click()
    expect(staff.get_by_role('dialog').get_by_role('button', name='Kartı ve fiyatı düzenle', exact=True)).to_have_count(0)
    expect(staff.get_by_role('dialog').get_by_role('button', name='Stok hareketleri', exact=True)).to_have_count(0)
    expect(staff.get_by_role('dialog').get_by_role('button', name='Stok sayımı', exact=True)).to_have_count(0)
    staff.get_by_role('dialog').get_by_role('button', name='Tamam', exact=True).click()
    staff.get_by_role('button', name='Cariler', exact=True).click()
    expect(staff.get_by_role('button', name='Cari ekle', exact=True)).to_have_count(0)
    expect(staff.get_by_role('button', name='CSV içe aktar', exact=True)).to_have_count(0)
    staff.get_by_role('button', name='İĞDIR Çınar İletişim ayrıntıları', exact=True).click()
    expect(staff.get_by_role('dialog').get_by_role('button', name='İletişim bilgilerini düzenle', exact=True)).to_have_count(0)
    expect(staff.get_by_role('dialog').get_by_role('button', name='Cari ekstre', exact=True)).to_have_count(0)
    expect(staff.get_by_role('dialog').get_by_role('button', name='Devir bakiyesi', exact=True)).to_have_count(0)
    expect(staff.get_by_role('dialog').get_by_role('button', name='Toplu tahsilat', exact=True)).to_have_count(0)
    party_id = next(p['id'] for p in page.request.get(base + f'/api/v1/tenants/{first}/parties?limit=100').json() if p['code'] == 'P-PRIMARY')
    assert staff.request.get(base + f'/api/v1/tenants/{first}/parties/{party_id}/statement').status == 403
    assert staff.request.get(base + f'/api/v1/tenants/{first}/parties/{party_id}/opening-balances').status == 403
    assert staff.request.get(base + f'/api/v1/tenants/{first}/parties/{party_id}/collections/open-items').status == 403
    staff.get_by_role('dialog').get_by_role('button', name='Tamam', exact=True).click()
    overview_reads=[]
    def track_overview(request):
        if '/reports/' in request.url or '/sales/receivables' in request.url: overview_reads.append(request.url)
    staff.on('request',track_overview)
    staff.get_by_role('button',name='Genel bakış',exact=True).click()
    expect(staff.get_by_role('heading',name=re.compile('Merhaba,'))).to_be_visible()
    expect(staff.get_by_role('region',name='Kart özeti',exact=True).get_by_text('Yükleniyor',exact=True)).to_have_count(0)
    for label in ['Satış raporu','Dönem özeti','Vade takibi','Ürün ekle','Cari ekle','Yeni satış']:
        expect(staff.get_by_role('button',name=label,exact=True)).to_have_count(0)
    expect(staff.get_by_role('region',name='Vade özeti',exact=True)).to_have_count(0)
    assert not overview_reads,overview_reads
    assert staff.request.get(base+f'/api/v1/tenants/{first}/reports/sales').status==403
    staff.remove_listener('request',track_overview)
    staff.get_by_role('button',name='Ürünleri gör',exact=True).click()
    staff.get_by_role('button',name='Cariler',exact=True).click()
    from blazor_sales import cashier as cashier_sales
    cashier_sales(page, staff, base, first, member, sale_fixture)
    token = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
    assert page.request.delete(base + f'/api/v1/tenants/{first}/memberships/{member["id"]}', headers={'X-CSRF-TOKEN': token}).status == 204
    staff.get_by_role('button', name='Yenile', exact=True).click()
    expect(staff.get_by_role('heading', name='İşletmenizi seçin', exact=True)).to_be_visible()
    expect(staff.get_by_text('İĞDIR Çınar İletişim', exact=True)).to_have_count(0)
    staff_context.close()

    # Overview and the final team module both stay in Blazor.
    page.get_by_role('button', name='Genel bakış', exact=True).click()
    expect(page.locator('.tenant-switch')).to_contain_text('Blazor Birinci İşletme')
    expect(page.get_by_role('heading', name=re.compile('Merhaba,'))).to_be_visible()
    expect(page).to_have_url(base+'/overview')
    page.get_by_role('button',name='Ekip',exact=True).click()
    expect(page.locator('.tenant-switch')).to_contain_text('Blazor Birinci İşletme')
    expect(page.get_by_role('heading',name='Ekip',exact=True)).to_be_visible()
    expect(page).to_have_url(base+'/members')
    page.goto(base + '/tenants')
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
    expect(page.get_by_text('Blazor Stoklu Ürün', exact=True)).to_be_visible()

    # Logout in the existing UI/API invalidates the Blazor session on the next request.
    post('/api/v1/auth/logout', {})
    page.get_by_role('button', name='Yenile', exact=True).click()
    expect(page.get_by_role('heading', name='Giriş gerekli', exact=True)).to_be_visible()
    expect(page.get_by_text('Blazor Stoklu Ürün', exact=True)).to_have_count(0)
    page.goto(base)
    expect(page.get_by_role('heading', name='Yeniden merhaba.', exact=True)).to_be_visible()
    assert not errors, errors
    context.close()
