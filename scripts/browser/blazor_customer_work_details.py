"""Customer work detail renders live balances, promises, plans and paged contacts."""
from datetime import date, timedelta
import uuid

from playwright.sync_api import expect


def run_focused(browser, base, artifacts):
    from blazor_settlement import run_focused as setup
    setup(browser, base, artifacts, workflow=run)


def run(page, base, tenant, artifacts):
    root = base + f'/api/v1/tenants/{tenant}'

    def post(path, body):
        csrf = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        response = page.request.post(root + path, data=body,
            headers={'X-CSRF-TOKEN': csrf, 'Idempotency-Key': str(uuid.uuid4())})
        assert response.ok, response.text()
        return response.json()

    today = date.fromisoformat(page.request.get(root + '/collection-work').json()['today'])
    full = post('/parties', {'code': 'WORK-01', 'name': 'Takip müşterisi', 'isCustomer': True, 'isSupplier': True})
    empty = post('/parties', {'code': 'WORK-02', 'name': 'Yeni müşteri', 'isCustomer': True, 'isSupplier': False})
    post('/parties', {'code': 'WORK-03', 'name': 'Yalnız tedarikçi', 'isCustomer': False, 'isSupplier': True})
    opening = f'/parties/{full["id"]}/opening-balances'
    for side, balance in [('Customer', 500), ('Supplier', 100)]:
        post(opening, {'side': side, 'balance': balance, 'operationDate': (today - timedelta(days=50)).isoformat(),
            'expectedRevision': 0, 'reason': 'Devir'})
    service = post('/products', {'sku': 'WORK-SERVICE', 'name': 'Hizmet', 'kind': 'Service', 'unitPrice': 200,
        'taxRate': 0, 'priceMode': 'TaxInclusive'})
    post('/sales', {'customerId': full['id'], 'operationDate': (today - timedelta(days=40)).isoformat(),
        'dueDate': (today - timedelta(days=10)).isoformat(),
        'lines': [{'productId': service['id'], 'quantity': 1, 'unitPrice': 200, 'taxRate': 0, 'priceMode': 'TaxInclusive'}]})

    commands = f'/parties/{full["id"]}/collection-work/commands'
    latest = today - timedelta(days=3)
    initial = post(commands, {'expectedVersion': 0,
        'contact': {'contactedAt': latest.isoformat() + 'T10:30:00Z', 'channel': 'Phone',
            'outcome': 'Reached', 'note': 'Güncel görüşme <b>notu</b>'},
        'promise': {'action': 'Created', 'expectedRevision': 0, 'amount': 300,
            'promisedFor': (today - timedelta(days=1)).isoformat(), 'reason': 'Ödeme teyidi'},
        'followUp': {'command': 'Plan', 'expectedRevision': 0, 'followUpOn': today.isoformat(),
            'action': 'WhatsApp', 'instruction': 'Ödeme gününü teyit et.', 'reason': 'Hatırlatma'}})
    for index in range(1, 26):
        post(commands, {'expectedVersion': index, 'contact': {
            'contactedAt': (latest - timedelta(days=index)).isoformat() + 'T08:00:00Z',
            'channel': 'Phone', 'outcome': 'NoAnswer', 'note': f'Eski temas {index:02}'}})

    page.get_by_role('button', name='Cariler', exact=True).click()
    dialog = page.get_by_role('dialog')

    def open_customer(name):
        page.get_by_role('button', name=f'{name} ayrıntıları', exact=True).click()

    open_customer('Yalnız tedarikçi')
    expect(dialog.get_by_role('heading', name='Yalnız tedarikçi', exact=True)).to_be_visible()
    expect(dialog.get_by_role('button', name='Tahsilat takibi', exact=True)).to_have_count(0)
    dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
    open_customer('Yeni müşteri')
    dialog.get_by_role('button', name='Tahsilat takibi', exact=True).click()
    expect(dialog.get_by_role('region', name='Güncel müşteri borcu')).to_contain_text('₺0,00')
    for message in ['Etkin ödeme sözü yok.', 'Açık takip işi yok.', 'Henüz temas kaydı yok.']:
        expect(dialog.get_by_text(message, exact=True)).to_be_visible()
    post(f'/parties/{empty["id"]}/opening-balances', {'side': 'Customer', 'balance': 125,
        'operationDate': (today - timedelta(days=20)).isoformat(), 'expectedRevision': 0, 'reason': 'Devir'})
    dialog.get_by_role('button', name='Yenile', exact=True).click()
    dialog.get_by_role('button', name='Temas kaydet', exact=True).click()
    dialog.get_by_label('Temas sonucu', exact=True).select_option('NoAnswer')
    dialog.get_by_label('Görüşme notu', exact=True).fill('Telefon yanıtlanmadı.')
    dialog.get_by_role('button', name='Kaydet', exact=True).click()
    expect(dialog.get_by_text('Telefon yanıtlanmadı.', exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Ödeme sözü kaydet', exact=True).click()
    dialog.get_by_label('Görüşme notu', exact=True).fill('Müşteri yarın ödeme yapacak.')
    dialog.get_by_label('Söz tutarı (₺)', exact=True).fill('75')
    dialog.get_by_label('Ödeme sözü günü', exact=True).fill((today + timedelta(days=1)).isoformat())
    dialog.get_by_label('Gerekçe', exact=True).fill('Yeni söz alındı.')
    dialog.get_by_role('button', name='Kaydet', exact=True).click()
    expect(dialog.get_by_role('region', name='Ödeme sözü', exact=True)).to_contain_text('₺75,00')
    dialog.get_by_role('button', name='Takip planla', exact=True).click()
    dialog.get_by_label('Takip günü', exact=True).fill((today + timedelta(days=1)).isoformat())
    dialog.get_by_label('Talimat', exact=True).fill('Ödemeyi teyit et.')
    dialog.get_by_label('Gerekçe', exact=True).fill('Yarın ara.')
    dialog.get_by_role('button', name='Kaydet', exact=True).click()
    expect(dialog.get_by_role('region', name='Sonraki takip')).to_contain_text('Ödemeyi teyit et.')
    dialog.get_by_role('button', name='Takibi düzenle', exact=True).click()
    dialog.get_by_label('Talimat', exact=True).fill('Ödeme için mesaj gönder.')
    dialog.get_by_label('Yapılacak iş', exact=True).select_option('WhatsApp')
    dialog.get_by_label('Gerekçe', exact=True).fill('Müşteri mesaj istedi.')
    dialog.get_by_role('button', name='Kaydet', exact=True).click()
    expect(dialog.get_by_role('region', name='Sonraki takip')).to_contain_text('Ödeme için mesaj gönder.')
    dialog.get_by_role('button', name='Takibi tamamla', exact=True).click()
    dialog.get_by_label('Sonuç notu', exact=True).fill('Mesajla görüşüldü.')
    dialog.get_by_label('Gerekçe', exact=True).fill('Takip sonucu.')
    dialog.get_by_role('button', name='Kaydet', exact=True).click()
    expect(dialog.get_by_text('Mesajla görüşüldü.', exact=True)).to_be_visible()
    expect(dialog.get_by_role('region', name='Ödeme sözü', exact=True)).to_contain_text('₺75,00')
    dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()

    open_customer('Takip müşterisi')
    dialog.get_by_role('button', name='Tahsilat takibi', exact=True).click()
    debt = dialog.get_by_role('region', name='Güncel müşteri borcu')
    for amount in ['₺700,00', '₺200,00', '₺100,00']:
        expect(debt).to_contain_text(amount)
    expect(dialog.get_by_role('region', name='Ödeme sözü', exact=True)).to_contain_text('₺300,00')
    expect(dialog.get_by_text('Söz günü geçmiş, kalan tutar var', exact=True)).to_be_visible()
    expect(dialog.get_by_text('Tahsilatla karşılanmadı', exact=True)).to_be_visible()
    expect(dialog.get_by_role('region', name='Sonraki takip')).to_contain_text('WhatsApp ile takip et')
    expect(dialog.get_by_text('Ödeme gününü teyit et.', exact=True)).to_be_visible()
    history = dialog.get_by_role('region', name='Temas geçmişi')
    latest_contact = history.get_by_role('listitem').first
    expect(latest_contact).to_contain_text('Güncel görüşme <b>notu</b>')
    expect(latest_contact).to_contain_text(latest.strftime('%d.%m.%Y') + ' 13:30')
    expect(latest_contact.locator('b')).to_have_count(0)
    expect(history.get_by_role('listitem')).to_have_count(25)
    history.get_by_role('button', name='Sonraki', exact=True).click()
    expect(history.get_by_role('listitem')).to_have_count(1)
    expect(history).to_contain_text('Eski temas 25')
    expect(history.get_by_role('button', name='Sonraki', exact=True)).to_be_disabled()
    history.get_by_role('button', name='Önceki', exact=True).click()
    expect(history.get_by_role('listitem')).to_have_count(25)

    collection = f'/parties/{full["id"]}/collections'
    account = post('/financial-accounts', {'code': 'WORK-CASH', 'name': 'Kasa', 'kind': 'Cash',
        'openingDate': (today - timedelta(days=50)).isoformat(), 'openingBalance': 0})
    items = page.request.get(root + collection + '/open-items').json()['entries']
    sale_item = next(item for item in items if item['kind'] == 'Sale')
    post(collection, {'amount': 75, 'accountId': account['account']['id'], 'method': 'Cash', 'operationDate': today.isoformat(),
        'allocations': [{'kind': 'Sale', 'id': sale_item['id'], 'amount': 75}]})
    dialog.get_by_role('button', name='Yenile', exact=True).click()
    expect(debt).to_contain_text('₺625,00')
    expect(debt).to_contain_text('₺125,00')
    promise = dialog.get_by_role('region', name='Ödeme sözü', exact=True)
    for value in ['₺300,00', '₺75,00', '₺225,00', 'Kısmen karşılandı']:
        expect(promise).to_contain_text(value)
    post(commands, {'expectedVersion': 26, 'followUp': {
        'command': 'Complete', 'id': initial['followUp']['id'], 'expectedRevision': 1,
        'reason': 'Takip bitti', 'outcome': 'Contacted', 'completionNote': 'Müşteriyle görüşüldü.'}})
    dialog.get_by_role('button', name='Yenile', exact=True).click()
    expect(dialog.get_by_role('heading', name='Son manuel takip sonucu', exact=True)).to_be_visible()
    expect(dialog.get_by_text('Müşteriyle görüşüldü.', exact=True)).to_be_visible()
    expect(promise).to_contain_text('₺225,00')

    dialog.get_by_role('button', name='Ödeme sözünü düzenle', exact=True).click()
    revision = post(commands, {'expectedVersion': 27, 'promise': {
        'action': 'Corrected', 'id': initial['promise']['id'], 'expectedRevision': 1,
        'reason': 'Başka oturum tutarı düzeltti.', 'amount': 280, 'promisedFor': (today - timedelta(days=1)).isoformat()}})
    assert revision['workVersion'] == 28
    dialog.get_by_label('Söz tutarı (₺)', exact=True).fill('290')
    dialog.get_by_label('Gerekçe', exact=True).fill('Eski sürümle düzenleme.')
    dialog.get_by_role('button', name='Kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('Kayıt başka bir oturumda değişti.')
    dialog.get_by_role('button', name='Güncel kaydı yükle', exact=True).click()
    expect(promise).to_contain_text('₺280,00')
    expect(promise).to_contain_text('₺205,00')
    dialog.get_by_role('button', name='Ödeme sözünü düzenle', exact=True).click()
    dialog.get_by_label('Söz işlemi', exact=True).select_option('Rescheduled')
    dialog.get_by_label('Görüşme notu', exact=True).fill('Müşteri söz gününü erteledi.')
    dialog.get_by_label('Ödeme sözü günü', exact=True).fill((today + timedelta(days=2)).isoformat())
    dialog.get_by_label('Gerekçe', exact=True).fill('Yeni görüşmede teyit edildi.')
    dialog.get_by_role('button', name='Kaydet', exact=True).click()
    expect(promise).to_contain_text((today + timedelta(days=2)).strftime('%d.%m.%Y'))
    expect(promise).to_contain_text('₺205,00')

    for width in [1440, 390, 320]:
        page.set_viewport_size({'width': width, 'height': 850})
        assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
        assert dialog.evaluate('(el) => el.scrollWidth <= el.clientWidth + 1')

    open_items = page.request.get(root + collection + '/open-items').json()
    assert open_items['totalAmount'] == 625
    post(collection, {'amount': open_items['totalAmount'], 'accountId': account['account']['id'],
        'method': 'Cash', 'operationDate': today.isoformat(), 'allocations': [
            {'kind': item['kind'], 'id': item['id'], 'amount': item['remainingAmount']} for item in open_items['entries']]})
    dialog.get_by_role('button', name='Yenile', exact=True).click()
    expect(debt).to_contain_text('₺0,00')
    expect(promise).to_contain_text('Tam karşılandı')
    dialog.get_by_role('button', name='Ödeme sözünü düzenle', exact=True).click()
    expect(dialog.get_by_label('Söz işlemi', exact=True)).to_have_value('Closed')
    expect(dialog.get_by_label('Söz tutarı (₺)', exact=True)).to_have_count(0)
    dialog.get_by_label('Gerekçe', exact=True).fill('Açık borç tamamen ödendi.')
    dialog.get_by_role('button', name='Kaydet', exact=True).click()
    expect(promise).to_contain_text('Etkin ödeme sözü yok.')
    expect(dialog.get_by_role('button', name='Ödeme sözü kaydet', exact=True)).to_have_count(0)
    dialog.get_by_role('button', name='Cari kartına dön', exact=True).click()
    expect(dialog.get_by_role('heading', name='Takip müşterisi', exact=True)).to_be_visible()
