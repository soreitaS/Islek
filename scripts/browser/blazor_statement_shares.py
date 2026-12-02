"""Share a live statement from the owner dialog and view its pages anonymously."""
from datetime import date, timedelta
from urllib.parse import parse_qs, urlparse
import uuid

from playwright.sync_api import expect


def run_focused(browser, base, artifacts):
    from blazor_settlement import run_focused as setup
    setup(browser, base, artifacts, workflow=run)


def run(page, base, tenant, artifacts):
    root = base + f'/api/v1/tenants/{tenant}'
    dialog = page.get_by_role('dialog')
    today = date.fromisoformat(page.request.get(root + '/sales/receivables').json()['today'])
    yesterday = (today - timedelta(days=1)).isoformat()

    def post(path, payload):
        csrf = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        response = page.request.post(root + path, data=payload,
            headers={'X-CSRF-TOKEN': csrf, 'Idempotency-Key': str(uuid.uuid4())})
        assert response.ok, response.text()
        return response.json()

    party = post('/parties', {'code': 'C-EXTRE-PRIVATE', 'name': 'Ekstre alıcısı', 'phone': '+905551234567',
        'isCustomer': True, 'isSupplier': False})
    party_root = f'/parties/{party["id"]}'
    shares_root = root + party_root + '/statement-shares'
    for revision in range(51):
        post(party_root + '/opening-balances', {'side': 'Customer', 'balance': revision + 1,
            'operationDate': yesterday,
            'expectedRevision': revision, 'reason': 'PRIVATE-STATEMENT-REFERENCE'})
    service = post('/products', {'sku': 'EXTRE-SERVICE', 'name': 'Ekstre hizmeti', 'kind': 'Service', 'unitPrice': 1,
        'taxRate': 0, 'priceMode': 'TaxInclusive'})
    post('/sales', {'customerId': party['id'], 'operationDate': today.isoformat(), 'lines': [
        {'productId': service['id'], 'quantity': 1, 'unitPrice': 1, 'taxRate': 0, 'priceMode': 'TaxInclusive'}]})

    def click(name):
        dialog.get_by_role('button', name=name, exact=True).click()

    page.get_by_role('button', name='Cariler', exact=True).click()
    page.get_by_role('button', name='Ekstre alıcısı ayrıntıları', exact=True).click()
    click('Cari ekstre')
    for name in ('Başlangıç tarihi', 'Bitiş tarihi'):
        dialog.get_by_label(name, exact=True).fill(yesterday)
    click('Göster')
    click('Paylaşım bağlantıları')
    expect(dialog.get_by_role('heading', name='Ekstre paylaşım bağlantıları')).to_be_visible()
    for name in ('Başlangıç tarihi', 'Bitiş tarihi'):
        expect(dialog.get_by_label(name, exact=True)).to_have_value(yesterday)
    click('Ekstre bağlantısı oluştur')
    input_link = dialog.get_by_label('Ekstre bağlantısı', exact=True)
    expect(input_link).to_be_visible()
    share_url = input_link.input_value()
    recipient_path = urlparse(share_url).path
    assert urlparse(share_url).netloc == 'sales.example.test'
    assert recipient_path.startswith('/e/')

    page.evaluate('''() => {window.__opened=[];window.open=(...args)=>{window.__opened.push(args);return null;};
        Object.defineProperty(navigator,'clipboard',{configurable:true,value:{writeText:async text=>{window.__copied=text;}}});}''')
    click('Bağlantıyı kopyala')
    page.wait_for_function('() => Boolean(window.__copied)')
    assert page.evaluate('window.__copied') == share_url
    click('WhatsApp’ta aç')
    desktop = urlparse(page.evaluate('window.__opened.at(-1)[0]'))
    assert desktop.netloc == 'web.whatsapp.com' and parse_qs(desktop.query)['phone'] == ['905551234567']
    assert share_url in parse_qs(desktop.query)['text'][0]
    page.set_viewport_size({'width': 390, 'height': 850})
    page.evaluate("() => {Object.defineProperty(navigator,'userAgentData',{configurable:true,value:{mobile:true}});}")
    click('WhatsApp’ta aç')
    assert page.evaluate('window.__opened.at(-1)[0]').startswith('https://wa.me/905551234567?text=')
    assert dialog.evaluate('(el) => el.scrollWidth <= el.clientWidth + 1')
    page.screenshot(path=str(artifacts / 'blazor-statement-shares-phone.png'), animations='disabled')
    page.set_viewport_size({'width': 1440, 'height': 1000})

    context = page.context.browser.new_context(viewport={'width': 320, 'height': 850})
    try:
        recipient = context.new_page()
        response = recipient.goto(base + recipient_path)
        assert response.status == 200 and 'no-store' in response.headers['cache-control']
        expect(recipient.get_by_role('heading', name='Cari ekstre', exact=True)).to_be_visible()
        expect(recipient.get_by_role('region', name='Bugünkü bakiye', exact=False)).to_contain_text('52,00 TL')
        expect(recipient.get_by_role('region', name='Dönem özeti')).to_contain_text('51,00 TL')
        expect(recipient.get_by_text('Son hesaplama', exact=False)).to_contain_text('Türkiye saati')
        expect(recipient.locator('tbody tr')).to_have_count(50)
        assert 'PRIVATE-STATEMENT-REFERENCE' not in recipient.content() and 'C-EXTRE-PRIVATE' not in recipient.content()
        assert recipient_path[3:] not in recipient.content()
        assert recipient.evaluate('document.documentElement.scrollWidth <= innerWidth')
        expect(recipient.get_by_role('link', name='Önceki sayfa')).to_have_count(0)
        recipient.get_by_role('link', name='Sonraki sayfa').click()
        expect(recipient.get_by_text('Sayfa 2', exact=True)).to_be_visible()
        expect(recipient.locator('tbody tr')).to_have_count(1)
        expect(recipient.get_by_text('Sayfa başı bakiyesi', exact=False)).to_contain_text('50,00 TL')
        expect(recipient.get_by_role('link', name='Sonraki sayfa')).to_have_count(0)
        recipient.screenshot(path=str(artifacts / 'statement-recipient-phone.png'), animations='disabled')
        recipient.get_by_role('link', name='Önceki sayfa').click()
        expect(recipient.locator('tbody tr')).to_have_count(50)

        assert recipient.goto(base + recipient_path + '?page=21').status == 400
        recipient.get_by_role('link', name='İlk sayfaya dön').click()
        expect(recipient.locator('tbody tr')).to_have_count(50)

        click('Bağlantıyı iptal et')
        click('İptali onayla')
        expect(dialog.get_by_text('Bağlantı iptal edildi.', exact=True)).to_be_visible()
        expect(input_link).to_have_count(0)
        assert recipient.reload().status == 404
        expect(recipient.get_by_text('Bu ekstre bağlantısı kullanılamıyor.', exact=False)).to_be_visible()
    finally:
        context.close()

    def lose_response(route):
        if route.request.method == 'POST':
            assert route.fetch().status == 201
            route.abort('failed')
        else:
            route.continue_()

    page.route(shares_root, lose_response)
    click('Ekstre bağlantısı oluştur')
    expect(dialog.get_by_role('alert')).to_contain_text('İşlem sonucu doğrulanamadı.')
    page.unroute(shares_root, lose_response)
    click('Cari ekstreye dön')
    expect(dialog.get_by_label('Başlangıç tarihi', exact=True)).to_have_value(yesterday)
    click('Paylaşım bağlantıları')
    click('Önceki bağlantıyı doğrula')
    expect(dialog.get_by_text('Önceki bağlantı kaydı bulundu.', exact=False)).to_be_visible()
    expect(input_link).to_have_count(0)
    assert len(page.request.get(shares_root).json()['entries']) == 2
