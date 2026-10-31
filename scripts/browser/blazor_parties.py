"""Party list, contact editing and permissions against the real API and PostgreSQL."""
from datetime import date
import csv
import io
import re
import uuid
from playwright.sync_api import expect

NAME = 'İĞDIR Çınar İletişim'


def run(page, base, tenant, artifacts):
    root = base + f'/api/v1/tenants/{tenant}'
    dialog = page.get_by_role('dialog')

    def send(method, path, body, key=None):
        token = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        headers = {'X-CSRF-TOKEN': token}
        if key:
            headers['Idempotency-Key'] = key
        response = page.request.fetch(root + path, method=method, data=body, headers=headers)
        assert response.ok, response.text()
        return response.json()

    def all_parties(tenant_id=tenant):
        result = []
        for offset in range(0, 10000, 100):
            batch = page.request.get(base + f'/api/v1/tenants/{tenant_id}/parties?limit=100&offset={offset}').json()
            result.extend(batch)
            if len(batch) < 100:
                return result
        raise AssertionError('Unexpected party count')

    def create_ui(code, name, customer=True, supplier=False):
        page.get_by_role('button', name='Cari ekle', exact=True).click()
        dialog.get_by_label('Cari adı / unvanı', exact=True).fill(name)
        dialog.get_by_label('Cari kodu', exact=True).fill(code)
        dialog.get_by_label('Müşteri', exact=True).set_checked(customer)
        dialog.get_by_label('Tedarikçi', exact=True).set_checked(supplier)

    page.get_by_role('button', name='Cariler', exact=True).click()
    expect(page).to_have_url(base + '/ui/parties')
    expect(page.get_by_role('heading', name='Cariler', exact=True)).to_be_visible()
    initial = len(all_parties())
    create_ui('P-PRIMARY', NAME, False, False)
    dialog.get_by_role('button', name='Cariyi kaydet', exact=True).click()
    expect(dialog.locator('.validation-errors')).to_contain_text('En az bir cari türü')
    assert len(all_parties()) == initial
    dialog.get_by_label('Müşteri', exact=True).check()
    dialog.get_by_label('Tedarikçi', exact=True).check()
    dialog.get_by_label('Telefon (isteğe bağlı)', exact=True).fill('0532 123 45 67')
    dialog.get_by_label('E-posta (isteğe bağlı)', exact=True).fill('cinar@example.test')
    dialog.get_by_role('button', name='Cariyi kaydet', exact=True).click()
    expect(page.get_by_role('dialog')).to_have_count(0)
    expect(page.get_by_role('button', name=NAME + ' ayrıntıları', exact=True)).to_be_visible()
    primary = next(p for p in all_parties() if p['code'] == 'P-PRIMARY')
    party_id = primary['id']
    assert primary['phone'] == '+905321234567' and primary['isCustomer'] and primary['isSupplier']

    def get():
        return page.request.get(root + f'/parties/{party_id}').json()

    def open_contact():
        page.get_by_role('button', name=NAME + ' ayrıntıları', exact=True).click()
        dialog.get_by_role('button', name='İletişim bilgilerini düzenle', exact=True).click()

    create_ui('P-CUSTOMER', 'Perakende Müşteri')
    dialog.get_by_role('button', name='Cariyi kaydet', exact=True).click()
    expect(dialog).to_have_count(0)
    create_ui('P-SUPPLIER', 'Parça Tedarikçisi', False, True)
    dialog.get_by_role('button', name='Cariyi kaydet', exact=True).click()
    expect(dialog).to_have_count(0)
    page.get_by_role('button', name='Müşteriler', exact=True).click()
    expect(page.get_by_text(NAME, exact=True)).to_be_visible()
    expect(page.get_by_text('Perakende Müşteri', exact=True)).to_be_visible()
    expect(page.get_by_text('Parça Tedarikçisi', exact=True)).to_have_count(0)
    page.get_by_role('button', name='Tedarikçiler', exact=True).click()
    expect(page.get_by_text(NAME, exact=True)).to_be_visible()
    expect(page.get_by_text('Parça Tedarikçisi', exact=True)).to_be_visible()
    expect(page.get_by_text('Perakende Müşteri', exact=True)).to_have_count(0)
    page.get_by_role('button', name='Tüm cariler', exact=True).click()
    page.get_by_label('Cariler içinde ara', exact=True).fill('igdir')
    expect(page.locator('tbody tr')).to_have_count(1)
    page.get_by_label('Cariler içinde ara', exact=True).fill('cinar@example.test')
    expect(page.locator('tbody tr')).to_have_count(1)
    page.get_by_label('Cariler içinde ara', exact=True).fill('')

    create_ui('P-PRIMARY', 'Tekrar oluşturmamalı')
    dialog.get_by_role('button', name='Cariyi kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_be_visible()
    assert len([p for p in all_parties() if p['code'] == 'P-PRIMARY']) == 1
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()
    open_contact()
    # The API validates both fields before applying either value.
    dialog.get_by_label('Telefon (isteğe bağlı)', exact=True).fill('+44 20 7946 0123')
    dialog.get_by_label('E-posta (isteğe bağlı)', exact=True).fill('deniz@localhost')
    dialog.get_by_role('button', name='İletişimi kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('e-posta')
    assert get()['phone'] == '+905321234567' and get()['email'] == 'cinar@example.test'
    dialog.get_by_label('E-posta (isteğe bağlı)', exact=True).fill('yeni@example.test')
    dialog.get_by_role('button', name='İletişimi kaydet', exact=True).click()
    expect(dialog.get_by_role('status')).to_contain_text('İletişim bilgileri kaydedildi')
    expect(dialog.get_by_text('+442079460123', exact=True)).to_be_visible()
    expect(dialog.get_by_role('button', name='Pencereyi kapat', exact=True)).to_be_enabled()

    dialog.get_by_role('button', name='İletişim bilgilerini düzenle', exact=True).click()
    dialog.get_by_label('Telefon (isteğe bağlı)', exact=True).fill('0533 111 22 33')
    dialog.get_by_label('E-posta (isteğe bağlı)', exact=True).fill('eski-form@example.test')
    remote = get()
    send('PUT', f'/parties/{party_id}/contact', {'phone': '+49 30 12345678', 'email': 'diger@example.test', 'version': remote['version']})
    dialog.get_by_role('button', name='İletişimi kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('başka bir oturumda değişti')
    expect(dialog.get_by_label('E-posta (isteğe bağlı)', exact=True)).to_have_value('eski-form@example.test')
    expect(dialog.get_by_role('button', name='İletişimi kaydet', exact=True)).to_be_disabled()
    dialog.get_by_role('button', name='Güncel iletişim bilgisini yükle', exact=True).click()
    expect(dialog.get_by_label('E-posta (isteğe bağlı)', exact=True)).to_have_value('diger@example.test')
    assert get()['phone'] == '+493012345678'
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()

    dialog.get_by_role('button', name='İletişim bilgilerini düzenle', exact=True).click()
    dialog.get_by_label('Telefon (isteğe bağlı)', exact=True).fill('0532 123 45 67')
    dialog.get_by_label('E-posta (isteğe bağlı)', exact=True).fill('yanit@example.test')
    path = root + f'/parties/{party_id}/contact'
    def lose_response(route):
        response = route.fetch()
        assert response.status == 200
        route.abort()
    page.route(path, lose_response)
    dialog.get_by_role('button', name='İletişimi kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('Sunucuya ulaşılamadı')
    page.unroute(path, lose_response)
    assert get()['email'] == 'yanit@example.test'
    confirmed_version = get()['version']
    dialog.get_by_role('button', name='İletişimi kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('başka bir oturumda değişti')
    assert get()['version'] == confirmed_version
    dialog.get_by_role('button', name='Güncel iletişim bilgisini yükle', exact=True).click()
    expect(dialog.get_by_label('E-posta (isteğe bağlı)', exact=True)).to_have_value('yanit@example.test')
    dialog.get_by_label('Telefon (isteğe bağlı)', exact=True).fill('')
    dialog.get_by_label('E-posta (isteğe bağlı)', exact=True).fill('')
    dialog.get_by_role('button', name='İletişimi kaydet', exact=True).click()
    expect(dialog.get_by_text('Belirtilmedi', exact=True)).to_have_count(2)
    assert get()['phone'] is None and get()['email'] is None
    dialog.get_by_role('button', name='Tamam', exact=True).click()

    malicious = '<img src=x onerror="window.__party_xss=1">'
    create_ui('P-XSS', malicious)
    dialog.get_by_role('button', name='Cariyi kaydet', exact=True).click()
    expect(dialog).to_have_count(0)
    expect(page.get_by_text(malicious, exact=True)).to_be_visible()
    assert page.locator('table img').count() == 0 and page.evaluate('window.__party_xss === undefined')

    # General Customer is created by a real checkout, never by a special client-side shortcut.
    product = send('POST', '/products', {'sku': 'PARTY-GENERAL-SERVICE', 'name': 'Genel müşteri test hizmeti', 'kind': 'Service', 'unitPrice': 10, 'taxRate': 0, 'priceMode': 'TaxInclusive'})['id']
    account = send('POST', '/financial-accounts', {'code': 'PARTY-GENERAL-CASH', 'name': 'Genel müşteri test kasası', 'kind': 'Cash', 'openingDate': date.today().isoformat(), 'openingBalance': 0}, str(uuid.uuid4()))['account']['id']
    send('POST', '/sales', {'useGeneralCustomer': True, 'operationDate': date.today().isoformat(), 'immediatePayment': {'accountId': account, 'method': 'Cash'}, 'lines': [{'productId': product, 'quantity': 1, 'unitPrice': 10, 'taxRate': 0, 'priceMode': 'TaxInclusive'}]}, str(uuid.uuid4()))
    page.get_by_role('button', name='Yenile', exact=True).click()
    page.get_by_role('button', name='Genel Müşteri ayrıntıları', exact=True).click()
    expect(dialog).to_contain_text('Kişisel iletişim bilgisi tutulmaz')
    expect(dialog.get_by_role('button', name='İletişim bilgilerini düzenle', exact=True)).to_have_count(0)
    dialog.get_by_role('button', name='Tamam', exact=True).click()

    page.get_by_role('button', name='CSV içe aktar', exact=True).click()
    csv_text = 'Kod;Ad;Musteri;Tedarikci;Telefon;Eposta\r\n' + ''.join(f'YY-PARTY-{index:03};Sayfalı Cari {index:03};Evet;Hayir;;\r\n' for index in range(102))
    dialog.get_by_label('CSV dosyası', exact=True).set_input_files({'name': 'cariler-102.csv', 'mimeType': 'text/csv', 'buffer': csv_text.encode('utf-8')})
    dialog.get_by_role('button', name='Dosyayı önizle', exact=True).click()
    dialog.get_by_role('button', name='102 kaydı onayla ve aktar', exact=True).click()
    expect(dialog.get_by_role('status')).to_contain_text('102 kayıt aktarıldı')
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    expect(page.get_by_role('button', name='Daha fazla cari yükle', exact=True)).to_be_visible()
    while page.get_by_role('button', name='Daha fazla cari yükle', exact=True).count():
        page.get_by_role('button', name='Daha fazla cari yükle', exact=True).click()
        expect(page.get_by_role('button', name='Yükleniyor…', exact=True)).to_have_count(0)
    page.get_by_label('Cariler içinde ara', exact=True).fill('YY-PARTY-101')
    expect(page.locator('tbody tr')).to_have_count(1)
    with page.expect_download() as downloaded:
        page.get_by_role('button', name='CSV dışa aktar', exact=True).click()
    downloaded.value.save_as(str(artifacts / 'blazor-party-list.csv'))
    data = (artifacts / 'blazor-party-list.csv').read_bytes()
    assert data.startswith(b'\xef\xbb\xbf')
    rows = list(csv.reader(io.StringIO(data.decode('utf-8-sig')), delimiter=';'))
    assert len(rows) - 1 == len([p for p in all_parties() if not p['isGeneralCustomer']])
    assert all(row[1] != 'Genel Müşteri' for row in rows[1:])
    page.get_by_label('Cariler içinde ara', exact=True).fill('')
    page.screenshot(path=str(artifacts / 'blazor-parties-desktop.png'), full_page=True, animations='disabled')
    page.set_viewport_size({'width': 390, 'height': 844})
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts / 'blazor-parties-phone.png'), animations='disabled')
    open_contact()
    page.screenshot(path=str(artifacts / 'blazor-party-contact-phone.png'), animations='disabled')
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()
    dialog.get_by_role('button', name='Tamam', exact=True).click()
    page.set_viewport_size({'width': 1440, 'height': 1000})

    # A business switch never leaves the previous catalog visible.
    page.get_by_role('button', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor İkinci İşletme')).click()
    page.get_by_role('button', name='Cariler', exact=True).click()
    expect(page.get_by_text(NAME, exact=True)).to_have_count(0)
    page.get_by_role('button', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
    expect(page.get_by_text('Blazor Stoklu Ürün', exact=True)).to_be_visible()
