"""Real CSV upload/download, preview and replay tests for the Blazor UI."""
import csv
import io
import json
import re
from playwright.sync_api import expect

PRODUCT_HEADERS = 'Kod;Ad;Barkod;Birim;Tur;BirimFiyat;KdvOrani;FiyatTipi;MinimumStok;Kategori;Marka;Aktif\r\n'
PARTY_HEADERS = 'Kod;Ad;Musteri;Tedarikci;Telefon;Eposta\r\n'


def run(page, base, tenant, artifacts):
    root = base + f'/api/v1/tenants/{tenant}'
    dialog = page.get_by_role('dialog')
    user = page.request.get(base + '/api/v1/auth/me').json()['userId']
    slot = f'islek.cardImport.{user}.{tenant}.products'

    def cards(kind='products', tenant_id=tenant):
        result = []
        for offset in range(0, 10000, 100):
            batch = page.request.get(base + f'/api/v1/tenants/{tenant_id}/{kind}?offset={offset}&limit=100').json()
            result.extend(batch)
            if len(batch) < 100:
                return result
        raise AssertionError('Unexpected card count')

    def upload(text, name='urunler.csv', raw=None):
        dialog.get_by_label('CSV dosyası', exact=True).set_input_files({'name': name, 'mimeType': 'text/csv', 'buffer': raw if raw is not None else text.encode('utf-8')})
        if name.endswith('.csv') and (raw is None or len(raw) <= 1048576):
            if raw is None:
                expect(dialog.get_by_role('button', name='Dosyayı önizle', exact=True)).to_be_enabled()

    def preview(text):
        upload(text)
        dialog.get_by_role('button', name='Dosyayı önizle', exact=True).click()
        expect(dialog.get_by_role('heading', name='Önizleme', exact=True)).to_be_visible()

    def download(button, name):
        with page.expect_download() as capture:
            button.click()
        file = capture.value
        assert file.suggested_filename == name, file.suggested_filename
        target = artifacts / ('blazor-' + name)
        file.save_as(str(target))
        return target.read_bytes()

    def decode(content):
        assert content.startswith(b'\xef\xbb\xbf')
        return list(csv.reader(io.StringIO(content.decode('utf-8-sig')), delimiter=';'))

    before = cards()
    page.get_by_role('button', name='CSV içe aktar', exact=True).click()
    template = download(dialog.get_by_role('button', name='CSV şablonunu indir', exact=True), 'urun-sablonu.csv')
    assert decode(template)[0] == PRODUCT_HEADERS.strip().split(';')
    preview(PRODUCT_HEADERS + 'BAD;Hatalı ürün;;Adet;Stok;-1;20;Dahil;;;;Evet\r\n')
    expect(dialog.locator('.import-error')).not_to_have_count(0)
    expect(dialog.get_by_role('button', name=re.compile('kaydı onayla ve aktar'))).to_have_count(0)
    assert len(cards()) == len(before)
    upload('', name='yanlis.xlsx', raw=b'xlsx')
    expect(dialog.get_by_role('alert')).to_contain_text('CSV dosyası seçin')
    upload('', raw=b'\xff\xfe\x00\x00')
    expect(dialog.get_by_role('alert')).to_contain_text('UTF-8')
    upload('', raw=b'x' * 1048577)
    expect(dialog.get_by_role('alert')).to_contain_text('1 MiB')
    preview(PRODUCT_HEADERS + ''.join(f'TOO-{i};Satır;;Adet;Stok;1;20;Dahil;;;;Evet\r\n' for i in range(501)))
    expect(dialog.locator('.import-error')).to_contain_text('500')
    expect(dialog.get_by_role('button', name=re.compile('kaydı onayla ve aktar'))).to_have_count(0)

    good = PRODUCT_HEADERS + 'CSV-P-001;Türkçe Ürün;0009876543210;Adet;Stok;123,4567;20;Dahil;5;Aksesuar;Örnek marka;Evet\r\n'
    preview(good)
    expect(dialog.get_by_role('button', name='1 kaydı onayla ve aktar', exact=True)).to_be_visible()
    # Any new selection invalidates the old signed preview immediately.
    upload(PRODUCT_HEADERS + 'CSV-P-002;Yeni dosya;;Adet;Hizmet;1;20;Haric;;;;Evet\r\n', name='degisti.csv')
    expect(dialog.get_by_role('heading', name='Önizleme', exact=True)).to_have_count(0)
    expect(dialog.get_by_role('button', name='1 kaydı onayla ve aktar', exact=True)).to_have_count(0)
    assert len(cards()) == len(before)
    preview(good)
    page.set_viewport_size({'width': 390, 'height': 844})
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts / 'blazor-csv-preview-phone.png'), animations='disabled')
    page.set_viewport_size({'width': 1440, 'height': 1000})
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    assert len(cards()) == len(before)

    # Preview is read-only; confirmation is protected before its first POST.
    page.get_by_role('button', name='CSV içe aktar', exact=True).click()
    preview(good)
    page.evaluate("""() => { window.__csvSet = Storage.prototype.setItem;
      Storage.prototype.setItem = function(key,value) { if(key.includes('islek.cardImport.')) throw new DOMException('full','QuotaExceededError'); return window.__csvSet.call(this,key,value); }; }""")
    dialog.get_by_role('button', name='1 kaydı onayla ve aktar', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('oturum depolaması gerekli')
    assert len(cards()) == len(before)
    page.evaluate('() => { Storage.prototype.setItem = window.__csvSet; }')
    posting = root + '/card-imports/products/confirm'
    sent = []
    def lose_response(route):
        saved = page.evaluate('(key) => JSON.parse(sessionStorage.getItem(key))', slot)
        assert saved['key'] == route.request.headers['idempotency-key']
        sent.append((route.request.headers['idempotency-key'], route.request.post_data_json))
        response = route.fetch()
        assert response.status == 200
        route.abort()
    page.route(posting, lose_response)
    dialog.get_by_role('button', name='1 kaydı onayla ve aktar', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanamadı')
    page.unroute(posting, lose_response)
    assert len(cards()) == len(before) + 1
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    page.get_by_role('button', name='CSV aktarımı', exact=True).click()
    parties_scope = page.locator('section.report-entry').filter(has=page.get_by_role('heading', name='Cariler', exact=True))
    expect(parties_scope.get_by_role('button', name='CSV içe aktar', exact=True)).to_be_visible()
    expect(parties_scope.get_by_role('button', name='Aktarım sonucunu kontrol et', exact=True)).to_have_count(0)
    page.reload()
    page.get_by_role('main').get_by_role('link', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor İkinci İşletme')).click()
    expect(page.get_by_role('button', name='Aktarım sonucunu kontrol et', exact=True)).to_have_count(0)
    page.get_by_role('button', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
    page.get_by_role('button', name='Aktarım sonucunu kontrol et', exact=True).click()
    expect(dialog.get_by_label('CSV dosyası', exact=True)).to_have_count(0)
    with page.expect_request(lambda request: request.url == posting and request.method == 'POST') as replay:
        dialog.get_by_role('button', name='Aktarımı kontrol et / tekrar dene', exact=True).click()
    assert replay.value.headers['idempotency-key'] == sent[0][0]
    assert replay.value.post_data_json == sent[0][1]
    expect(dialog.get_by_role('status')).to_contain_text('1 kayıt aktarıldı')
    assert len(cards()) == len(before) + 1
    assert page.evaluate('(key) => sessionStorage.getItem(key)', slot) is None
    imported = next(x for x in cards() if x['sku'] == 'CSV-P-001')
    assert imported['barcode'] == '0009876543210' and imported['unitPrice'] == 123.4567 and imported['stockQuantity'] == 0
    dialog.get_by_role('button', name='Kapat', exact=True).click()

    # A code created after preview rejects every row of that confirmation.
    page.get_by_role('button', name='CSV içe aktar', exact=True).click()
    race = PRODUCT_HEADERS + 'CSV-RACE;Çakışma;;Adet;Hizmet;1;20;Dahil;;;;Evet\r\nCSV-ATOMIC;Kaydedilmemeli;;Adet;Stok;1;20;Dahil;;;;Evet\r\n'
    preview(race)
    token = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
    created = page.request.post(root + '/products', headers={'X-CSRF-TOKEN': token}, data={'sku': 'CSV-RACE', 'name': 'Başka oturum', 'kind': 'Service', 'unitPrice': 1, 'taxRate': 20, 'priceMode': 'TaxInclusive'})
    assert created.status == 201
    dialog.get_by_role('button', name='2 kaydı onayla ve aktar', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('Hiçbir satır kaydedilmedi')
    assert all(x['sku'] != 'CSV-ATOMIC' for x in cards())
    assert page.evaluate('(key) => sessionStorage.getItem(key)', slot) is None
    dialog.get_by_role('button', name='Kapat', exact=True).click()

    # Exports ignore UI filters and include cards beyond page 100. Failed downloads can retry.
    page.get_by_label('Ürün ara', exact=True).fill('Eşleşmeyen ürün')
    def fail_download(route):
        route.fulfill(status=500, content_type='application/problem+json', body='{}')
    exporting = root + '/card-exports/products'
    page.route(exporting, fail_download)
    page.get_by_role('button', name='CSV dışa aktar', exact=True).click()
    expect(page.get_by_role('alert')).to_contain_text('İşlem tamamlanamadı')
    page.unroute(exporting, fail_download)
    product_file = download(page.get_by_role('button', name='CSV dışa aktar', exact=True), 'urunler.csv')
    rows = decode(product_file)
    assert len(rows) - 1 == len(cards()) and len(rows) > 100
    assert any(row[0].strip() == 'ZZ-LAST' for row in rows[1:])
    row = next(row for row in rows[1:] if row[0].strip() == 'CSV-P-001')
    assert row[2].strip() == '0009876543210' and row[5] == '123,4567'
    page.get_by_label('Ürün ara', exact=True).fill('')

    # Shared page exposes both card kinds with the same components and owner-only access.
    page.get_by_role('button', name='CSV aktarımı', exact=True).click()
    expect(page.get_by_role('heading', name='CSV aktarımı', exact=True)).to_be_visible()
    parties = page.locator('section.report-entry').filter(has=page.get_by_role('heading', name='Cariler', exact=True))
    parties.get_by_role('button', name='CSV içe aktar', exact=True).click()
    assert decode(download(dialog.get_by_role('button', name='CSV şablonunu indir', exact=True), 'cari-sablonu.csv'))[0] == PARTY_HEADERS.strip().split(';')
    malicious = '<img src=x onerror="window.__csv_xss=1">'
    quoted = '"' + malicious.replace('"', '""') + '"'
    preview(PARTY_HEADERS + f'CSV-C-001;{quoted};Evet;Evet;+90 532 123 45 67;deniz@example.test\r\n')
    expect(dialog.get_by_text(malicious, exact=True)).to_be_visible()
    assert dialog.locator('img').count() == 0 and page.evaluate('window.__csv_xss === undefined')
    dialog.get_by_role('button', name='1 kaydı onayla ve aktar', exact=True).click()
    expect(dialog.get_by_role('status')).to_contain_text('1 kayıt aktarıldı')
    party = next(x for x in cards('parties') if x['code'] == 'CSV-C-001')
    assert party['isCustomer'] and party['isSupplier'] and party['email'] == 'deniz@example.test'
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    party_file = download(parties.get_by_role('button', name='CSV dışa aktar', exact=True), 'cariler.csv')
    assert any(row[0].strip() == 'CSV-C-001' for row in decode(party_file)[1:])
    page.set_viewport_size({'width': 390, 'height': 844})
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts / 'blazor-csv-transfers-phone.png'), animations='disabled')
    page.set_viewport_size({'width': 1440, 'height': 1000})

    # Exported cards can be imported into a different business without copying stock/balances.
    page.get_by_role('button', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor İkinci İşletme')).click()
    page.get_by_role('button', name='CSV içe aktar', exact=True).click()
    preview(product_file.decode('utf-8-sig'))
    dialog.get_by_role('button', name=f'{len(rows) - 1} kaydı onayla ve aktar', exact=True).click()
    expect(dialog.get_by_role('status')).to_contain_text(f'{len(rows) - 1} kayıt aktarıldı')
    second = next(x['tenantId'] for x in page.request.get(base + '/api/v1/tenants').json() if x['name'] == 'Blazor İkinci İşletme')
    copied = cards(tenant_id=second)
    assert len(copied) == len(cards()) and all(x['stockQuantity'] in (None, 0) for x in copied)
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    while page.get_by_role('button', name='Daha fazla ürün yükle', exact=True).count():
        page.get_by_role('button', name='Daha fazla ürün yükle', exact=True).click()
        expect(page.get_by_role('button', name='Yükleniyor…', exact=True)).to_have_count(0)
    page.get_by_label('Ürün ara', exact=True).fill('ZZ-LAST')
    expect(page.locator('tbody tr')).to_have_count(1)
    page.get_by_role('button', name='CSV aktarımı', exact=True).click()
    parties_again = page.locator('section.report-entry').filter(has=page.get_by_role('heading', name='Cariler', exact=True))
    parties_again.get_by_role('button', name='CSV içe aktar', exact=True).click()
    preview(party_file.decode('utf-8-sig'))
    dialog.get_by_role('button', name='1 kaydı onayla ve aktar', exact=True).click()
    expect(dialog.get_by_role('status')).to_contain_text('1 kayıt aktarıldı')
    copied_party = next(x for x in cards('parties', tenant_id=second) if x['code'] == 'CSV-C-001')
    assert copied_party['name'] == party['name'] and copied_party['phone'] == party['phone']
    assert copied_party['isCustomer'] and copied_party['isSupplier']
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    page.get_by_role('button', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
    expect(page.get_by_text('Blazor Stoklu Ürün', exact=True)).to_be_visible()
