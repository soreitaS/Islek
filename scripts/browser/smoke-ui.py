#!/usr/bin/env python3
"""Kurulu Chrome ve geçici PostgreSQL ile gerçek UI akışı; geliştirme verisine kayıt eklemez."""
import os
import csv
import io
import json
from datetime import date, timedelta
from pathlib import Path
import re
import runpy
import subprocess
import sys
import tempfile
import time
import urllib.request
import urllib.parse
import uuid
from playwright.sync_api import sync_playwright, expect

ROOT = Path(__file__).resolve().parents[2]
HELPERS = runpy.run_path(str(ROOT / 'scripts/dev-db.py'))
ARTIFACTS = ROOT / '.local/ui-artifacts'
BASE = 'http://127.0.0.1:5298'
PASSWORD = 'PilotPassword123!'
SIGNUP_TIMES = []


def signup(page, name, email):
    # Registration and immediate login consume two permits each. Keep the expanded suite
    # within the production IP-based 10-per-minute auth limit without changing server policy.
    now = time.monotonic()
    SIGNUP_TIMES[:] = [started for started in SIGNUP_TIMES if now - started < 61]
    if len(SIGNUP_TIMES) >= 5:
        remaining = max(0, 61 - (now - SIGNUP_TIMES[0]))
        print(f'Test hesapları için giriş hız sınırı bekleniyor ({remaining:.0f} saniye).', flush=True)
        page.wait_for_timeout(min(remaining, 60) * 1000)
        now = time.monotonic()
        SIGNUP_TIMES[:] = [started for started in SIGNUP_TIMES if now - started < 61]
    SIGNUP_TIMES.append(now)
    page.goto(BASE)
    page.get_by_role('button', name='Hesap oluştur', exact=True).click()
    page.get_by_label('Adınız soyadınız', exact=True).fill(name)
    page.get_by_label('E-posta adresi', exact=True).fill(email)
    page.get_by_label('Parola', exact=True).fill(PASSWORD)
    page.get_by_role('button', name='Hesabımı oluştur', exact=True).click()
    expect(page.get_by_role('heading', name='İşine bir yer açalım.')).to_be_visible()


def nav(page, name, mobile=False):
    if mobile:
        page.get_by_role('button', name='Ana menüyü aç').click()
    page.get_by_role('button', name=name, exact=True).click()
    expect(page.get_by_role('heading', name=re.compile('Merhaba,') if name == 'Genel bakış' else name, exact=name != 'Genel bakış')).to_be_visible()


def product(page, name, sku, price='149,90', service=False, save=True):
    page.get_by_role('button', name='Ürün ekle', exact=True).click()
    dialog = page.get_by_role('dialog')
    dialog.get_by_label('Ürün adı', exact=True).fill(name)
    dialog.get_by_label('Ürün kodu', exact=True).fill(sku)
    dialog.get_by_label('Birim fiyat (₺)', exact=True).fill(price)
    if service:
        dialog.get_by_label('Kart türü').select_option('Service')
        expect(dialog.get_by_label('Minimum stok seviyesi (isteğe bağlı)', exact=True)).not_to_be_visible()
    dialog.get_by_role('button', name='Ürünü kaydet').click()
    if save:
        expect(dialog).not_to_be_visible()
        expect(page.get_by_text(name, exact=True)).to_be_visible()


def no_overflow(page):
    assert page.evaluate('document.documentElement.scrollWidth <= window.innerWidth'), 'Sayfada yatay taşma var.'


def sale_summary_preview(owner, errors, filename, remaining, refund_due, payments=0, returns=0, refunds=0):
    with owner.context.expect_page() as opened:
        owner.get_by_role('dialog').get_by_role('link', name='Yazdır / PDF olarak kaydet', exact=True).click()
    preview = opened.value
    preview.on('pageerror', lambda error: errors.append(str(error)))
    preview.wait_for_load_state('domcontentloaded')
    expect(preview.get_by_role('heading', name='Satış özeti', exact=True)).to_be_visible()
    expect(preview.locator('.business-name')).to_contain_text('Çınar İletişim')
    expect(preview.locator('[data-summary-remaining]')).to_contain_text(remaining)
    expect(preview.locator('[data-summary-refund-due]')).to_contain_text(refund_due)
    expect(preview.get_by_text('Satış özeti — resmî fatura değildir.', exact=True)).to_be_visible()
    expect(preview.locator('section[aria-labelledby="payments-title"] tbody tr')).to_have_count(payments)
    expect(preview.locator('.return-document')).to_have_count(returns)
    expect(preview.locator('section[aria-labelledby="refunds-title"] tbody tr')).to_have_count(refunds)
    body = preview.locator('body').inner_text()
    assert 'maliyet' not in body.lower() and 'kâr' not in body.lower() and 'FLOW-' not in body
    if filename == 'satis-ozeti-kismi-tahsilat':
        preview.evaluate("Object.defineProperty(navigator, 'canShare', { configurable: true, value: () => false })")
        preview.get_by_role('button', name='PDF dosyası hazırla', exact=True).click()
        expect(preview.locator('#download-summary')).to_be_visible(timeout=45000)
        expect(preview.locator('#share-summary-file')).to_be_hidden()
        expect(preview.locator('#file-status')).to_contain_text('desteklemiyor')
        with preview.expect_download() as downloaded:
            preview.locator('#download-summary').click()
        downloaded.value.save_as(str(ARTIFACTS / 'satis-dosya.pdf'))
        assert (ARTIFACTS / 'satis-dosya.pdf').read_bytes().startswith(b'%PDF-')
        # Mock only the operating system share sheet; the generated file and its bytes are real.
        preview.evaluate("""() => {
          Object.defineProperty(navigator, 'canShare', { configurable: true, value: data => data.files.length === 1 });
          Object.defineProperty(navigator, 'share', { configurable: true, value: async data => {
            window.__sharedFile = { name: data.files[0].name, type: data.files[0].type, size: data.files[0].size };
          }});
        }""")
        preview.get_by_role('button', name='Görsel (PNG) hazırla', exact=True).click()
        expect(preview.locator('#share-summary-file')).to_be_visible(timeout=45000)
        preview.locator('#share-summary-file').click()
        assert preview.evaluate("window.__sharedFile.type === 'image/png' && window.__sharedFile.size > 1000")
        with preview.expect_download() as downloaded:
            preview.locator('#download-summary').click()
        downloaded.value.save_as(str(ARTIFACTS / 'satis-dosya.png'))
        assert (ARTIFACTS / 'satis-dosya.png').read_bytes().startswith(bytes([137, 80, 78, 71]))
        preview.evaluate("Object.defineProperty(navigator, 'share', { configurable: true, value: async () => { throw new DOMException('cancelled', 'AbortError'); } })")
        preview.locator('#share-summary-file').click()
        expect(preview.locator('#file-status')).to_contain_text('iptal edildi')
    preview.evaluate('window.print = () => { window.__printCalled = true; }')
    preview.get_by_role('button', name='Yazdır / PDF olarak kaydet', exact=True).click()
    assert preview.evaluate('window.__printCalled === true')
    no_overflow(preview)
    preview.screenshot(path=str(ARTIFACTS / (filename + '.png')), full_page=True)
    preview.set_viewport_size({'width': 390, 'height': 844})
    no_overflow(preview)
    preview.screenshot(path=str(ARTIFACTS / (filename + '-telefon.png')), full_page=True)
    preview.set_viewport_size({'width': 1440, 'height': 1000})
    preview.emulate_media(media='print')
    expect(preview.locator('.print-toolbar')).to_be_hidden()
    pdf = preview.pdf(path=str(ARTIFACTS / (filename + '.pdf')), format='A4', prefer_css_page_size=True, display_header_footer=False)
    assert pdf.startswith(b'%PDF-') and len(pdf) > 1000
    url = preview.url
    preview.close()
    return url


def card_import_flow(browser, errors):
    context = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR')
    page = context.new_page()
    page.on('pageerror', lambda error: errors.append(str(error)))
    signup(page, 'Aktarım Kullanıcısı', f'import-{uuid.uuid4().hex}@example.test')
    page.get_by_label('İşletme adı', exact=True).fill('CSV Test İşletmesi')
    page.get_by_role('button', name='İşletmemi oluştur').click()
    expect(page.get_by_role('heading', name='Merhaba, Aktarım')).to_be_visible()
    tenant = page.request.get(BASE + '/api/v1/tenants').json()[0]['tenantId']
    api_base = BASE + f'/api/v1/tenants/{tenant}'
    nav(page, 'Ürünler')
    page.get_by_role('button', name='CSV içe aktar', exact=True).click()
    dialog = page.get_by_role('dialog')
    with page.expect_download() as download:
        dialog.get_by_role('link', name='CSV şablonunu indir').click()
    template = Path(download.value.path()).read_bytes()
    assert template.startswith(b'\xef\xbb\xbfKod;Ad;Barkod')
    header = 'Kod;Ad;Barkod;Birim;Tur;BirimFiyat;KdvOrani;FiyatTipi;MinimumStok\r\n'
    def upload(text, name='urunler.csv', raw=None):
        dialog.get_by_label('CSV dosyası', exact=True).set_input_files({'name': name, 'mimeType': 'text/csv', 'buffer': raw if raw is not None else text.encode('utf-8')})
        dialog.get_by_role('button', name='Dosyayı önizle', exact=True).click()
    upload(header + 'CSV-1;Hatalı fiyat;000099;Adet;Stok;12,12345;20;Dahil;\r\nCSV-1;Tekrarlı;000099;Adet;Stok;10;20;Dahil;')
    expect(dialog.get_by_role('heading', name='Önizleme', exact=True)).to_be_visible()
    expect(dialog).to_contain_text('Dosyada aynı kod')
    expect(dialog).to_contain_text('Dosyada aynı barkod')
    expect(dialog.get_by_role('button', name=re.compile('kaydı onayla ve aktar'))).to_have_count(0)
    assert page.request.get(api_base + '/products').json() == []
    page.screenshot(path=str(ARTIFACTS / 'csv-urun-hatalari.png'), full_page=True)
    upload('', raw=b'Kod;Ad\n\xff\xfe')
    expect(dialog.get_by_role('alert')).to_contain_text('UTF-8')
    text = header + 'CSV-1;İçe aktarılan ürün;000099;Adet;Stok;120,1234;20;Dahil;5\r\nCSV-2;<img src=x onerror=window.__importXss=1>;;Saat;Hizmet;50;10;Haric;'
    upload(text)
    expect(dialog.get_by_role('button', name='2 kaydı onayla ve aktar')).to_be_visible()
    expect(dialog.locator('.import-table tbody tr')).to_have_count(2)
    assert page.request.get(api_base + '/products').json() == []
    assert page.evaluate('window.__importXss === undefined')
    expect(dialog.locator('img')).to_have_count(0)
    # Changing the selected file invalidates the old approval immediately.
    dialog.get_by_label('CSV dosyası', exact=True).set_input_files({'name': 'degistirilen.csv', 'mimeType': 'text/csv', 'buffer': text.encode('utf-8')})
    expect(dialog.get_by_role('button', name='2 kaydı onayla ve aktar')).to_have_count(0)
    dialog.get_by_role('button', name='Dosyayı önizle', exact=True).click()
    expect(dialog.get_by_role('button', name='2 kaydı onayla ve aktar')).to_be_visible()
    page.screenshot(path=str(ARTIFACTS / 'csv-urun-onizleme-masaustu.png'), full_page=True)
    page.set_viewport_size({'width': 390, 'height': 844})
    no_overflow(page)
    page.screenshot(path=str(ARTIFACTS / 'csv-urun-onizleme-telefon.png'), full_page=True)
    def lost_confirm(route):
        response = route.fetch()
        assert response.status == 200, response.text()
        route.fulfill(status=503, content_type='application/json', body='{"title":"lost response"}')
    page.route('**/card-imports/products/confirm', lost_confirm, times=1)
    dialog.get_by_role('button', name='2 kaydı onayla ve aktar').click()
    expect(dialog.get_by_role('button', name='Aktarımı kontrol et / tekrar dene')).to_be_visible()
    expect(dialog.get_by_role('alert')).to_be_visible()
    assert len(page.request.get(api_base + '/products').json()) == 2
    page.reload()
    expect(page.get_by_role('button', name='Aktarım sonucunu kontrol et', exact=True)).to_be_visible()
    page.get_by_role('button', name='Aktarım sonucunu kontrol et', exact=True).click()
    dialog.get_by_role('button', name='Aktarımı kontrol et / tekrar dene').click()
    expect(dialog).not_to_be_visible()
    expect(page.get_by_role('button', name='CSV içe aktar', exact=True)).to_be_visible()
    products = page.request.get(api_base + '/products').json()
    assert len(products) == 2
    stock = next(x for x in products if x['sku'] == 'CSV-1')
    assert stock['barcode'] == '000099' and stock['stockQuantity'] == 0 and stock['unitPrice'] == 120.1234
    page.set_viewport_size({'width': 1440, 'height': 1000})
    page.get_by_role('button', name='CSV içe aktar', exact=True).click()
    upload(text)
    expect(dialog).to_contain_text('Bu kod işletmede zaten kayıtlı')
    expect(dialog.get_by_role('button', name=re.compile('kaydı onayla ve aktar'))).to_have_count(0)
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    nav(page, 'Cariler')
    page.get_by_role('button', name='CSV içe aktar', exact=True).click()
    upload('Kod;Ad;Musteri;Tedarikci\r\nCSV-C1;Müşteri;Hayir;Hayir', name='cariler.csv')
    expect(dialog).to_contain_text('en az bir role')
    upload('Kod;Ad;Musteri;Tedarikci\r\nCSV-C1;Müşteri;Evet;Hayir\r\nCSV-C2;İki rollü cari;Evet;Evet', name='cariler.csv')
    expect(dialog.get_by_role('button', name='2 kaydı onayla ve aktar')).to_be_visible()
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    assert page.request.get(api_base + '/parties').json() == []
    page.get_by_role('button', name='CSV içe aktar', exact=True).click()
    upload('Kod;Ad;Musteri;Tedarikci\r\nCSV-C1;Müşteri;Evet;Hayir\r\nCSV-C2;İki rollü cari;Evet;Evet', name='cariler.csv')
    expect(dialog.get_by_role('button', name='2 kaydı onayla ve aktar')).to_be_visible()
    page.screenshot(path=str(ARTIFACTS / 'csv-cari-onizleme.png'), full_page=True)
    dialog.get_by_role('button', name='2 kaydı onayla ve aktar').click()
    expect(dialog).not_to_be_visible()
    parties = page.request.get(api_base + '/parties').json()
    assert len(parties) == 2 and next(x for x in parties if x['code'] == 'CSV-C2')['isSupplier']
    # Imported cards beyond the first API page must appear in lists and transaction pickers.
    nav(page, 'Ürünler')
    page.get_by_role('button', name='CSV içe aktar', exact=True).click()
    upload(header + '\r\n'.join(f'ZCSV-{i:03};Toplu ürün {i};;Adet;Stok;10;20;Dahil;' for i in range(101)))
    dialog.get_by_role('button', name='101 kaydı onayla ve aktar').click()
    expect(dialog).not_to_be_visible()
    expect(page.locator('#results-region')).to_contain_text('103 ürün gösteriliyor')
    page.get_by_role('searchbox').fill('ZCSV-100')
    expect(page.get_by_text('Toplu ürün 100', exact=True)).to_be_visible()
    nav(page, 'Cariler')
    page.get_by_role('button', name='CSV içe aktar', exact=True).click()
    upload('Kod;Ad;Musteri;Tedarikci\r\n' + '\r\n'.join(f'ZC-{i:03};Toplu cari {i};Evet;Evet' for i in range(101)), name='cariler.csv')
    dialog.get_by_role('button', name='101 kaydı onayla ve aktar').click()
    expect(dialog).not_to_be_visible()
    expect(page.locator('#results-region')).to_contain_text('103 cari gösteriliyor')
    page.get_by_role('searchbox').fill('ZC-100')
    expect(page.get_by_text('Toplu cari 100', exact=True)).to_be_visible()
    nav(page, 'Satışlar')
    page.get_by_role('button', name='Yeni satış', exact=True).click()
    expect(dialog.get_by_label('Müşteri', exact=True).locator('option').filter(has_text='ZC-100')).to_have_count(1)
    expect(dialog.get_by_label('Ürün', exact=True).locator('option').filter(has_text='ZCSV-100')).to_have_count(1)
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()
    nav(page, 'Ürünler')
    page.get_by_role('button', name='Hizmetler', exact=True).click()
    page.get_by_role('searchbox').fill('CSV-2')
    expect(page.locator('#results-region')).to_contain_text('1 ürün gösteriliyor')
    page.route('**/card-exports/products', lambda route: route.fulfill(status=503, content_type='application/json', body='{"title":"temporary error"}'), times=1)
    page.get_by_role('button', name='CSV dışa aktar', exact=True).click()
    expect(page.locator('.toast.error')).to_be_visible()
    expect(page.get_by_role('button', name='CSV dışa aktar', exact=True)).to_be_enabled()
    def download_cards(kind):
        with page.expect_download() as result:
            page.get_by_role('button', name='CSV dışa aktar', exact=True).click()
        downloaded = result.value
        assert downloaded.suggested_filename == ('urunler.csv' if kind == 'products' else 'cariler.csv')
        downloaded.save_as(str(ARTIFACTS / ('csv-disari-' + kind + '.csv')))
        raw = Path(downloaded.path()).read_bytes()
        assert raw.startswith(b'\xef\xbb\xbf')
        return raw.decode('utf-8-sig')
    product_csv = download_cards('products')
    exported = list(csv.DictReader(io.StringIO(product_csv), delimiter=';'))
    assert len(exported) == 103, 'Dışa aktarma ekran filtresi veya ilk sayfayla sınırlanamaz.'
    first = next(row for row in exported if row['Kod'] == 'CSV-1')
    assert first['Barkod'] == '\t000099' and first['BirimFiyat'] == '120,1234'
    assert exported[-1]['Kod'] == 'ZCSV-100'
    page.set_viewport_size({'width': 390, 'height': 844})
    no_overflow(page)
    page.screenshot(path=str(ARTIFACTS / 'csv-disa-aktarma-telefon.png'), full_page=True, animations='disabled')
    # The downloaded bytes themselves must be accepted by the existing import flow.
    page.get_by_role('button', name='CSV içe aktar', exact=True).click()
    upload(product_csv)
    expect(dialog).to_contain_text('Bu kod işletmede zaten kayıtlı')
    expect(dialog.locator('.import-table tbody tr')).to_have_count(103)
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    page.set_viewport_size({'width': 1440, 'height': 1000})
    nav(page, 'Cariler')
    page.get_by_role('searchbox').fill('CSV-C1')
    party_csv = download_cards('parties')
    assert len(list(csv.DictReader(io.StringIO(party_csv), delimiter=';'))) == 103
    token = page.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']
    new_tenant = page.request.post(BASE + '/api/v1/tenants', headers={'X-CSRF-TOKEN': token}, data={'name': 'CSV Geri Aktarım Testi'})
    assert new_tenant.status == 201, new_tenant.text()
    new_id = new_tenant.json()['tenantId']
    for kind, content in [('products', product_csv), ('parties', party_csv)]:
        token = page.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']
        url = BASE + f'/api/v1/tenants/{new_id}/card-imports/{kind}'
        preview = page.request.post(url + '/preview', headers={'X-CSRF-TOKEN': token}, data={'csv': content})
        assert preview.status == 200 and preview.json()['validCount'] == 103 and preview.json()['token'], preview.text()
        confirmed = page.request.post(url + '/confirm', headers={'X-CSRF-TOKEN': token, 'Idempotency-Key': str(uuid.uuid4())}, data={'token': preview.json()['token']})
        assert confirmed.status == 200 and confirmed.json()['rowCount'] == 103, confirmed.text()
    context.close()


def barcode_flow(browser, errors):
    context = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR')
    fixture = (ROOT / 'Islek.Tests/Fixtures/barcode-ean13.svg').read_text()
    context.add_init_script('''
      window.__cameraMode = 'barcode'; window.__cameraCalls = 0; window.__cameraStreams = [];
      Object.defineProperty(navigator.mediaDevices, 'getUserMedia', { configurable: true, value: async constraints => {
        window.__cameraCalls++; window.__cameraConstraints = constraints;
        const mode = window.__cameraMode;
        if (mode === 'denied') throw new DOMException('Denied', 'NotAllowedError');
        if (mode === 'missing') throw new DOMException('Missing', 'NotFoundError');
        if (mode === 'busy') throw new DOMException('Busy', 'NotReadableError');
        if (mode === 'late') await new Promise(resolve => { window.__releaseCamera = resolve; });
        const canvas = document.createElement('canvas'); canvas.width = 640; canvas.height = 480;
        const ctx = canvas.getContext('2d'); ctx.fillStyle = 'white'; ctx.fillRect(0, 0, 640, 480);
        let image = null;
        if (mode === 'barcode') {
          image = new Image(); image.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(''' + json.dumps(fixture) + ''');
          await image.decode(); ctx.drawImage(image, 0, 65, 640, 343);
        }
        const stream = canvas.captureStream(10); window.__cameraStreams.push(stream);
        const timer = setInterval(() => { if (image) ctx.drawImage(image, 0, 65, 640, 343); else ctx.fillRect(0, 0, 640, 480); }, 100);
        stream.getTracks().forEach(track => { const stop = track.stop.bind(track); track.stop = () => { clearInterval(timer); stop(); }; });
        return stream;
      }});
    ''')
    page = context.new_page()
    page.on('pageerror', lambda error: errors.append(str(error)))
    context.on('request', lambda request: errors.append('Unexpected external barcode request: ' + request.url) if request.url.startswith('http') and not request.url.startswith(BASE) else None)
    signup(page, 'Barkod Kullanıcısı', f'barcode-{uuid.uuid4().hex}@example.test')
    page.get_by_label('İşletme adı', exact=True).fill('Barkod Test İşletmesi')
    page.get_by_role('button', name='İşletmemi oluştur').click()
    expect(page.get_by_role('heading', name='Merhaba, Barkod')).to_be_visible()
    tenant = page.request.get(BASE + '/api/v1/tenants').json()[0]['tenantId']
    api_base = BASE + f'/api/v1/tenants/{tenant}'
    def post(path, body, posting=False):
        token = page.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']
        headers = {'X-CSRF-TOKEN': token}
        if posting:
            headers['Idempotency-Key'] = str(uuid.uuid4())
        response = page.request.post(api_base + path, headers=headers, data=body)
        assert response.status == 201, response.text()
        return response.json()
    stock = post('/products', {'sku': 'BAR-1', 'name': 'Barkodlu ürün', 'unitPrice': 120, 'taxRate': 20, 'priceMode': 'TaxInclusive'})
    camera = post('/products', {'sku': 'CAM-1', 'name': 'Kamera hizmeti', 'barcode': '4006381333931', 'kind': 'Service', 'unitPrice': 50, 'taxRate': 20, 'priceMode': 'TaxInclusive'})
    party = post('/parties', {'code': 'BAR-CARI', 'name': 'Barkod carisi', 'isCustomer': True, 'isSupplier': True})
    post('/goods-receipts', {'supplierId': party['id'], 'operationDate': '2026-10-20', 'lines': [{'productId': stock['id'], 'quantity': 10, 'unitPrice': 40, 'taxRate': 20, 'priceMode': 'TaxInclusive'}]}, True)
    page.reload()
    expect(page.get_by_role('heading', name='Merhaba, Barkod')).to_be_visible()
    nav(page, 'Ürünler')
    page.get_by_role('button', name='Barkodlu ürün ayrıntıları', exact=True).click()
    dialog = page.get_by_role('dialog')
    dialog.get_by_role('button', name='Barkod düzenle', exact=True).click()
    dialog.get_by_label('Ürün barkodu', exact=True).fill('4006381333931')
    dialog.get_by_role('button', name='Barkodu kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('başka bir üründe')
    dialog.get_by_label('Ürün barkodu', exact=True).fill('0000123')
    # Stale edits reload the latest version instead of overwriting a concurrent change.
    info = page.request.get(api_base + '/products/' + stock['id']).json()
    token = page.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']
    changed = page.request.put(api_base + '/products/' + stock['id'] + '/barcode', headers={'X-CSRF-TOKEN': token}, data={'barcode': 'OTHER-SESSION', 'version': info['version']})
    assert changed.status == 200, changed.text()
    dialog.get_by_role('button', name='Barkodu kaydet', exact=True).click()
    expect(dialog.get_by_label('Ürün barkodu', exact=True)).to_have_value('OTHER-SESSION')
    dialog.get_by_label('Ürün barkodu', exact=True).fill('0000123')
    dialog.get_by_role('button', name='Barkodu kaydet', exact=True).click()
    expect(dialog).to_contain_text('0000123')
    dialog.get_by_role('button', name='Barkod düzenle', exact=True).click()
    dialog.get_by_label('Ürün barkodu', exact=True).fill('')
    dialog.get_by_role('button', name='Barkodu kaydet', exact=True).click()
    expect(dialog.get_by_role('button', name='Barkod düzenle', exact=True)).to_be_visible()
    assert page.request.get(api_base + '/products/' + stock['id']).json()['barcode'] is None
    dialog.get_by_role('button', name='Barkod düzenle', exact=True).click()
    dialog.get_by_label('Ürün barkodu', exact=True).fill('0000123')
    dialog.get_by_role('button', name='Barkodu kaydet', exact=True).click()
    expect(dialog).to_contain_text('0000123')
    dialog.get_by_role('button', name='Tamam', exact=True).click()
    nav(page, 'Satışlar')
    page.get_by_role('button', name='Yeni satış', exact=True).click()
    dialog = page.get_by_role('dialog')
    dialog.get_by_label('Müşteri', exact=True).select_option(party['id'])
    barcode = dialog.get_by_label('Barkod', exact=True)
    def scan(code):
        barcode.fill(code); barcode.press('Enter')
        expect(dialog.locator('#barcode-status')).not_to_contain_text('Barkod aranıyor')
        expect(barcode).to_be_enabled()
    scan('0000123')
    rows = dialog.locator('[data-receipt-line]')
    expect(rows).to_have_count(1)
    expect(rows.first.get_by_label('Ürün', exact=True)).to_have_value(stock['id'])
    expect(rows.first.get_by_label('Birim satış fiyatı (₺)', exact=True)).to_have_value('120')
    rows.first.get_by_label('Birim satış fiyatı (₺)', exact=True).fill('99')
    scan('0000123')
    expect(rows.first.get_by_label('Miktar', exact=True)).to_have_value('2')
    expect(rows.first.get_by_label('Birim satış fiyatı (₺)', exact=True)).to_have_value('99')
    scan('123')
    expect(dialog.locator('#barcode-status')).to_contain_text('aktif ürün bulunamadı')
    expect(rows).to_have_count(1)
    assert page.request.get(api_base + '/sales').json() == [], 'Barkod Enter tuşu satış kaydetmemeli.'
    page.route('**/products/by-barcode?*', lambda route: route.fulfill(status=503, content_type='application/json', body='{"title":"temporary"}'), times=1)
    scan('0000123')
    expect(dialog.locator('#barcode-status')).to_contain_text('İşlem tamamlanamadı')
    expect(rows.first.get_by_label('Miktar', exact=True)).to_have_value('2')
    # A card created after the form loaded must be found and added safely to its options.
    fresh = post('/products', {'sku': 'FRESH-1', 'name': '<img src=x onerror=window.__barcodeXss=1>', 'barcode': '+Ab/12?&=#', 'kind': 'Service', 'unitPrice': 12.3456, 'taxRate': 20, 'priceMode': 'TaxExclusive'})
    scan('+Ab/12?&=#')
    expect(rows).to_have_count(2)
    expect(rows.nth(1).get_by_label('Ürün', exact=True)).to_have_value(fresh['id'])
    expect(rows.nth(1).get_by_label('Birim satış fiyatı (₺)', exact=True)).to_have_value('12.3456')
    assert page.evaluate('window.__barcodeXss === undefined')
    expect(dialog.locator('img')).to_have_count(0)
    for mode, message in [('denied', 'Kamera izni verilmedi'), ('missing', 'Kamera bulunamadı'), ('busy', 'Kamera açılamadı')]:
        page.evaluate('(mode) => { window.__cameraMode = mode; }', mode)
        dialog.get_by_role('button', name='Kamerayla okut', exact=True).click()
        expect(dialog.locator('#barcode-status')).to_contain_text(message)
        expect(dialog.get_by_role('button', name='Kamerayla okut', exact=True)).to_be_enabled()
        expect(dialog.locator('#barcode-camera-region')).not_to_be_visible()
    page.evaluate("window.__cameraMode = 'barcode'")
    dialog.get_by_role('button', name='Kamerayla okut', exact=True).click()
    expect(rows).to_have_count(3, timeout=15000)
    expect(rows.nth(2).get_by_label('Ürün', exact=True)).to_have_value(camera['id'])
    expect(rows.nth(2).get_by_label('Miktar', exact=True)).to_have_value('1')
    expect(dialog.locator('#barcode-camera-region')).not_to_be_visible()
    assert page.evaluate("window.__cameraStreams.every(s => s.getTracks().every(t => t.readyState === 'ended'))")
    assert page.evaluate('window.__cameraConstraints.audio === false')
    page.wait_for_timeout(700)
    expect(rows.nth(2).get_by_label('Miktar', exact=True)).to_have_value('1')
    page.set_viewport_size({'width': 390, 'height': 844})
    no_overflow(page)
    page.screenshot(path=str(ARTIFACTS / 'barkod-satis-telefon.png'), full_page=True, animations='disabled')
    assert page.request.get(api_base + '/sales').json() == []
    assert page.request.get(api_base + '/products/' + stock['id']).json()['stockQuantity'] == 10
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    expect(dialog).not_to_be_visible()
    sales = page.request.get(api_base + '/sales').json()
    assert len(sales) == 1 and len(sales[0]['lines']) == 3
    assert next(x for x in sales[0]['lines'] if x['productId'] == stock['id'])['quantity'] == 2
    assert page.request.get(api_base + '/products/' + stock['id']).json()['stockQuantity'] == 8
    # Closing an active camera releases its media tracks.
    page.get_by_role('button', name='Yeni satış', exact=True).click()
    page.evaluate("window.__cameraMode = 'blank'")
    dialog.get_by_role('button', name='Kamerayla okut', exact=True).click()
    expect(dialog.locator('#barcode-status')).to_contain_text('Barkodun tamamını')
    dialog.get_by_role('button', name='Kamerayı kapat', exact=True).click()
    assert page.evaluate("window.__cameraStreams.every(s => s.getTracks().every(t => t.readyState === 'ended'))")
    # A permission request resolved after dismissal must not leave a camera running.
    page.evaluate("window.__cameraMode = 'late'")
    dialog.get_by_role('button', name='Kamerayla okut', exact=True).click()
    page.wait_for_function("() => typeof window.__releaseCamera === 'function'")
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()
    page.evaluate('window.__releaseCamera()')
    page.wait_for_function("() => window.__cameraStreams.length >= 3 && window.__cameraStreams.every(s => s.getTracks().every(t => t.readyState === 'ended'))")
    # Escape dismissal also shuts down the camera and does not post a second sale.
    page.get_by_role('button', name='Yeni satış', exact=True).click()
    page.evaluate("window.__cameraMode = 'blank'")
    dialog.get_by_role('button', name='Kamerayla okut', exact=True).click()
    expect(dialog.locator('#barcode-status')).to_contain_text('Barkodun tamamını')
    page.keyboard.press('Escape')
    expect(dialog).not_to_be_visible()
    assert page.evaluate("window.__cameraStreams.every(s => s.getTracks().every(t => t.readyState === 'ended'))")
    assert len(page.request.get(api_base + '/sales').json()) == 1
    # A late lookup must not populate a newly opened sale after the old form was closed.
    page.get_by_role('button', name='Yeni satış', exact=True).click()
    page.evaluate('''() => {
      window.__originalFetch = window.fetch;
      window.fetch = async (...args) => {
        const response = await window.__originalFetch(...args);
        if (String(args[0]).includes('/products/by-barcode?')) await new Promise(resolve => { window.__releaseLookup = resolve; });
        return response;
      };
    }''')
    barcode.fill('0000123'); barcode.press('Enter')
    page.wait_for_function("() => typeof window.__releaseLookup === 'function'")
    expect(dialog.get_by_role('button', name='Satışı kaydet', exact=True)).to_be_disabled()
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()
    page.get_by_role('button', name='Yeni satış', exact=True).click()
    page.evaluate('window.__releaseLookup(); window.fetch = window.__originalFetch;')
    page.wait_for_timeout(150)
    expect(dialog.locator('[data-receipt-line]')).to_have_count(1)
    expect(dialog.get_by_label('Ürün', exact=True)).to_have_value('')
    # Missing camera APIs leave the manual path usable.
    page.evaluate("window.__savedMedia = navigator.mediaDevices; Object.defineProperty(navigator, 'mediaDevices', { configurable: true, value: undefined })")
    dialog.get_by_role('button', name='Kamerayla okut', exact=True).click()
    expect(dialog.locator('#barcode-status')).to_contain_text('Kamera bu adreste kullanılamıyor')
    expect(barcode).to_be_enabled()
    page.evaluate("Object.defineProperty(navigator, 'mediaDevices', { configurable: true, value: window.__savedMedia }); window.__cameraMode = 'blank';")
    # Backgrounding the document stops capture, including the decoding loop.
    dialog.get_by_role('button', name='Kamerayla okut', exact=True).click()
    expect(dialog.locator('#barcode-status')).to_contain_text('Barkodun tamamını')
    page.evaluate("Object.defineProperty(document, 'hidden', { configurable: true, value: true }); document.dispatchEvent(new Event('visibilitychange'))")
    assert page.evaluate("window.__cameraStreams.every(s => s.getTracks().every(t => t.readyState === 'ended'))")
    page.evaluate("delete document.hidden")
    expect(dialog.locator('#barcode-camera-region')).not_to_be_visible()
    # Timeout is verified with virtual time instead of waiting 45 seconds.
    page.clock.install()
    dialog.get_by_role('button', name='Kamerayla okut', exact=True).click()
    expect(dialog.locator('#barcode-status')).to_contain_text('Barkodun tamamını')
    page.clock.fast_forward(46000)
    expect(dialog.locator('#barcode-status')).to_contain_text('Kamera süresi doldu')
    assert page.evaluate("window.__cameraStreams.every(s => s.getTracks().every(t => t.readyState === 'ended'))")
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()
    context.close()


def receivables_flow(browser, errors):
    context = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR', timezone_id='Europe/Istanbul')
    page = context.new_page(); page.on('pageerror', lambda error: errors.append(str(error)))
    signup(page, 'Vade Kullanıcısı', f'due-{uuid.uuid4().hex}@example.test')
    page.get_by_label('İşletme adı', exact=True).fill('Vade Test İşletmesi')
    page.get_by_role('button', name='İşletmemi oluştur').click()
    expect(page.get_by_role('heading', name='Merhaba, Vade')).to_be_visible()
    tenant = page.request.get(BASE + '/api/v1/tenants').json()[0]['tenantId']
    api_base = BASE + f'/api/v1/tenants/{tenant}'
    today = date.fromisoformat(page.request.get(api_base + '/sales/receivables').json()['today'])
    day = lambda delta: (today + timedelta(days=delta)).isoformat()
    page.clock.set_fixed_time(day(0) + 'T09:00:00Z')
    def post(path, body, posting=False):
        token = page.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']
        headers = {'X-CSRF-TOKEN': token}
        if posting: headers['Idempotency-Key'] = str(uuid.uuid4())
        response = page.request.post(api_base + path, headers=headers, data=body)
        assert response.status == 201, response.text()
        return response.json()
    customer = post('/parties', {'code': 'VADE-CARI', 'name': 'Vade <img src=x onerror=window.__dueXss=1>', 'isCustomer': True, 'isSupplier': False})
    product = post('/products', {'sku': 'VADE-URUN', 'name': 'Vade hizmeti', 'kind': 'Service', 'unitPrice': 100, 'taxRate': 0, 'priceMode': 'TaxInclusive'})
    account = post('/financial-accounts', {'code': 'VADE-KASA', 'name': 'Vade kasası', 'kind': 'Cash', 'openingDate': day(-2), 'openingBalance': 0}, True)['account']
    page.reload(); expect(page.get_by_role('heading', name='Merhaba, Vade')).to_be_visible()
    nav(page, 'Satışlar'); page.get_by_role('button', name='Yeni satış', exact=True).click()
    dialog = page.get_by_role('dialog')
    dialog.get_by_label('Müşteri', exact=True).select_option(customer['id'])
    dialog.get_by_label('İşlem tarihi', exact=True).fill(day(-1))
    dialog.get_by_label('Ürün', exact=True).select_option(product['id'])
    due = dialog.get_by_label('Vade tarihi (isteğe bağlı)', exact=True)
    due.fill(day(-2)); dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    assert due.evaluate('(x) => !x.validity.valid')
    assert page.request.get(api_base + '/sales').json() == []
    due.fill(day(0))
    def lost_response(route):
        result = route.fetch(); assert result.status == 201, result.text()
        route.fulfill(status=503, content_type='application/json', body='{"title":"lost response"}')
    page.route('**/sales', lost_response, times=1)
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('Önceki isteğin sonucu doğrulanmadı')
    page.reload(); page.get_by_role('button', name='Yeni satış', exact=True).click()
    expect(dialog).to_contain_text('Önceki isteğin sonucu henüz doğrulanmadı')
    dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
    expect(dialog).not_to_be_visible()
    sales = page.request.get(api_base + '/sales').json(); assert len(sales) == 1 and sales[0]['dueDate'] == day(0)
    due_today = sales[0]
    def sale(due_date):
        return post('/sales', {'customerId': customer['id'], 'operationDate': day(-2), 'dueDate': due_date,
            'lines': [{'productId': product['id'], 'quantity': 1, 'unitPrice': 100, 'taxRate': 0, 'priceMode': 'TaxInclusive'}]}, True)
    def payment(document, amount):
        return post('/sales/' + document['id'] + '/payments', {'amount': amount, 'method': 'Cash', 'accountId': account['id'], 'operationDate': day(0)}, True)
    overdue = sale(day(-1)); upcoming = sale(day(1)); sale(day(7)); sale(day(8)); sale(None)
    fully_paid = sale(day(-1)); fully_returned = sale(day(-1))
    payment(overdue, 40); payment(fully_paid, 100)
    post('/sales/' + upcoming['id'] + '/returns', {'operationDate': day(0), 'reason': 'Kısmi iade', 'lines': [{'saleLineId': upcoming['lines'][0]['id'], 'quantity': 0.25}]}, True)
    post('/sales/' + fully_returned['id'] + '/returns', {'operationDate': day(0), 'reason': 'Tam iade', 'lines': [{'saleLineId': fully_returned['lines'][0]['id'], 'quantity': 1}]}, True)
    page.get_by_role('button', name='Yenile', exact=True).click()
    expect(page.locator('#results-region')).to_contain_text(fully_returned['number'])
    page.get_by_role('button', name='Vade takibi', exact=True).click()
    expect(dialog.get_by_role('heading', name='Vade takibi', exact=True)).to_be_visible()
    expect(dialog.locator('.receivables-table tbody tr')).to_have_count(6)
    expect(dialog).to_contain_text('535,00')
    expect(dialog.locator('.receivables-table')).not_to_contain_text(fully_paid['number'])
    expect(dialog.locator('.receivables-table')).not_to_contain_text(fully_returned['number'])
    assert page.evaluate('window.__dueXss === undefined'); expect(dialog.locator('img')).to_have_count(0)
    page.screenshot(path=str(ARTIFACTS / 'vade-takibi-masaustu.png'), full_page=True)
    dialog.get_by_label('Vade durumu', exact=True).select_option('Upcoming'); dialog.get_by_role('button', name='Göster', exact=True).click()
    expect(dialog.locator('.receivables-table tbody tr')).to_have_count(2)
    expect(dialog).to_contain_text('175,00')
    dialog.get_by_label('Vade durumu', exact=True).select_option('DueToday'); dialog.get_by_role('button', name='Göster', exact=True).click()
    expect(dialog.locator('.receivables-table tbody tr')).to_have_count(1)
    page.set_viewport_size({'width': 390, 'height': 844}); no_overflow(page)
    page.screenshot(path=str(ARTIFACTS / 'vade-takibi-telefon.png'), full_page=True, animations='disabled')
    dialog.get_by_role('button', name=due_today['number'] + ' satışını aç', exact=True).click()
    expect(dialog).to_contain_text('Vade tarihi')
    # The customer-facing page carries the same immutable date.
    summary = context.new_page(); summary.goto(api_base + '/sales/' + due_today['id'] + '/summary/print')
    expect(summary.locator('.document-info')).to_contain_text('Vade tarihi'); summary.close()
    dialog.get_by_role('button', name='Tahsilat al', exact=True).click()
    dialog.get_by_label('Hesap', exact=True).select_option(account['id'])
    dialog.get_by_role('button', name='Tahsilatı kaydet', exact=True).click()
    expect(dialog.get_by_role('button', name='Tamam', exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Tamam', exact=True).click()
    remaining_today = page.request.get(api_base + '/sales/receivables?filter=DueToday')
    assert remaining_today.status == 200 and remaining_today.json()['totalCount'] == 0, remaining_today.text()
    page.get_by_role('button', name='Vade takibi', exact=True).click()
    dialog.get_by_label('Vade durumu', exact=True).select_option('DueToday'); dialog.get_by_role('button', name='Göster', exact=True).click()
    expect(dialog.get_by_role('heading', name='Bu durumda açık satış yok.', exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    page.set_viewport_size({'width': 1440, 'height': 1000})
    nav(page, 'Genel bakış')
    expect(page.locator('[aria-label="Vade özeti"]')).to_contain_text('60,00')
    page.locator('[aria-label="Vade özeti"] [data-filter="Overdue"]').click()
    expect(dialog.locator('.receivables-table tbody tr')).to_have_count(1)
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    # More than 100 open sales must be counted and reachable through report pagination.
    for _ in range(100): sale(None)
    page.get_by_role('button', name='Vade takibi', exact=True).click()
    expect(dialog.locator('.receivables-table tbody tr')).to_have_count(50)
    expect(dialog).to_contain_text('105 satış')
    dialog.get_by_role('button', name='Sonraki', exact=True).click(); expect(dialog.locator('.receivables-table tbody tr')).to_have_count(50)
    dialog.get_by_role('button', name='Sonraki', exact=True).click(); expect(dialog.locator('.receivables-table tbody tr')).to_have_count(5)
    expect(dialog.get_by_role('button', name='Sonraki', exact=True)).to_be_disabled()
    page.route('**/sales/receivables?*', lambda route: route.fulfill(status=503, content_type='application/json', body='{"title":"temporary"}'), times=1)
    dialog.get_by_role('button', name='Göster', exact=True).click(); expect(dialog.get_by_role('alert')).to_be_visible()
    dialog.get_by_role('button', name='Yeniden dene', exact=True).click(); expect(dialog.locator('.receivables-table tbody tr')).to_have_count(50)
    context.close()


def sale_draft_flow(browser, errors):
    context = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR', timezone_id='Europe/Istanbul')
    page = context.new_page(); page.on('pageerror', lambda error: errors.append(str(error)))
    signup(page, 'Taslak Kullanıcısı', f'draft-{uuid.uuid4().hex}@example.test')
    page.get_by_label('İşletme adı', exact=True).fill('Taslak İşletmesi'); page.get_by_role('button', name='İşletmemi oluştur').click()
    expect(page.get_by_role('heading', name='Merhaba, Taslak')).to_be_visible()
    tenant = page.request.get(BASE + '/api/v1/tenants').json()[0]['tenantId']; root = BASE + f'/api/v1/tenants/{tenant}'
    def send(path, body, method='post', financial=False):
        token = page.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']; headers = {'X-CSRF-TOKEN': token}
        if financial: headers['Idempotency-Key'] = str(uuid.uuid4())
        response = getattr(page.request, method)(root + path, headers=headers, data=body)
        assert response.status in (200,201), response.text()
        return response.json()
    card = send('/products', {'sku':'DRAFT-UI','name':'Taslak ürünü','unitPrice':120,'taxRate':20,'priceMode':'TaxInclusive','initialStockQuantity':10,'initialUnitCost':10,'initialStockDate':'2026-10-26'})
    accounts = {kind:send('/financial-accounts', {'code':'DRAFT-'+kind,'name':kind+' hesabı','kind':kind,'openingDate':'2000-01-01','openingBalance':0}, financial=True)['account']['id'] for kind in ('Cash','Pos')}
    page.get_by_role('button', name='Verileri yenile', exact=True).click(); expect(page.get_by_text('Taslak ürünü', exact=True)).to_be_visible()
    nav(page,'Satışlar'); page.get_by_role('button',name='Yeni satış',exact=True).click(); dialog=page.get_by_role('dialog')
    title='<img src=x onerror=window.__draftXss=1>'
    dialog.get_by_label('Sepet adı (isteğe bağlı)',exact=True).fill(title)
    dialog.get_by_label('Müşteri',exact=True).select_option('general'); dialog.get_by_label('İşlem tarihi',exact=True).fill('2026-10-26')
    row=dialog.locator('[data-receipt-line]').first; row.locator('[name=productId]').select_option(card['id'])
    row.locator('[name=quantity]').fill('3'); row.locator('[name=unitPrice]').fill('100,00')
    row.get_by_label('Satır iskontosu',exact=True).select_option('Percentage'); row.get_by_label('İskonto değeri',exact=True).fill('10'); row.get_by_label('İskonto nedeni',exact=True).fill('Taslak kampanyası')
    dialog.get_by_label('Ödemeyi böl (karma ödeme)',exact=True).check(); parts=dialog.locator('[data-checkout-part]')
    parts.nth(0).locator('[name=splitAccountId]').select_option(accounts['Cash']); parts.nth(0).locator('[name=splitAmount]').fill('100')
    parts.nth(1).locator('[name=splitAccountId]').select_option(accounts['Pos']); parts.nth(1).locator('[name=splitAmount]').fill('170')
    expect(dialog.locator('[data-draft-status]')).to_contain_text('kaydedildi')
    page.reload(); expect(page.get_by_role('heading',name='Satışlar',exact=True)).to_be_visible(); page.get_by_role('button',name='Yeni satış',exact=True).click()
    expect(dialog.get_by_label('Sepet adı (isteğe bağlı)',exact=True)).to_have_value(title)
    expect(dialog.locator('[name=quantity]')).to_have_value('3'); expect(dialog.locator('[name=unitPrice]')).to_have_value('100,00')
    expect(dialog.locator('[name=discountReason]')).to_have_value('Taslak kampanyası')
    expect(dialog.locator('[name=splitAmount]').nth(1)).to_have_value('170')
    assert page.request.get(root+'/sales').json()==[] and page.request.get(root+'/products/'+card['id']).json()['stockQuantity']==10
    dialog.get_by_role('button',name='Beklet ve yeni satış',exact=True).click()
    expect(dialog.get_by_label('Müşteri',exact=True)).to_have_value('')
    dialog.get_by_label('Sepet adı (isteğe bağlı)',exact=True).fill('İkinci sepet')
    dialog.get_by_label('Müşteri',exact=True).select_option('general'); dialog.get_by_label('Tahsilat hesabı',exact=True).select_option(accounts['Cash'])
    dialog.locator('[name=productId]').select_option(card['id'])
    dialog.get_by_role('button',name='Beklet ve yeni satış',exact=True).click(); dialog.get_by_role('button',name='Sepetler',exact=True).click()
    expect(dialog.locator('[data-action=open-sale-draft]')).to_have_count(2); assert not page.evaluate('window.__draftXss'); expect(dialog.locator('img')).to_have_count(0)
    def open_first(p):
        d=p.get_by_role('dialog'); d.locator('article').filter(has=p.get_by_role('heading',name=title,exact=True)).get_by_role('button',name='Sepeti aç',exact=True).click()
    open_first(page)
    page2=context.new_page(); page2.on('pageerror',lambda error:errors.append(str(error))); page2.goto(BASE+'/#sales')
    expect(page2.get_by_role('heading',name='Satışlar',exact=True)).to_be_visible(); page2.get_by_role('button',name='Sepetler',exact=True).click(); open_first(page2)
    d2=page2.get_by_role('dialog'); d2.get_by_label('Açıklama / referans (isteğe bağlı)',exact=True).fill('Diğer sekmenin notu')
    expect(d2.locator('[data-draft-status]')).to_contain_text('kaydedildi')
    expect(dialog.locator('[data-draft-status]')).to_contain_text('başka')
    dialog.get_by_role('button',name='Satışı kaydet',exact=True).click(); expect(dialog.get_by_role('alert')).to_contain_text('başka')
    assert page.request.get(root+'/sales').json()==[]
    d2.get_by_role('button',name='Pencereyi kapat',exact=True).click()
    dialog.get_by_role('button',name='Sepetler',exact=True).click(); open_first(page)
    expect(dialog.get_by_label('Açıklama / referans (isteğe bağlı)',exact=True)).to_have_value('Diğer sekmenin notu')
    current=page.request.get(root+'/products/'+card['id']).json()
    send('/products/'+card['id'], {'name':'Güncel ürün','unitPrice':150,'taxRate':20,'priceMode':'TaxInclusive','category':None,'brand':None,'version':current['version'],'reason':'Fiyat güncellemesi'},'put')
    dialog.get_by_role('button',name='Pencereyi kapat',exact=True).click(); page.get_by_role('button',name='Sepetler',exact=True).click(); open_first(page)
    expect(dialog.locator('[data-draft-warnings]')).to_contain_text('değişti')
    expect(dialog.locator('[name=unitPrice]')).to_have_value('100,00')
    dialog.get_by_role('button',name='Satışı kaydet',exact=True).click(); assert page.request.get(root+'/sales').json()==[]
    dialog.get_by_role('button',name='Güncel kart fiyatlarını uygula',exact=True).click()
    expect(dialog.locator('[name=unitPrice]')).to_have_value('150')
    dialog.locator('[data-checkout-part]').nth(1).get_by_role('button',name='Kalanı bu satıra yaz',exact=True).click()
    assert page.request.get(root+'/sales').json()==[]
    send('/sales', {'useGeneralCustomer':True,'operationDate':'2026-10-26','lines':[{'productId':card['id'],'quantity':9,'unitPrice':150,'taxRate':20,'priceMode':'TaxInclusive'}],'immediatePayment':{'accountId':accounts['Cash'],'method':'Cash'}},financial=True)
    dialog.get_by_role('button',name='Pencereyi kapat',exact=True).click(); page.get_by_role('button',name='Sepetler',exact=True).click(); open_first(page)
    expect(dialog.locator('[data-draft-warnings]')).to_contain_text('güncel stok 1')
    dialog.get_by_role('button',name='Satışı kaydet',exact=True).click(); assert len(page.request.get(root+'/sales').json())==1
    dialog.locator('[name=quantity]').fill('1'); dialog.locator('[data-checkout-part]').nth(1).get_by_role('button',name='Kalanı bu satıra yaz',exact=True).click()
    expect(dialog.locator('[name=splitAmount]').nth(1)).to_have_value('35.00')
    page.set_viewport_size({'width':390,'height':844}); no_overflow(page); page.screenshot(path=str(ARTIFACTS/'sepet-taslagi-telefon.png'),full_page=True)
    def lose(route):
        response=route.fetch(); assert response.status==201,response.text()
        route.fulfill(status=503,content_type='application/json',body='{"title":"lost response"}')
    page.route('**/sales',lose,times=1); dialog.get_by_role('button',name='Satışı kaydet',exact=True).click(); expect(dialog.get_by_role('alert')).to_be_visible()
    page2.get_by_role('button',name='Sepetler',exact=True).click(); open_first(page2)
    expect(d2).to_contain_text('Kesinleşmiş satış')
    assert len(page.request.get(root+'/sales').json())==2
    page.reload(); expect(page.get_by_role('heading',name='Satışlar',exact=True)).to_be_visible(); page.get_by_role('button',name='Yeni satış',exact=True).click()
    dialog.get_by_role('button',name='Kaydı kontrol et / tekrar dene',exact=True).click(); expect(dialog).not_to_be_visible()
    assert len(page.request.get(root+'/sales').json())==2 and page.request.get(root+'/products/'+card['id']).json()['stockQuantity']==0
    current=page.request.get(root+'/products/'+card['id']).json(); send('/products/'+card['id']+'/status',{'isActive':False,'version':current['version'],'reason':'Satıştan kaldırıldı'},'put')
    page.get_by_role('button',name='Sepetler',exact=True).click(); dialog.get_by_role('button',name='Sepeti aç',exact=True).click()
    expect(dialog.locator('[data-draft-warnings]')).to_contain_text('arşivde')
    dialog.get_by_role('button',name='Satışı kaydet',exact=True).click(); assert len(page.request.get(root+'/sales').json())==2
    dialog.get_by_role('button',name='Vazgeç',exact=True).click(); expect(dialog).not_to_be_visible()
    page.set_viewport_size({'width':1440,'height':1000})
    service=send('/products',{'sku':'DRAFT-SERVICE','name':'Hizmet','kind':'Service','unitPrice':20,'taxRate':0,'priceMode':'TaxExclusive'})
    customer=send('/parties',{'code':'DRAFT-CREDIT','name':'Vadeli müşteri','isCustomer':True,'isSupplier':False})
    page.get_by_role('button',name='Yeni satış',exact=True).click(); dialog.get_by_label('Müşteri',exact=True).select_option(customer['id'])
    dialog.get_by_label('Sepet adı (isteğe bağlı)',exact=True).fill('Yarım sepet')
    dialog.get_by_label('İşlem tarihi',exact=True).fill('2026-10-24'); dialog.get_by_label('Vade tarihi (isteğe bağlı)',exact=True).fill('2026-10-25')
    dialog.locator('[name=productId]').select_option(service['id']); dialog.locator('[name=unitPrice]').fill('12,')
    page.reload(); expect(page.get_by_role('heading',name='Satışlar',exact=True)).to_be_visible(); page.get_by_role('button',name='Yeni satış',exact=True).click()
    expect(dialog.locator('[name=unitPrice]')).to_have_value('12,'); expect(dialog.locator('[name=dueDate]')).to_have_value('2026-10-25')
    assert dialog.locator('[name=dueDate]').evaluate('(e)=>e.validity.valid')
    assert len(page.request.get(root+'/sales').json())==2
    dialog.get_by_role('button',name='Vazgeç',exact=True).click(); expect(dialog).not_to_be_visible()
    fractional=page.evaluate("""async () => { const {draftReview}=await import('/assets/sale-draft-ui.js'); return draftReview({customerId:'',lines:[{productId:'P',quantity:'0.1'},{productId:'P',quantity:'0.2'}]},[{id:'P',isActive:true,kind:'Stock',stockQuantity:0.3,unit:'Kg',sku:'P'}],[]).errors; }""")
    assert fractional==[],fractional
    page.evaluate("""() => {window.__draftSetItem=Storage.prototype.setItem; Storage.prototype.setItem=function(k,v){if(k.startsWith('islek.sale-drafts.v1.')&&!k.endsWith('.current')) throw new DOMException('Quota','QuotaExceededError'); return window.__draftSetItem.call(this,k,v);};}""")
    page.get_by_role('button',name='Yeni satış',exact=True).click(); dialog.get_by_label('Müşteri',exact=True).select_option('general'); dialog.get_by_label('Tahsilat hesabı',exact=True).select_option(accounts['Cash']); dialog.locator('[name=productId]').select_option(service['id'])
    expect(dialog.locator('[data-draft-status]')).to_contain_text('kaydedilemedi')
    dialog.get_by_role('button',name='Satışı kaydet',exact=True).click(); expect(dialog.get_by_role('alert')).to_contain_text('kaydedilemedi'); assert len(page.request.get(root+'/sales').json())==2
    dialog.get_by_role('button',name='Vazgeç',exact=True).click(); page.evaluate('() => { Storage.prototype.setItem=window.__draftSetItem; }')
    # Two identities in the same business use different keys; bounded storage rejects a 21st draft without loss.
    checks=page.evaluate("""async (tenant) => { const {DraftStore}=await import('/assets/sale-drafts.js'); const me=await (await fetch('/api/v1/auth/me')).json();
      const own=new DraftStore(me.userId,tenant), other=new DraftStore(crypto.randomUUID(),tenant);
      const ids=[]; const content={version:1,lines:[{}],payments:[]}; for(let i=0;i<20;i++){const id=crypto.randomUUID();ids.push(id);await other.save({id,title:'Limit '+i,status:'Held',content},0);}
      let rejected=false;try{await other.save({id:crypto.randomUUID(),title:'Overflow',content},0);}catch{rejected=true;}
      return {own:own.list().length,other:other.list().length,rejected}; }""",tenant)
    assert checks=={'own':0,'other':20,'rejected':True},checks
    token=page.request.get(BASE+'/api/v1/auth/csrf').json()['requestToken']; response=page.request.post(BASE+'/api/v1/tenants',headers={'X-CSRF-TOKEN':token},data={'name':'Diğer İşletme'}); assert response.status==201,response.text(); other_tenant=response.json()['tenantId']
    user_id=page.request.get(BASE+'/api/v1/auth/me').json()['userId']; page.evaluate('([u,t])=>sessionStorage.setItem(`islek.tenant.${u}`,t)',[user_id,other_tenant])
    page.goto(BASE+'/#sales'); expect(page.get_by_role('heading',name='Satışlar',exact=True)).to_be_visible(); page.get_by_role('button',name='Sepetler',exact=True).click()
    expect(dialog).to_contain_text('Henüz saklanan sepet yok.'); expect(dialog).not_to_contain_text('İkinci sepet')
    page2.close(); context.close()


def mixed_checkout_flow(browser, errors):
    context = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR', timezone_id='Europe/Istanbul')
    page = context.new_page(); page.on('pageerror', lambda error: errors.append(str(error)))
    signup(page, 'Karma Kullanıcısı', f'mixed-{uuid.uuid4().hex}@example.test')
    page.get_by_label('İşletme adı', exact=True).fill('Karma İşletmesi'); page.get_by_role('button', name='İşletmemi oluştur').click()
    expect(page.get_by_role('heading', name='Merhaba, Karma')).to_be_visible()
    tenant = page.request.get(BASE + '/api/v1/tenants').json()[0]['tenantId']; root = BASE + f'/api/v1/tenants/{tenant}'
    def post(path, body, financial=False):
        token = page.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']; headers = {'X-CSRF-TOKEN': token}
        if financial: headers['Idempotency-Key'] = str(uuid.uuid4())
        response = page.request.post(root + path, headers=headers, data=body); assert response.status == 201, response.text(); return response.json()
    card = post('/products', {'sku': 'MIX-UI', 'name': 'Karma ürün', 'unitPrice': 600, 'taxRate': 20, 'priceMode': 'TaxInclusive', 'initialStockQuantity': 10, 'initialUnitCost': 10, 'initialStockDate': '2026-10-24'})
    accounts = {kind: post('/financial-accounts', {'code': 'MIX-' + kind, 'name': kind + ' hesabı', 'kind': kind, 'openingDate': '2000-01-01', 'openingBalance': 0}, True)['account']['id'] for kind in ('Cash', 'Pos', 'Bank')}
    page.get_by_role('button', name='Verileri yenile', exact=True).click(); expect(page.get_by_text('Karma ürün', exact=True)).to_be_visible()
    totals = page.evaluate("""async () => { const {saleTotalCents}=await import('/assets/sale-totals.js'); return [
      {quantity:'1',unitPrice:'1.005',taxRate:'0',priceMode:'TaxExclusive'},
      {quantity:'2',unitPrice:'120',taxRate:'20',priceMode:'TaxInclusive',discountKind:'Percentage',discountValue:'10'},
      {quantity:'2',unitPrice:'120',taxRate:'20',priceMode:'TaxExclusive',discountKind:'Amount',discountValue:'24'},
      {quantity:'0.1234',unitPrice:'12.3456',taxRate:'20',priceMode:'TaxInclusive',discountKind:'Percentage',discountValue:'12.5'}
    ].map(line=>saleTotalCents([line]).toString()); }""")
    assert totals == ['101','21600','25920','133'], totals
    nav(page, 'Satışlar'); page.get_by_role('button', name='Yeni satış', exact=True).click(); dialog = page.get_by_role('dialog')
    dialog.get_by_label('Müşteri', exact=True).select_option('general'); dialog.get_by_label('İşlem tarihi', exact=True).fill('2026-10-24')
    product_row = dialog.locator('[data-receipt-line]').first; product_row.locator('[name=productId]').select_option(card['id']); product_row.locator('[name=quantity]').fill('2')
    product_row.get_by_label('Satır iskontosu', exact=True).select_option('Amount'); product_row.get_by_label('İskonto değeri', exact=True).fill('200'); product_row.get_by_label('İskonto nedeni', exact=True).fill('Karma kampanya')
    dialog.get_by_label('Ödemeyi böl (karma ödeme)', exact=True).check()
    rows = dialog.locator('[data-checkout-part]'); expect(rows).to_have_count(2)
    rows.nth(0).locator('[name=splitAccountId]').select_option(accounts['Cash']); rows.nth(0).locator('[name=splitAmount]').fill('300')
    rows.nth(1).locator('[name=splitAccountId]').select_option(accounts['Pos']); rows.nth(1).locator('[name=splitAmount]').fill('600')
    expect(dialog.locator('[data-split-preview]')).to_contain_text('Kalan:')
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click(); assert page.request.get(root + '/sales').json() == []
    rows.nth(1).get_by_role('button', name='Kalanı bu satıra yaz', exact=True).click(); expect(rows.nth(1).locator('[name=splitAmount]')).to_have_value('700.00')
    dialog.get_by_role('button', name='Ödeme satırı ekle', exact=True).click(); expect(rows).to_have_count(3)
    rows.nth(2).locator('[name=splitMethod]').select_option('Bank'); rows.nth(2).locator('[name=splitAccountId]').select_option(accounts['Bank']); rows.nth(2).locator('[name=splitAmount]').fill('200')
    expect(dialog.locator('[data-split-preview]')).to_contain_text('Fazla ödeme:')
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click(); assert page.request.get(root + '/sales').json() == []
    rows.nth(1).locator('[name=splitAmount]').fill('500')
    page.set_viewport_size({'width': 390, 'height': 844}); no_overflow(page); page.screenshot(path=str(ARTIFACTS / 'karma-odeme-formu-telefon.png'), full_page=True)
    def lost_response(route):
        response = route.fetch(); assert response.status == 201, response.text()
        assert response.json()['paidAmount'] == 1000 and response.json()['remainingAmount'] == 0
        route.fulfill(status=503, content_type='application/json', body='{"title":"lost response"}')
    page.route('**/sales', lost_response, times=1); dialog.get_by_role('button', name='Satışı kaydet', exact=True).click(); expect(dialog.get_by_role('alert')).to_be_visible()
    page.reload(); expect(page.get_by_role('heading', name='Satışlar', exact=True)).to_be_visible(); page.get_by_role('button', name='Yeni satış', exact=True).click()
    expect(dialog).to_contain_text('Karma ödeme'); expect(dialog).to_contain_text('MIX-CASH'); expect(dialog).to_contain_text('MIX-POS'); expect(dialog).to_contain_text('MIX-BANK')
    dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click(); expect(dialog).not_to_be_visible()
    sales = page.request.get(root + '/sales').json(); assert len(sales) == 1
    sale = sales[0]; payments = page.request.get(root + '/sales/' + sale['id'] + '/payments').json()['payments']
    assert len(payments) == 3 and sum(p['amount'] for p in payments) == 1000
    assert {p['accountId']:p['amount'] for p in payments} == {accounts['Cash']:300, accounts['Pos']:500, accounts['Bank']:200}
    assert page.request.get(root + '/products/' + card['id']).json()['stockQuantity'] == 8
    page.get_by_role('button', name=sale['number'] + ' ayrıntıları', exact=True).click()
    for payment in payments: expect(dialog).to_contain_text(payment['number'])
    no_overflow(page); page.screenshot(path=str(ARTIFACTS / 'karma-odeme-detay-telefon.png'), full_page=True)
    summary = page.request.get(root + '/sales/' + sale['id'] + '/summary').json(); assert len(summary['payments']) == 3
    dialog.get_by_role('button', name='Tamam', exact=True).click(); page.set_viewport_size({'width': 1440, 'height': 1000})
    page.get_by_role('button', name='Yeni satış', exact=True).click(); dialog.get_by_label('Müşteri', exact=True).select_option('general'); dialog.get_by_label('İşlem tarihi', exact=True).fill('2026-10-24')
    row = dialog.locator('[data-receipt-line]').first; row.locator('[name=productId]').select_option(card['id']); row.locator('[name=unitPrice]').fill('1,005'); row.locator('[name=taxRate]').fill('0'); row.locator('[name=priceMode]').select_option('TaxExclusive')
    expect(dialog.locator('#receipt-preview')).to_contain_text('1,01')
    dialog.get_by_label('Ödemeyi böl (karma ödeme)', exact=True).check(); rows = dialog.locator('[data-checkout-part]')
    rows.nth(0).locator('[name=splitAccountId]').select_option(accounts['Cash']); rows.nth(0).locator('[name=splitAmount]').fill('0,50')
    rows.nth(1).locator('[name=splitAccountId]').select_option(accounts['Pos']); rows.nth(1).get_by_role('button', name='Kalanı bu satıra yaz', exact=True).click()
    expect(rows.nth(1).locator('[name=splitAmount]')).to_have_value('0.51')
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click(); expect(dialog).not_to_be_visible()
    assert any(x['paidAmount'] == 1.01 for x in page.request.get(root + '/sales').json())
    customer = post('/parties', {'code':'CREDIT','name':'Veresiye müşteri','isCustomer':True,'isSupplier':False}); page.get_by_role('button', name='Yenile', exact=True).click()
    page.get_by_role('button', name='Yeni satış', exact=True).click(); dialog.get_by_label('Müşteri', exact=True).select_option(customer['id'])
    dialog.get_by_label('Satış şekli', exact=True).select_option('Immediate'); dialog.get_by_label('Ödemeyi böl (karma ödeme)', exact=True).check()
    dialog.get_by_label('Satış şekli', exact=True).select_option('Credit'); expect(dialog.locator('[name=splitAmount]').first).to_be_disabled()
    dialog.locator('[data-receipt-line] [name=productId]').select_option(card['id']); dialog.get_by_label('İşlem tarihi', exact=True).fill('2026-10-24')
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click(); expect(dialog).not_to_be_visible()
    credit = next(x for x in page.request.get(root + '/sales').json() if x['customerId'] == customer['id']); assert credit['remainingAmount'] == 600 and credit['paidAmount'] == 0
    context.close()


def discount_flow(browser, errors):
    context = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR', timezone_id='Europe/Istanbul')
    page = context.new_page(); page.on('pageerror', lambda error: errors.append(str(error)))
    signup(page, 'İskonto Kullanıcısı', f'discount-{uuid.uuid4().hex}@example.test')
    page.get_by_label('İşletme adı', exact=True).fill('İskonto İşletmesi')
    page.get_by_role('button', name='İşletmemi oluştur').click()
    expect(page.get_by_role('heading', name='Merhaba, İskonto')).to_be_visible()
    tenant = page.request.get(BASE + '/api/v1/tenants').json()[0]['tenantId']; root = BASE + f'/api/v1/tenants/{tenant}'
    def post(path, body, financial=False):
        token = page.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']; headers = {'X-CSRF-TOKEN': token}
        if financial: headers['Idempotency-Key'] = str(uuid.uuid4())
        response = page.request.post(root + path, headers=headers, data=body)
        assert response.status == 201, response.text()
        return response.json()
    card = post('/products', {'sku': 'DISCOUNT-UI', 'name': 'İndirimli ürün', 'unitPrice': 120, 'taxRate': 20, 'priceMode': 'TaxInclusive', 'initialStockQuantity': 10, 'initialUnitCost': 10, 'initialStockDate': '2026-10-24'})
    account = post('/financial-accounts', {'code': 'DISCOUNT-CASH', 'name': 'İskonto kasası', 'kind': 'Cash', 'openingDate': '2000-01-01', 'openingBalance': 0}, True)['account']['id']
    page.get_by_role('button', name='Verileri yenile', exact=True).click(); expect(page.get_by_text('İndirimli ürün', exact=True)).to_be_visible()
    nav(page, 'Satışlar'); page.get_by_role('button', name='Yeni satış', exact=True).click(); dialog = page.get_by_role('dialog')
    dialog.get_by_label('Müşteri', exact=True).select_option('general'); dialog.get_by_label('Tahsilat hesabı', exact=True).select_option(account)
    dialog.get_by_label('İşlem tarihi', exact=True).fill('2026-10-24')
    row = dialog.locator('[data-receipt-line]').first
    row.locator('[name=productId]').select_option(card['id']); row.locator('[name=quantity]').fill('2')
    row.get_by_label('Satır iskontosu', exact=True).select_option('Percentage')
    row.get_by_label('İskonto değeri', exact=True).fill('10')
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    assert page.request.get(root + '/sales').json() == [], 'İskonto nedeni olmadan kayıt oluştu.'
    row.get_by_label('İskonto nedeni', exact=True).fill('PRIVATE-DISCOUNT-UI')
    expect(dialog.locator('#receipt-preview')).to_contain_text('216,00')
    page.set_viewport_size({'width': 390, 'height': 844}); no_overflow(page)
    page.screenshot(path=str(ARTIFACTS / 'iskonto-satis-formu-telefon.png'), full_page=True)
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click(); expect(dialog).not_to_be_visible()
    sale = page.request.get(root + '/sales').json()[0]
    assert sale['paidAmount'] == 216 and sale['remainingAmount'] == 0 and sale['lines'][0]['discountAmount'] == 24
    page.get_by_role('button', name=sale['number'] + ' ayrıntıları', exact=True).click()
    expect(dialog).to_contain_text('İskonto: %10'); expect(dialog).to_contain_text('PRIVATE-DISCOUNT-UI')
    no_overflow(page); page.screenshot(path=str(ARTIFACTS / 'iskonto-satis-detay-telefon.png'), full_page=True)
    preview = context.new_page(); preview.goto(root + '/sales/' + sale['id'] + '/summary/print')
    expect(preview.locator('.sale-lines')).to_contain_text('İskonto: %10')
    expect(preview.locator('.sale-lines')).to_contain_text('216,00')
    assert 'PRIVATE-DISCOUNT-UI' not in preview.content()
    preview.close()
    dialog.get_by_role('button', name='Ürün iadesi', exact=True).click()
    expect(dialog).to_contain_text('İskontolu satır toplamı:')
    dialog.locator('[data-return-line]').fill('1'); dialog.get_by_label('İade nedeni', exact=True).fill('İskontolu ürün iadesi')
    dialog.get_by_role('button', name='İadeyi kaydet', exact=True).click()
    expect(dialog.get_by_role('heading', name=sale['number'], exact=True)).to_be_visible()
    current = page.request.get(root + '/sales/' + sale['id']).json()
    assert current['returnedAmount'] == 108 and current['refundDueAmount'] == 108
    returned = page.request.get(root + '/sales/' + sale['id'] + '/returns').json()['returns'][0]['lines'][0]
    assert returned['discountAmount'] == 12 and returned['discountNetAmount'] == 10
    dialog.get_by_role('button', name='Tamam', exact=True).click()
    page.set_viewport_size({'width': 1440, 'height': 1000}); page.get_by_role('button', name='Yeni satış', exact=True).click()
    dialog.get_by_label('Müşteri', exact=True).select_option('general'); dialog.get_by_label('Tahsilat hesabı', exact=True).select_option(account)
    dialog.get_by_label('İşlem tarihi', exact=True).fill('2026-10-24'); row = dialog.locator('[data-receipt-line]').first
    row.locator('[name=productId]').select_option(card['id']); row.locator('[name=quantity]').fill('2')
    row.locator('[name=priceMode]').select_option('TaxExclusive')
    row.get_by_label('Satır iskontosu', exact=True).select_option('Amount'); row.get_by_label('İskonto değeri', exact=True).fill('241')
    row.get_by_label('İskonto nedeni', exact=True).fill('Tutar indirimi'); dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    assert len(page.request.get(root + '/sales').json()) == 1
    row.get_by_label('İskonto değeri', exact=True).fill('24'); expect(dialog.locator('#receipt-preview')).to_contain_text('259,20')
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click(); expect(dialog).not_to_be_visible()
    sales = page.request.get(root + '/sales').json(); assert len(sales) == 2
    assert any(x['paidAmount'] == 259.2 for x in sales)
    context.close()


def checkout_flow(browser, errors):
    context = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR', timezone_id='Europe/Istanbul')
    page = context.new_page(); page.on('pageerror', lambda error: errors.append(str(error)))
    signup(page, 'Peşin Kullanıcısı', f'checkout-{uuid.uuid4().hex}@example.test')
    page.get_by_label('İşletme adı', exact=True).fill('Peşin İşletmesi')
    page.get_by_role('button', name='İşletmemi oluştur').click()
    expect(page.get_by_role('heading', name='Merhaba, Peşin')).to_be_visible()
    tenant = page.request.get(BASE + '/api/v1/tenants').json()[0]['tenantId']
    root = BASE + f'/api/v1/tenants/{tenant}'
    def post(path, body, financial=False):
        token = page.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']
        headers = {'X-CSRF-TOKEN': token}
        if financial: headers['Idempotency-Key'] = str(uuid.uuid4())
        response = page.request.post(root + path, headers=headers, data=body)
        assert response.status == 201, response.text()
        return response.json()
    card = post('/products', {'sku': 'CHECKOUT-UI', 'name': 'Peşin Kılıf', 'barcode': '0012026', 'unitPrice': 120, 'taxRate': 20, 'priceMode': 'TaxInclusive', 'initialStockQuantity': 10, 'initialUnitCost': 10, 'initialStockDate': '2026-10-24'})
    page.get_by_role('button', name='Verileri yenile', exact=True).click()
    expect(page.get_by_text('Peşin Kılıf', exact=True)).to_be_visible()
    nav(page, 'Satışlar'); page.get_by_role('button', name='Yeni satış', exact=True).click()
    dialog = page.get_by_role('dialog')
    dialog.get_by_label('Müşteri', exact=True).select_option('general')
    expect(dialog.get_by_label('Satış şekli', exact=True)).to_have_value('Immediate')
    expect(dialog.get_by_label('Satış şekli', exact=True)).to_be_disabled()
    expect(dialog.get_by_label('Vade tarihi (isteğe bağlı)', exact=True)).not_to_be_visible()
    expect(dialog).to_contain_text('Bu yöntem için hesap yok')
    assert page.request.get(root + '/parties').json() == []
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()
    accounts = {}
    for kind in ('Cash', 'Pos', 'Bank'):
        accounts[kind] = post('/financial-accounts', {'code': 'CHECKOUT-' + kind, 'name': kind + ' hesabı', 'kind': kind, 'openingDate': '2000-01-01', 'openingBalance': 0}, True)['account']['id']
    page.get_by_role('button', name='Yeni satış', exact=True).click()
    dialog.get_by_label('Müşteri', exact=True).select_option('general')
    dialog.get_by_label('İşlem tarihi', exact=True).fill('2026-10-24')
    row = dialog.locator('[data-receipt-line]').first
    row.locator('[name=productId]').select_option(card['id'])
    row.locator('[name=quantity]').fill('11')
    expect(dialog.get_by_label('Tahsilat hesabı', exact=True).locator('option')).to_have_count(2)
    dialog.get_by_label('Tahsilat hesabı', exact=True).select_option(accounts['Cash'])
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('stok yetersiz')
    assert page.request.get(root + '/sales').json() == []
    assert page.request.get(root + '/parties').json() == []
    expect(dialog.get_by_label('Satış şekli', exact=True)).to_be_disabled()
    row.locator('[name=quantity]').fill('2')
    expect(dialog.locator('#receipt-preview')).to_contain_text('Peşin tahsil edilecek')
    def lost_checkout(route):
        response = route.fetch(); assert response.status == 201, response.text()
        assert response.json()['paidAmount'] == 240 and response.json()['remainingAmount'] == 0
        route.fulfill(status=503, content_type='application/json', body='{"title":"lost response"}')
    page.route('**/sales', lost_checkout, times=1)
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_be_visible()
    page.reload(); expect(page.get_by_role('heading', name='Satışlar', exact=True)).to_be_visible()
    page.get_by_role('button', name='Yeni satış', exact=True).click()
    expect(dialog.get_by_role('heading', name='Satış sonucunu kontrol et', exact=True)).to_be_visible()
    expect(dialog).to_contain_text('Peşin · Nakit · CHECKOUT-CASH')
    dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
    expect(dialog).not_to_be_visible()
    sales = page.request.get(root + '/sales').json(); assert len(sales) == 1
    assert sales[0]['paidAtCheckout'] and sales[0]['paidAmount'] == 240 and sales[0]['remainingAmount'] == 0
    payments = page.request.get(root + '/sales/' + sales[0]['id'] + '/payments').json()['payments']
    assert len(payments) == 1 and payments[0]['accountId'] == accounts['Cash']
    assert page.request.get(root + '/products/' + card['id']).json()['stockQuantity'] == 8
    page.get_by_role('button', name=sales[0]['number'] + ' ayrıntıları', exact=True).click()
    expect(dialog).to_contain_text('Peşin · satış anında tahsil edildi')
    expect(dialog.get_by_role('button', name='Vade düzenle', exact=True)).to_have_count(0)
    expect(dialog.get_by_role('button', name='Tahsilat al', exact=True)).to_have_count(0)
    no_overflow(page); page.screenshot(path=str(ARTIFACTS / 'pesin-satis-masaustu.png'), full_page=True)
    page.set_viewport_size({'width': 390, 'height': 844}); no_overflow(page)
    page.screenshot(path=str(ARTIFACTS / 'pesin-satis-telefon.png'), full_page=True)
    dialog.get_by_role('button', name='Tamam', exact=True).click()
    page.set_viewport_size({'width': 1440, 'height': 1000})
    customer = post('/parties', {'code': 'NAMED', 'name': 'Kayıtlı müşteri', 'isCustomer': True, 'isSupplier': False})
    page.get_by_role('button', name='Yenile', exact=True).click()
    expect(page.locator('#results-region')).to_contain_text('Genel Müşteri')
    page.get_by_role('button', name='Yeni satış', exact=True).click()
    dialog.get_by_label('Müşteri', exact=True).select_option(customer['id'])
    expect(dialog.get_by_label('Satış şekli', exact=True)).to_have_value('Credit')
    dialog.get_by_label('Satış şekli', exact=True).select_option('Immediate')
    dialog.get_by_label('Tahsilat yöntemi', exact=True).select_option('Card')
    expect(dialog.get_by_label('Tahsilat hesabı', exact=True).locator('option')).to_have_count(2)
    dialog.get_by_label('Tahsilat hesabı', exact=True).select_option(accounts['Pos'])
    dialog.get_by_label('İşlem tarihi', exact=True).fill('2026-10-24')
    dialog.locator('[name=productId]').select_option(card['id'])
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click(); expect(dialog).not_to_be_visible()
    sales = page.request.get(root + '/sales').json()
    named_sale = next(x for x in sales if x['customerId'] == customer['id'])
    assert named_sale['remainingAmount'] == 0 and named_sale['paidAmount'] == 120
    assert page.request.get(root + '/sales/' + named_sale['id'] + '/payments').json()['payments'][0]['accountId'] == accounts['Pos']
    page.get_by_role('button', name='Yeni satış', exact=True).click()
    dialog.get_by_label('Müşteri', exact=True).select_option(customer['id'])
    expect(dialog.get_by_label('Satış şekli', exact=True)).to_have_value('Credit')
    expect(dialog.get_by_label('Tahsilat hesabı', exact=True)).to_be_disabled()
    dialog.get_by_label('İşlem tarihi', exact=True).fill('2026-10-24')
    dialog.get_by_label('Vade tarihi (isteğe bağlı)', exact=True).fill('2026-11-01')
    dialog.locator('[name=productId]').select_option(card['id'])
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click(); expect(dialog).not_to_be_visible()
    sales = page.request.get(root + '/sales').json()
    credit = next(x for x in sales if not x['paidAtCheckout'])
    assert credit['remainingAmount'] == 120 and credit['paidAmount'] == 0 and credit['dueDate'] == '2026-11-01'
    assert len([x for x in page.request.get(root + '/parties').json() if x['isGeneralCustomer']]) == 1
    page.set_viewport_size({'width': 390, 'height': 844})
    page.get_by_role('button', name='Yeni satış', exact=True).click()
    dialog.get_by_label('Müşteri', exact=True).select_option('general')
    dialog.get_by_label('Tahsilat yöntemi', exact=True).select_option('Bank')
    dialog.get_by_label('Tahsilat hesabı', exact=True).select_option(accounts['Bank'])
    dialog.get_by_label('İşlem tarihi', exact=True).fill('2026-10-24')
    dialog.locator('[name=productId]').select_option(card['id'])
    no_overflow(page); page.screenshot(path=str(ARTIFACTS / 'pesin-satis-formu-telefon.png'), full_page=True)
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click(); expect(dialog).not_to_be_visible()
    assert len(page.request.get(root + '/sales').json()) == 4
    context.close()


def product_edit_flow(browser, errors):
    context = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR', timezone_id='Europe/Istanbul')
    page = context.new_page(); page.on('pageerror', lambda error: errors.append(str(error)))
    signup(page, 'Kart Kullanıcısı', f'card-edit-{uuid.uuid4().hex}@example.test')
    page.get_by_label('İşletme adı', exact=True).fill('Kart İşletmesi')
    page.get_by_role('button', name='İşletmemi oluştur').click()
    expect(page.get_by_role('heading', name='Merhaba, Kart')).to_be_visible()
    tenant = page.request.get(BASE + '/api/v1/tenants').json()[0]['tenantId']
    root = BASE + f'/api/v1/tenants/{tenant}'
    nav(page, 'Ürünler'); product(page, 'İlk kart', 'EDIT-UI', '30')
    dialog = page.get_by_role('dialog')
    page.get_by_role('button', name='İlk kart ayrıntıları', exact=True).click()
    dialog.get_by_role('button', name='Kartı ve fiyatı düzenle', exact=True).click()
    dialog.get_by_label('Ürün adı', exact=True).fill('Yeni kart')
    dialog.get_by_label('Kategori (isteğe bağlı)', exact=True).fill('Telefon aksesuarları')
    dialog.get_by_label('Marka (isteğe bağlı)', exact=True).fill('Örnek marka')
    dialog.get_by_label('Birim fiyat (₺)', exact=True).fill('45,1234')
    dialog.get_by_label('KDV oranı (%)', exact=True).fill('10')
    dialog.get_by_label('Değişiklik açıklaması', exact=True).fill('Yeni dönem fiyatı')
    dialog.get_by_role('button', name='Değişiklikleri kaydet', exact=True).click()
    expect(dialog.get_by_role('heading', name='Yeni kart', exact=True)).to_be_visible()
    expect(dialog).to_contain_text('Telefon aksesuarları')
    expect(dialog).to_contain_text('45,1234')
    dialog.get_by_role('button', name='Değişiklik geçmişi', exact=True).click()
    expect(dialog).to_contain_text('Yeni dönem fiyatı')
    expect(dialog).to_contain_text('30 ₺ → 45,1234 ₺')
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    page.get_by_role('button', name='Yeni kart ayrıntıları', exact=True).click()
    dialog.get_by_role('button', name='Arşivle', exact=True).click()
    dialog.get_by_label('Değişiklik açıklaması', exact=True).fill('Ürün satıştan kalktı')
    dialog.get_by_role('button', name='Arşivlemeyi kaydet', exact=True).click()
    expect(dialog).to_contain_text('Arşivde')
    expect(dialog.get_by_role('button', name='Stok sayımı', exact=True)).to_have_count(0)
    dialog.get_by_role('button', name='Tamam', exact=True).click()
    expect(page.get_by_role('button', name='Yeni kart ayrıntıları', exact=True)).to_have_count(0)
    page.get_by_role('button', name='Arşiv', exact=True).click()
    page.get_by_role('button', name='Yeni kart ayrıntıları', exact=True).click()
    page.set_viewport_size({'width': 390, 'height': 844}); no_overflow(page)
    assert dialog.evaluate('(d) => d.scrollWidth <= d.clientWidth'), 'Ürün modalında yatay taşma var.'
    page.screenshot(path=str(ARTIFACTS / 'urun-karti-arsiv-telefon.png'), full_page=True)
    dialog.get_by_role('button', name='Yeniden etkinleştir', exact=True).click()
    dialog.get_by_label('Değişiklik açıklaması', exact=True).fill('Tekrar satışta')
    dialog.get_by_role('button', name='Etkinleştirmeyi kaydet', exact=True).click()
    expect(dialog.get_by_role('button', name='Arşivle', exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Değişiklik geçmişi', exact=True).click()
    expect(dialog).to_contain_text('3 kayıt')
    no_overflow(page)
    page.screenshot(path=str(ARTIFACTS / 'urun-fiyat-gecmisi-telefon.png'), full_page=True)
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    token = page.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']
    party = page.request.post(root + '/parties', headers={'X-CSRF-TOKEN': token}, data={'code': 'PRICE-C', 'name': 'Fiyat müşterisi', 'isCustomer': True, 'isSupplier': False})
    assert party.status == 201, party.text()
    page.set_viewport_size({'width': 1440, 'height': 1000})
    page.get_by_role('button', name='Verileri yenile', exact=True).click()
    nav(page, 'Satışlar')
    page.get_by_role('button', name='Yeni satış', exact=True).click()
    row = dialog.locator('[data-receipt-line]').first
    product_id = page.request.get(root + '/products').json()[0]['id']
    row.locator('[name=productId]').select_option(product_id)
    expect(row.locator('[name=unitPrice]')).to_have_value('45.1234')
    expect(row.locator('[name=taxRate]')).to_have_value('10')
    expect(row.locator('[name=priceMode]')).to_have_value('TaxInclusive')
    context.close()


def opening_stock_flow(browser, errors):
    context = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR', timezone_id='Europe/Istanbul')
    page = context.new_page(); page.on('pageerror', lambda error: errors.append(str(error)))
    signup(page, 'Başlangıç Kullanıcısı', f'opening-{uuid.uuid4().hex}@example.test')
    page.get_by_label('İşletme adı', exact=True).fill('Başlangıç İşletmesi')
    page.get_by_role('button', name='İşletmemi oluştur').click()
    expect(page.get_by_role('heading', name='Merhaba, Başlangıç')).to_be_visible()
    tenant = page.request.get(BASE + '/api/v1/tenants').json()[0]['tenantId']
    root = BASE + f'/api/v1/tenants/{tenant}'
    nav(page, 'Ürünler')
    page.get_by_role('button', name='Ürün ekle', exact=True).click()
    dialog = page.get_by_role('dialog')
    dialog.get_by_label('Ürün adı', exact=True).fill('Başlangıç Kılıfı')
    dialog.get_by_label('Ürün kodu', exact=True).fill('OPENING-UI')
    dialog.get_by_label('Birim fiyat (₺)', exact=True).fill('100')
    quantity = dialog.get_by_label('Başlangıç stok miktarı', exact=True)
    cost = dialog.get_by_label('KDV hariç birim maliyet (₺)', exact=True)
    expect(cost).not_to_be_visible()
    quantity.fill('10,5'); expect(cost).to_be_visible()
    dialog.get_by_role('button', name='Ürünü kaydet').click()
    assert cost.evaluate('(x) => !x.validity.valid')
    assert page.request.get(root + '/products').json() == []
    cost.fill('25,5')
    dialog.get_by_label('Başlangıç stok tarihi', exact=True).fill('2026-10-21')
    page.set_viewport_size({'width': 390, 'height': 844}); no_overflow(page)
    dialog.screenshot(path=str(ARTIFACTS / 'baslangic-stogu-telefon.png'))
    # Switching to service removes all stock data and validation, switching back restores an empty stock form.
    dialog.get_by_label('Kart türü').select_option('Service'); expect(quantity).not_to_be_visible()
    dialog.get_by_label('Kart türü').select_option('Stock'); expect(quantity).to_have_value('')
    quantity.fill('10,5'); cost.fill('25,5')
    page.set_viewport_size({'width': 1440, 'height': 1000})
    dialog.get_by_role('button', name='Ürünü kaydet').click(); expect(dialog).not_to_be_visible()
    cards = page.request.get(root + '/products').json(); assert len(cards) == 1 and cards[0]['stockQuantity'] == 10.5
    item = cards[0]
    page.get_by_role('button', name='Başlangıç Kılıfı ayrıntıları', exact=True).click()
    dialog.get_by_role('button', name='Stok hareketleri', exact=True).click()
    expect(dialog).to_contain_text('Başlangıç stoğu')
    dialog.screenshot(path=str(ARTIFACTS / 'baslangic-stogu-hareket.png'))
    history = page.request.get(root + f"/products/{item['id']}/stock-movements").json()
    assert history['currentQuantity'] == 10.5 and history['totalCount'] == 1
    assert page.request.get(root + '/goods-receipts/supplier-balances').json() == []
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    product(page, 'Stoksuz ürün', 'ZERO-UI')
    product(page, 'Hizmet kartı', 'SERVICE-UI', service=True)
    cards = page.request.get(root + '/products').json()
    assert next(x for x in cards if x['sku'] == 'ZERO-UI')['stockQuantity'] == 0
    assert next(x for x in cards if x['sku'] == 'SERVICE-UI')['stockQuantity'] is None
    page.reload(); expect(page.get_by_role('heading', name='Ürünler', exact=True)).to_be_visible()
    assert page.request.get(root + f"/products/{item['id']}").json()['stockQuantity'] == 10.5
    context.close()


def due_date_edit_flow(browser, errors):
    context = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR', timezone_id='Europe/Istanbul')
    page = context.new_page(); page.on('pageerror', lambda error: errors.append(str(error)))
    signup(page, 'Düzenleme Kullanıcısı', f'due-edit-{uuid.uuid4().hex}@example.test')
    page.get_by_label('İşletme adı', exact=True).fill('Vade Düzenleme İşletmesi')
    page.get_by_role('button', name='İşletmemi oluştur').click()
    expect(page.get_by_role('heading', name='Merhaba, Düzenleme')).to_be_visible()
    tenant = page.request.get(BASE + '/api/v1/tenants').json()[0]['tenantId']
    root = BASE + f'/api/v1/tenants/{tenant}'
    today = date.fromisoformat(page.request.get(root + '/sales/receivables').json()['today'])
    day = lambda offset: (today + timedelta(days=offset)).isoformat()
    def post(path, data, key=None):
        token = page.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']
        headers = {'X-CSRF-TOKEN': token}
        if key: headers['Idempotency-Key'] = key
        response = page.request.post(root + path, headers=headers, data=data)
        assert response.status in (200, 201), response.text()
        return response.json()
    customer = post('/parties', {'code': 'DUE-C', 'name': 'Müşteri', 'isCustomer': True, 'isSupplier': False})
    item = post('/products', {'sku': 'DUE-S', 'name': 'Hizmet', 'kind': 'Service', 'unitPrice': 100, 'taxRate': 0, 'priceMode': 'TaxInclusive'})
    sale = post('/sales', {'customerId': customer['id'], 'operationDate': day(-2), 'lines': [{'productId': item['id'], 'quantity': 1, 'unitPrice': 100, 'taxRate': 0, 'priceMode': 'TaxInclusive'}]}, str(uuid.uuid4()))
    page.reload(); nav(page, 'Satışlar')
    dialog = page.get_by_role('dialog')
    def open_edit():
        page.get_by_role('button', name=sale['number'] + ' ayrıntıları', exact=True).click()
        dialog.get_by_role('button', name='Vade düzenle', exact=True).click()
        expect(dialog.get_by_role('heading', name='Vade düzenle', exact=True)).to_be_visible()
    open_edit()
    due = dialog.get_by_label('Yeni vade tarihi (isteğe bağlı)', exact=True)
    reason = dialog.get_by_label('Vade değişiklik nedeni', exact=True)
    due.fill(day(-3)); reason.fill('İlk vade')
    dialog.get_by_role('button', name='Vadeyi kaydet', exact=True).click()
    assert due.evaluate('(x) => !x.validity.valid')
    due.fill(day(0)); reason.fill('Müşteriyle anlaşıldı <img src=x onerror=window.__dueEditXss=1>')
    def lose_response(route):
        response = route.fetch()
        assert response.status == 201
        route.fulfill(status=503, content_type='application/json', body='{"title":"temporary"}')
    page.route('**/sales/*/due-date', lose_response, times=1)
    dialog.get_by_role('button', name='Vadeyi kaydet', exact=True).click()
    expect(dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True)).to_be_visible()
    page.reload(); expect(page.get_by_role('heading', name='Satışlar', exact=True)).to_be_visible()
    page.get_by_role('button', name='Vade sonucunu kontrol et', exact=True).click()
    expect(dialog).to_contain_text('İstenen vade')
    dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
    expect(dialog.get_by_role('button', name='Vade düzenle', exact=True)).to_be_visible()
    state = page.request.get(root + f"/sales/{sale['id']}/due-date").json()
    assert state['revision'] == 1 and state['dueDate'] == day(0)
    assert len(state['entries']) == 1
    assert page.request.get(root + '/sales/receivables').json()['summary']['dueToday']['count'] == 1
    dialog.get_by_role('button', name='Vade düzenle', exact=True).click()
    expect(dialog.locator('.payment-history article')).to_have_count(1)
    assert page.evaluate('window.__dueEditXss') is None
    # A competing edit makes this form stale; the UI shows current information before a fresh edit.
    post(f"/sales/{sale['id']}/due-date", {'dueDate': day(3), 'expectedRevision': 1, 'reason': 'Başka oturum'}, str(uuid.uuid4()))
    due.fill(day(4)); reason.fill('Eski form')
    dialog.get_by_role('button', name='Vadeyi kaydet', exact=True).click()
    expect(due).to_have_value(day(3)); expect(dialog.locator('.payment-history article')).to_have_count(2)
    due.fill(day(5)); reason.fill('Yeni anlaşma')
    page.set_viewport_size({'width': 390, 'height': 844}); no_overflow(page)
    dialog.screenshot(path=str(ARTIFACTS / 'vade-duzenle-telefon.png'))
    dialog.get_by_role('button', name='Vadeyi kaydet', exact=True).click()
    expect(dialog.get_by_role('button', name='Vade düzenle', exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Vade düzenle', exact=True).click()
    due.fill(''); reason.fill('Vade kaldırıldı')
    dialog.get_by_role('button', name='Vadeyi kaydet', exact=True).click()
    expect(dialog.get_by_role('button', name='Vade düzenle', exact=True)).to_be_visible()
    state = page.request.get(root + f"/sales/{sale['id']}/due-date").json()
    assert state['revision'] == 4 and state['dueDate'] is None
    report = page.request.get(root + '/sales/receivables').json()
    assert report['summary']['unscheduled']['count'] == 1 and report['summary']['amount'] == 100
    dialog.get_by_role('button', name='Vade düzenle', exact=True).click()
    expect(dialog.locator('.payment-history article')).to_have_count(4)
    page.set_viewport_size({'width': 1440, 'height': 1000})
    dialog.screenshot(path=str(ARTIFACTS / 'vade-duzenle-gecmis.png'))
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()
    for _ in range(100):
        post('/sales', {'customerId': customer['id'], 'operationDate': day(-2), 'lines': [{'productId': item['id'], 'quantity': 1, 'unitPrice': 100, 'taxRate': 0, 'priceMode': 'TaxInclusive'}]}, str(uuid.uuid4()))
    page.get_by_role('button', name='Yenile', exact=True).click()
    expect(page.get_by_role('button', name=sale['number'] + ' ayrıntıları', exact=True)).to_have_count(0)
    page.get_by_role('button', name='Vade takibi', exact=True).click()
    row = dialog.locator('tbody tr').filter(has_text=sale['number'])
    row.get_by_role('button', name=sale['number'] + ' satışını aç', exact=True).click()
    expect(dialog.get_by_role('heading', name=sale['number'], exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Vade düzenle', exact=True).click()
    expect(dialog.locator('.payment-history article')).to_have_count(4)
    context.close()


def reminder_flow(browser, errors):
    context = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR', timezone_id='Europe/Istanbul')
    page = context.new_page(); page.on('pageerror', lambda error: errors.append(str(error)))
    signup(page, 'Hatırlatma Kullanıcısı', f'reminder-{uuid.uuid4().hex}@example.test')
    page.get_by_label('İşletme adı', exact=True).fill('Hatırlatma İşletmesi')
    page.get_by_role('button', name='İşletmemi oluştur').click()
    expect(page.get_by_role('heading', name='Merhaba, Hatırlatma')).to_be_visible()
    tenant = page.request.get(BASE + '/api/v1/tenants').json()[0]['tenantId']
    root = BASE + f'/api/v1/tenants/{tenant}'
    today = page.request.get(root + '/sales/receivables').json()['today']
    def post(path, data, key=None):
        token = page.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']
        headers = {'X-CSRF-TOKEN': token}
        if key: headers['Idempotency-Key'] = key
        response = page.request.post(root + path, headers=headers, data=data)
        assert response.status in (200, 201), response.text()
        return response.json()
    customer = post('/parties', {'code': 'REM-C', 'name': 'Müşteri <img src=x onerror=window.__reminderXss=1>', 'isCustomer': True, 'isSupplier': False})
    item = post('/products', {'sku': 'REM-S', 'name': 'Hizmet', 'kind': 'Service', 'unitPrice': 100, 'taxRate': 0, 'priceMode': 'TaxInclusive'})
    sale = post('/sales', {'customerId': customer['id'], 'operationDate': today, 'dueDate': today, 'reference': 'İç açıklama gizli', 'lines': [{'productId': item['id'], 'quantity': 1, 'unitPrice': 100, 'taxRate': 0, 'priceMode': 'TaxInclusive'}]}, str(uuid.uuid4()))
    page.reload(); nav(page, 'Satışlar')
    page.get_by_role('button', name='Vade takibi', exact=True).click()
    dialog = page.get_by_role('dialog')
    dialog.get_by_role('button', name=sale['number'] + ' için hatırlatma hazırla', exact=True).click()
    message = dialog.get_by_label('Hatırlatma mesajı', exact=True)
    expect(message).to_contain_text('100,00 TL')
    assert 'İç açıklama gizli' not in message.input_value()
    assert page.evaluate('window.__reminderXss') is None
    assert page.request.get(root + f"/sales/{sale['id']}/shares").json()['totalCount'] == 0
    page.evaluate("window.__waOpens=[]; window.open=(...args)=>{window.__waOpens.push(args);return null}; Object.defineProperty(navigator, 'clipboard', {configurable:true,value:{writeText:async(text)=>{window.__copiedReminder=text}}})")
    custom = 'Merhaba, ödemenizi hatırlatırız. 100,00 TL & ürün #1 — teşekkürler.'
    message.fill(custom)
    dialog.get_by_role('button', name='Mesajı kopyala', exact=True).click()
    expect(page.get_by_text('Hatırlatma mesajı kopyalandı.', exact=True)).to_be_visible()
    assert page.evaluate('window.__copiedReminder') == custom
    dialog.get_by_role('button', name='WhatsApp’ta aç', exact=True).click()
    args = page.evaluate('window.__waOpens[0]')
    assert args[0].startswith('https://web.whatsapp.com/send?text=') and urllib.parse.parse_qs(urllib.parse.urlparse(args[0]).query)['text'] == [custom]
    assert args[2] == 'noopener,noreferrer'
    expect(dialog).to_contain_text('Uygulama gönderim durumunu takip etmez')
    message.fill(' '); dialog.get_by_role('button', name='WhatsApp’ta aç', exact=True).click()
    assert page.evaluate('window.__waOpens.length') == 1
    message.fill(custom)
    def lose_response(route):
        response = route.fetch(); assert response.status == 201
        route.fulfill(status=503, content_type='application/json', body='{"title":"temporary"}')
    page.route('**/sales/*/reminder/link', lose_response, times=1)
    dialog.get_by_role('button', name='Güncel satış özeti bağlantısı ekle', exact=True).click()
    expect(dialog.get_by_role('button', name='Bağlantı sonucunu kontrol et', exact=True)).to_be_visible()
    page.reload(); expect(page.get_by_role('button', name='Hatırlatma sonucunu kontrol et', exact=True)).to_be_visible()
    page.get_by_role('button', name='Hatırlatma sonucunu kontrol et', exact=True).click()
    expect(dialog.get_by_role('button', name='Bağlantı sonucunu kontrol et', exact=True)).to_be_visible()
    message.fill(custom)
    dialog.get_by_role('button', name='Bağlantı sonucunu kontrol et', exact=True).click()
    expect(message).to_contain_text('https://sales.example.test/s/')
    assert message.input_value().startswith(custom)
    assert page.request.get(root + f"/sales/{sale['id']}/shares").json()['totalCount'] == 1
    dialog.screenshot(path=str(ARTIFACTS / 'hatirlatma-masaustu.png'))
    page.set_viewport_size({'width': 390, 'height': 844}); no_overflow(page)
    dialog.screenshot(path=str(ARTIFACTS / 'hatirlatma-telefon.png'))
    bounds = dialog.bounding_box()
    for label in ['Mesajı kopyala', 'Bilgileri yenile', 'WhatsApp’ta aç', 'Kapat']:
        control = dialog.get_by_role('button', name=label, exact=True)
        expect(control).to_be_visible(); box = control.bounding_box()
        assert box['x'] >= bounds['x'] and box['x'] + box['width'] <= bounds['x'] + bounds['width']

    # Existing linked messages do not masquerade as a fresh summary after refresh.
    dialog.get_by_role('button', name='Bilgileri yenile', exact=True).click()
    expect(message).not_to_contain_text('https://sales.example.test/s/')
    # A local-only instance can still copy/open a message without offering a localhost link.
    def local_only(route):
        response = route.fetch(); data = response.json(); data['publicBaseConfigured'] = False
        route.fulfill(response=response, json=data)
    page.route('**/sales/*/reminder', local_only, times=1)
    dialog.get_by_role('button', name='Bilgileri yenile', exact=True).click()
    expect(dialog.get_by_role('button', name='Güncel satış özeti bağlantısı ekle', exact=True)).to_be_disabled()
    expect(message).to_contain_text('100,00 TL')
    # If a return closes the sale while its draft is open, refreshing refuses a new reminder.
    post(f"/sales/{sale['id']}/returns", {'operationDate': today, 'reason': 'Tam iade', 'lines': [{'saleLineId': sale['lines'][0]['id'], 'quantity': 1}]}, str(uuid.uuid4()))
    dialog.get_by_role('button', name='Bilgileri yenile', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('açık alacak kalmadığı')
    expect(message).to_have_count(0)
    context.close()


def whatsapp_file_flow(browser, errors):
    context = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR', timezone_id='Europe/Istanbul')
    page = context.new_page(); page.on('pageerror', lambda error: errors.append(str(error)))
    signup(page, 'Paylaşım Kullanıcısı', f'wp-file-{uuid.uuid4().hex}@example.test')
    page.get_by_label('İşletme adı', exact=True).fill('WhatsApp Paylaşım İşletmesi')
    page.get_by_role('button', name='İşletmemi oluştur').click()
    expect(page.get_by_role('heading', name='Merhaba, Paylaşım')).to_be_visible()
    tenant = page.request.get(BASE + '/api/v1/tenants').json()[0]['tenantId']
    root = BASE + f'/api/v1/tenants/{tenant}'
    today = page.request.get(root + '/sales/receivables').json()['today']
    def post(path, data, key=None):
        token = page.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']
        headers = {'X-CSRF-TOKEN': token}
        if key: headers['Idempotency-Key'] = key
        response = page.request.post(root + path, headers=headers, data=data)
        assert response.status == 201, response.text()
        return response.json()
    customer = post('/parties', {'code': 'WP-C', 'name': 'Paylaşım Müşterisi', 'isCustomer': True, 'isSupplier': False})
    item = post('/products', {'sku': 'WP-S', 'name': 'Hizmet', 'kind': 'Service', 'unitPrice': 100, 'taxRate': 0, 'priceMode': 'TaxInclusive'})
    sale = post('/sales', {'customerId': customer['id'], 'operationDate': today, 'lines': [{'productId': item['id'], 'quantity': 1, 'unitPrice': 100, 'taxRate': 0, 'priceMode': 'TaxInclusive'}]}, str(uuid.uuid4()))
    page.reload(); nav(page, 'Satışlar')
    page.get_by_role('button', name=sale['number'] + ' ayrıntıları', exact=True).click()
    dialog = page.get_by_role('dialog')
    dialog.get_by_role('button', name='Görsel / PDF paylaş', exact=True).click()
    expect(dialog.get_by_role('heading', name='Satış özetini paylaş', exact=True)).to_be_visible()
    page.evaluate("window.__waOpens=[];window.open=(...args)=>{window.__waOpens.push(args);return null};Object.defineProperty(navigator,'canShare',{configurable:true,value:()=>false})")
    dialog.get_by_role('button', name='Görseli hazırla', exact=True).click()
    expect(dialog.get_by_role('link', name='Görseli indir', exact=True)).to_be_visible(timeout=45000)
    expect(dialog.get_by_role('button', name='WhatsApp / paylaş', exact=True)).to_have_count(0)
    expect(dialog).to_contain_text('sohbete ekleyin')
    with page.expect_download() as download:
        dialog.get_by_role('link', name='Görseli indir', exact=True).click()
    download.value.save_as(str(ARTIFACTS / 'wp-satis-gorseli.png'))
    assert (ARTIFACTS / 'wp-satis-gorseli.png').read_bytes().startswith(b'\x89PNG\r\n\x1a\n')
    dialog.get_by_role('button', name='WhatsApp’ı aç', exact=True).click()
    args = page.evaluate('window.__waOpens[0]')
    assert args[0].startswith('https://web.whatsapp.com/send?text=')
    assert 'blob:' not in args[0]
    dialog.screenshot(path=str(ARTIFACTS / 'wp-dosya-masaustu.png'))
    page.route('**/summary/file/pdf', lambda route: route.fulfill(status=503, content_type='application/json', body='{"title":"Geçici dosya hatası"}'), times=1)
    dialog.get_by_role('button', name='PDF hazırla', exact=True).click()
    expect(dialog.get_by_role('alert')).to_be_visible()
    expect(dialog.get_by_role('link', name='Görseli indir', exact=True)).to_have_count(0)
    page.evaluate("""() => {
      Object.defineProperty(navigator,'canShare',{configurable:true,value:()=>true});
      Object.defineProperty(navigator,'share',{configurable:true,value:async(data)=>{
        window.__shared={name:data.files[0].name,type:data.files[0].type,size:data.files[0].size,text:data.text,active:navigator.userActivation.isActive};
        if(window.__cancelShare) throw new DOMException('cancelled','AbortError');
      }});
    }""")
    dialog.get_by_role('button', name='PDF hazırla', exact=True).click()
    expect(dialog.get_by_role('button', name='WhatsApp / paylaş', exact=True)).to_be_visible(timeout=45000)
    page.evaluate('window.__cancelShare=true')
    dialog.get_by_role('button', name='WhatsApp / paylaş', exact=True).click()
    expect(dialog.locator('[data-file-share-status]')).to_contain_text('iptal edildi')
    page.evaluate('window.__cancelShare=false')
    dialog.get_by_role('button', name='WhatsApp / paylaş', exact=True).click()
    shared = page.evaluate('window.__shared')
    assert shared['type'] == 'application/pdf' and shared['size'] > 1000 and shared['active']
    assert shared['text'] == sale['number'] + ' satış özeti'
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    # On a phone, WhatsApp text links use the app route and file sharing passes both image and caption.
    mobile = browser.new_context(viewport={'width': 390, 'height': 844}, is_mobile=True, has_touch=True,
        user_agent='Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Mobile Safari/537.36',
        locale='tr-TR', timezone_id='Europe/Istanbul', storage_state=context.storage_state())
    phone = mobile.new_page(); phone.on('pageerror', lambda error: errors.append(str(error)))
    phone.goto(BASE); expect(phone.get_by_role('heading', name='Merhaba, Paylaşım')).to_be_visible()
    nav(phone, 'Satışlar', mobile=True); phone.get_by_role('button', name='Vade takibi', exact=True).click()
    sheet = phone.get_by_role('dialog')
    sheet.get_by_role('button', name=sale['number'] + ' için hatırlatma hazırla', exact=True).click()
    caption = 'Merhaba, kalan tutar 100,00 TL. Ürün #1 & ödeme.'
    sheet.get_by_label('Hatırlatma mesajı', exact=True).fill(caption)
    phone.evaluate("window.__waOpens=[];window.open=(...args)=>{window.__waOpens.push(args);return null}")
    sheet.get_by_role('button', name='WhatsApp’ta aç', exact=True).click()
    opens = phone.evaluate('window.__waOpens')
    args = next((entry for entry in opens if entry and isinstance(entry[0], str) and entry[0].startswith('https://wa.me/')), None)
    assert args is not None, opens
    assert args[0].startswith('https://wa.me/?text=') and urllib.parse.parse_qs(urllib.parse.urlparse(args[0]).query)['text'] == [caption]
    phone.evaluate("""() => {
      Object.defineProperty(navigator,'canShare',{configurable:true,value:()=>true});
      Object.defineProperty(navigator,'share',{configurable:true,value:async(data)=>{window.__shared={type:data.files[0].type,size:data.files[0].size,text:data.text,active:navigator.userActivation.isActive}}});
    }""")
    sheet.get_by_role('button', name='Görselle paylaş', exact=True).click()
    sheet.get_by_role('button', name='Görseli hazırla', exact=True).click()
    expect(sheet.get_by_role('button', name='WhatsApp / paylaş', exact=True)).to_be_visible(timeout=45000)
    sheet.get_by_role('button', name='WhatsApp / paylaş', exact=True).click()
    assert phone.evaluate('window.__shared.type') == 'image/png'
    assert phone.evaluate('window.__shared.text') == caption
    assert phone.evaluate('window.__shared.active') is True
    no_overflow(phone)
    sheet.screenshot(path=str(ARTIFACTS / 'wp-dosya-telefon.png'))
    sheet.get_by_role('button', name='Kapat', exact=True).click()
    assert phone.request.get(root + f"/sales/{sale['id']}/shares").json()['totalCount'] == 0
    mobile.close(); context.close()


def party_contact_flow(browser, errors):
    context = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR', timezone_id='Europe/Istanbul')
    page = context.new_page(); page.on('pageerror', lambda error: errors.append(str(error)))
    signup(page, 'İletişim Kullanıcısı', f'contact-{uuid.uuid4().hex}@example.test')
    page.get_by_label('İşletme adı', exact=True).fill('İletişim İşletmesi')
    page.get_by_role('button', name='İşletmemi oluştur').click()
    expect(page.get_by_role('heading', name='Merhaba, İletişim')).to_be_visible()
    tenant = page.request.get(BASE + '/api/v1/tenants').json()[0]['tenantId']
    root = BASE + f'/api/v1/tenants/{tenant}'
    def write(method, path, data, key=None):
        token = page.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']
        headers = {'X-CSRF-TOKEN': token}
        if key: headers['Idempotency-Key'] = key
        response = getattr(page.request, method)(root + path, headers=headers, data=data)
        assert response.status in (200, 201), response.text()
        return response.json()
    nav(page, 'Cariler')
    page.get_by_role('button', name='Cari ekle', exact=True).click()
    dialog = page.get_by_role('dialog')
    dialog.get_by_label('Cari adı / unvanı', exact=True).fill('Telefonlu Müşteri')
    dialog.get_by_label('Cari kodu', exact=True).fill('CONTACT-C')
    phone = dialog.get_by_label('Telefon (isteğe bağlı)', exact=True)
    email = dialog.get_by_label('E-posta (isteğe bağlı)', exact=True)
    phone.fill('abc'); email.fill('musteri@example.test')
    dialog.get_by_role('button', name='Cariyi kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('ülke koduyla')
    assert page.request.get(root + '/parties').json() == []
    phone.fill('0532 123 45 67')
    dialog.get_by_role('button', name='Cariyi kaydet', exact=True).click(); expect(dialog).not_to_be_visible()
    customer = page.request.get(root + '/parties').json()[0]
    assert customer['phone'] == '+905321234567' and customer['email'] == 'musteri@example.test'
    page.get_by_role('button', name='Telefonlu Müşteri ayrıntıları', exact=True).click()
    expect(dialog).to_contain_text('+905321234567')
    dialog.get_by_role('button', name='İletişim bilgilerini düzenle', exact=True).click()
    expect(phone).to_have_value('+905321234567')
    # Another session edits the same contact; the stale form must not overwrite it.
    write('put', f"/parties/{customer['id']}/contact", {'phone': '+442079460123', 'email': 'yeni@example.test', 'version': customer['version']})
    phone.fill('+49 30 12345678')
    dialog.get_by_role('button', name='İletişim bilgilerini kaydet', exact=True).click()
    expect(phone).to_have_value('+442079460123')
    phone.fill(''); email.fill('')
    dialog.get_by_role('button', name='İletişim bilgilerini kaydet', exact=True).click()
    expect(dialog.get_by_role('button', name='İletişim bilgilerini düzenle', exact=True)).to_be_visible()
    current = page.request.get(root + f"/parties/{customer['id']}").json()
    assert current['phone'] is None and current['email'] is None
    dialog.get_by_role('button', name='İletişim bilgilerini düzenle', exact=True).click()
    phone.fill('+90 (532) 123-45-67'); email.fill('musteri@example.test')
    dialog.screenshot(path=str(ARTIFACTS / 'cari-iletisim-masaustu.png'))
    dialog.get_by_role('button', name='İletişim bilgilerini kaydet', exact=True).click()
    expect(dialog.get_by_role('button', name='İletişim bilgilerini düzenle', exact=True)).to_be_visible()
    dialog.get_by_role('button', name='Tamam', exact=True).click()
    today = page.request.get(root + '/sales/receivables').json()['today']
    item = write('post', '/products', {'sku': 'CONTACT-S', 'name': 'Hizmet', 'kind': 'Service', 'unitPrice': 100, 'taxRate': 0, 'priceMode': 'TaxInclusive'})
    sale = write('post', '/sales', {'customerId': customer['id'], 'operationDate': today, 'lines': [{'productId': item['id'], 'quantity': 1, 'unitPrice': 100, 'taxRate': 0, 'priceMode': 'TaxInclusive'}]}, str(uuid.uuid4()))
    page.reload(); nav(page, 'Satışlar'); page.get_by_role('button', name='Vade takibi', exact=True).click()
    dialog.get_by_role('button', name=sale['number'] + ' için hatırlatma hazırla', exact=True).click()
    expect(dialog).to_contain_text('+905321234567')
    page.evaluate("window.__contactOpens=[];window.open=(...args)=>{window.__contactOpens.push(args);return null}")
    dialog.get_by_role('button', name='WhatsApp’ta aç', exact=True).click()
    opens = page.evaluate('window.__contactOpens'); args = next(entry for entry in opens if entry and isinstance(entry[0], str) and entry[0].startswith('https://web.whatsapp.com/'))
    assert urllib.parse.parse_qs(urllib.parse.urlparse(args[0]).query)['phone'] == ['905321234567']
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    page.get_by_role('button', name=sale['number'] + ' ayrıntıları', exact=True).click()
    dialog.get_by_role('button', name='Paylaşım bağlantıları', exact=True).click()
    dialog.get_by_role('button', name='Paylaşım bağlantısı oluştur', exact=True).click()
    expect(dialog.get_by_role('link', name='WhatsApp’ta aç', exact=True)).to_be_visible()
    url = dialog.get_by_role('link', name='WhatsApp’ta aç', exact=True).get_attribute('href')
    assert urllib.parse.parse_qs(urllib.parse.urlparse(url).query)['phone'] == ['905321234567']
    mobile = browser.new_context(viewport={'width': 390, 'height': 844}, is_mobile=True, has_touch=True,
        user_agent='Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Mobile Safari/537.36',
        locale='tr-TR', timezone_id='Europe/Istanbul', storage_state=context.storage_state())
    page2 = mobile.new_page(); page2.on('pageerror', lambda error: errors.append(str(error)))
    page2.goto(BASE); expect(page2.get_by_role('heading', name='Merhaba, İletişim')).to_be_visible()
    nav(page2, 'Cariler', mobile=True)
    page2.get_by_role('button', name='Telefonlu Müşteri ayrıntıları', exact=True).click()
    sheet = page2.get_by_role('dialog'); sheet.get_by_role('button', name='İletişim bilgilerini düzenle', exact=True).click()
    sheet.get_by_label('Telefon (isteğe bağlı)', exact=True).fill('+44 20 7946 0123')
    no_overflow(page2); sheet.screenshot(path=str(ARTIFACTS / 'cari-iletisim-telefon.png'))
    sheet.get_by_role('button', name='İletişim bilgilerini kaydet', exact=True).click()
    expect(sheet).to_contain_text('+442079460123')
    sheet.get_by_role('button', name='Tamam', exact=True).click()
    nav(page2, 'Satışlar', mobile=True); page2.get_by_role('button', name='Vade takibi', exact=True).click()
    sheet.get_by_role('button', name=sale['number'] + ' için hatırlatma hazırla', exact=True).click()
    expect(sheet).to_contain_text('+442079460123')
    page2.evaluate("window.__contactOpens=[];window.open=(...args)=>{window.__contactOpens.push(args);return null}")
    sheet.get_by_role('button', name='WhatsApp’ta aç', exact=True).click()
    opens = page2.evaluate('window.__contactOpens')
    args = next(entry for entry in opens if entry and isinstance(entry[0], str) and entry[0].startswith('https://wa.me/'))
    assert urllib.parse.urlparse(args[0]).path == '/442079460123'
    assert page2.request.get(root + f"/parties/{customer['id']}").json()['phone'] == '+442079460123'
    mobile.close(); context.close()


def cashier_flow(browser, errors):
    owner_context = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR')
    staff_context = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR')
    owner = owner_context.new_page(); staff = staff_context.new_page()
    for page in (owner, staff): page.on('pageerror', lambda error: errors.append(str(error)))
    signup(owner, 'Yetki Sahibi', f'owner-cashier-{uuid.uuid4().hex}@example.test')
    owner.get_by_label('İşletme adı', exact=True).fill('Kasiyer İşletmesi')
    owner.get_by_role('button', name='İşletmemi oluştur').click()
    expect(owner.get_by_role('heading', name='Merhaba, Yetki')).to_be_visible()
    signup(staff, 'Kasiyer Çalışan', f'cashier-{uuid.uuid4().hex}@example.test')
    user = staff.request.get(BASE + '/api/v1/auth/me').json()['userId']
    tenant = owner.request.get(BASE + '/api/v1/tenants').json()[0]['tenantId']
    api_base = BASE + f'/api/v1/tenants/{tenant}'
    def post(path, body, posting=False):
        headers = {'X-CSRF-TOKEN': owner.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']}
        if posting: headers['Idempotency-Key'] = str(uuid.uuid4())
        response = owner.request.post(api_base + path, headers=headers, data=body)
        assert response.status == 201, response.text()
        return response.json()
    item = post('/products', {'sku': 'CASHIER', 'name': 'Kasiyer hizmeti', 'kind': 'Service', 'unitPrice': 100, 'taxRate': 20, 'priceMode': 'TaxInclusive'})
    post('/financial-accounts', {'code': 'KASA', 'name': 'Kasiyer kasası', 'kind': 'Cash', 'openingDate': '2026-10-20', 'openingBalance': 0}, True)
    post('/memberships', {'userId': user})
    # A sale by the owner must never appear in the cashier's list.
    post('/sales', {'useGeneralCustomer': True, 'operationDate': '2026-10-26', 'lines': [{'productId': item['id'], 'quantity': 1, 'unitPrice': 100, 'taxRate': 20, 'priceMode': 'TaxInclusive'}], 'immediatePayment': {'accountId': owner.request.get(api_base + '/financial-accounts').json()['entries'][0]['id'], 'method': 'Cash'}}, True)
    owner.reload(); nav(owner, 'Ekip'); owner.get_by_role('button', name='Kasiyer yetkileri', exact=True).click()
    dialog = owner.get_by_role('dialog')
    expect(dialog.get_by_label('Peşin satış ve tahsilat')).to_be_disabled()
    dialog.get_by_label('Çalışma rolü', exact=True).select_option('Cashier')
    expect(dialog.get_by_label('Peşin satış ve tahsilat')).to_be_checked()
    dialog.get_by_label('En fazla iskonto (%)', exact=True).fill('10')
    dialog.get_by_label('Yetki değişikliği nedeni', exact=True).fill('Kasiyer görevlendirildi')
    dialog.get_by_role('button', name='Yetkileri kaydet').click(); expect(dialog).not_to_be_visible()
    staff.reload(); nav(staff, 'Satışlar')
    for name in ['Ekip', 'Kasa ve banka', 'Giderler', 'Mal girişleri', 'Satış raporu']:
        expect(staff.get_by_role('button', name=name, exact=True)).to_have_count(0)
    expect(staff.locator('[data-action=sale-details]')).to_have_count(0)
    staff.get_by_role('button', name='Yeni satış', exact=True).click(); sale = staff.get_by_role('dialog')
    sale.get_by_label('Müşteri', exact=True).select_option('general')
    sale.get_by_label('Ürün', exact=True).select_option(item['id'])
    expect(sale.get_by_label('Birim satış fiyatı (₺)', exact=True)).to_be_disabled()
    expect(sale.get_by_label('KDV (%)', exact=True)).to_be_disabled()
    assert sale.locator('[name=settlement] option[value=Credit]').is_disabled()
    sale.get_by_label('Tahsilat hesabı', exact=True).select_option(index=1)
    assert 'NaN' not in sale.inner_text()
    sale.get_by_label('Satır iskontosu', exact=True).select_option('Percentage')
    sale.get_by_label('İskonto değeri', exact=True).fill('11')
    sale.get_by_label('İskonto nedeni', exact=True).fill('Kampanya')
    sale.get_by_role('button', name='Satışı kaydet', exact=True).click()
    expect(sale.locator('.form-error')).to_contain_text('en fazla %10')
    sale.get_by_label('İskonto değeri', exact=True).fill('10')
    sale.get_by_role('button', name='Satışı kaydet', exact=True).click(); expect(sale).not_to_be_visible()
    expect(staff.locator('[data-action=sale-details]')).to_have_count(1)
    staff.locator('[data-action=sale-details]').click()
    expect(sale.get_by_role('button', name='Ürün iadesi', exact=True)).to_have_count(0)
    expect(sale.get_by_role('button', name='Paylaşım bağlantıları', exact=True)).to_have_count(0)
    expect(sale.get_by_role('link', name='Yazdır / PDF olarak kaydet', exact=True)).to_be_visible()
    sale.get_by_role('button', name='Tamam', exact=True).click()
    staff.screenshot(path=str(ARTIFACTS / 'kasiyer-satislar.png'), full_page=True)
    # Exactly 10% of an 11 TL line is 1.10 TL; binary floating point must not reject it.
    staff.get_by_role('button', name='Yeni satış', exact=True).click()
    sale.get_by_label('Müşteri', exact=True).select_option('general')
    sale.get_by_label('Ürün', exact=True).select_option(item['id'])
    sale.get_by_label('Miktar', exact=True).fill('0,11')
    sale.get_by_label('Tahsilat hesabı', exact=True).select_option(index=1)
    sale.get_by_label('Satır iskontosu', exact=True).select_option('Amount')
    sale.get_by_label('İskonto değeri', exact=True).fill('1,10')
    sale.get_by_label('İskonto nedeni', exact=True).fill('Sınırda tutar indirimi')
    sale.get_by_role('button', name='Satışı kaydet', exact=True).click(); expect(sale).not_to_be_visible()
    expect(staff.locator('[data-action=sale-details]')).to_have_count(2)
    owner.get_by_role('button', name='Kasiyer yetkileri', exact=True).click()
    expect(dialog).to_contain_text('Kasiyer görevlendirildi')
    dialog.get_by_label('Çalışma rolü', exact=True).select_option('Employee')
    dialog.get_by_label('Yetki değişikliği nedeni', exact=True).fill('Satış izni kaldırıldı')
    dialog.get_by_role('button', name='Yetkileri kaydet').click(); expect(dialog).not_to_be_visible()
    staff.get_by_role('button', name='Yenile', exact=True).click()
    expect(staff.get_by_role('button', name='Satışlar', exact=True)).to_have_count(0)
    owner_context.close(); staff_context.close()


def cash_count_flow(browser, errors):
    context = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR', timezone_id='Europe/Istanbul')
    page = context.new_page(); page.on('pageerror', lambda error: errors.append(str(error)))
    signup(page, 'Kasa Sahibi', f'cashcount-{uuid.uuid4().hex}@example.test')
    page.get_by_label('İşletme adı', exact=True).fill('Sayım İşletmesi')
    page.get_by_role('button', name='İşletmemi oluştur').click()
    expect(page.get_by_role('heading', name='Merhaba, Kasa')).to_be_visible()
    tenant = page.request.get(BASE + '/api/v1/tenants').json()[0]['tenantId']
    api_base = BASE + f'/api/v1/tenants/{tenant}'
    today = date.fromisoformat(page.request.get(api_base + '/sales/receivables').json()['today'])
    day = today.isoformat(); yesterday = (today - timedelta(days=1)).isoformat()
    def post(path, body):
        token = page.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']
        response = page.request.post(api_base + path, headers={'X-CSRF-TOKEN': token, 'Idempotency-Key': str(uuid.uuid4())}, data=body)
        assert response.status == 201, response.text()
        return response.json()
    cash = post('/financial-accounts', {'code': 'SAYIM', 'name': 'Sayım kasası', 'kind': 'Cash', 'openingDate': yesterday, 'openingBalance': 1000})['account']['id']
    bank = post('/financial-accounts', {'code': 'BANKA', 'name': 'Banka', 'kind': 'Bank', 'openingDate': yesterday, 'openingBalance': 500})['account']['id']
    post('/account-transfers', {'sourceAccountId': bank, 'targetAccountId': cash, 'amount': 100, 'operationDate': day})
    page.reload(); nav(page, 'Kasa ve banka')
    expect(page.get_by_role('button', name='BANKA gün sonu sayımı', exact=True)).to_have_count(0)
    page.get_by_role('button', name='SAYIM gün sonu sayımı', exact=True).click()
    dialog = page.get_by_role('dialog')
    expect(dialog.locator('[data-cash-expected]')).to_contain_text('1.100,00')
    expect(dialog.locator('.cash-activity')).to_contain_text('Kasa Sahibi')
    # New ledger movement after preview forces an explicit review, preserving no stale count.
    post('/account-transfers', {'sourceAccountId': cash, 'targetAccountId': bank, 'amount': 25, 'operationDate': day})
    dialog.get_by_label('Sayılan nakit (₺)', exact=True).fill('1100')
    dialog.get_by_role('button', name='Sayımı kaydet', exact=True).click()
    expect(dialog.locator('[data-cash-expected]')).to_contain_text('1.075,00')
    expect(dialog.get_by_label('Sayılan nakit (₺)', exact=True)).to_have_value('')
    assert page.request.get(api_base + f'/financial-accounts/{cash}/cash-counts').json()['totalCount'] == 0
    dialog.get_by_label('Sayılan nakit (₺)', exact=True).fill('1070')
    expect(dialog.locator('[data-cash-difference]')).to_contain_text(re.compile(r'eksiği:.*5,00'))
    dialog.get_by_role('button', name='Sayımı kaydet', exact=True).click()
    expect(dialog.get_by_label('Sayım açıklaması', exact=True)).to_have_attribute('required', '')
    dialog.get_by_label('Sayım açıklaması', exact=True).fill('Bozuk para farkı')
    path = api_base + f'/financial-accounts/{cash}/cash-counts'
    def lose_response(route):
        if route.request.method != 'POST': route.continue_(); return
        response = route.fetch(); assert response.status == 201, response.text(); route.abort('failed')
    page.route('**/cash-counts', lose_response, times=1)
    dialog.get_by_role('button', name='Sayımı kaydet', exact=True).click()
    expect(dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True)).to_be_visible()
    page.reload(); nav(page, 'Kasa ve banka')
    page.get_by_role('button', name='Kasa sayımı sonucunu kontrol et', exact=True).click()
    dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
    expect(dialog.get_by_role('heading', name='Son sayım · 1. kayıt', exact=True)).to_be_visible()
    assert page.request.get(path).json()['totalCount'] == 1
    assert page.request.get(api_base + f'/financial-accounts/{cash}').json()['account']['balance'] == 1075
    dialog.get_by_label('Sayılan nakit (₺)', exact=True).fill('1075')
    expect(dialog.locator('[data-cash-difference]')).to_contain_text('Fark yok')
    dialog.get_by_role('button', name='Yeniden sayım kaydet', exact=True).click()
    expect(dialog.get_by_role('heading', name='Son sayım · 2. kayıt', exact=True)).to_be_visible()
    assert page.request.get(path).json()['totalCount'] == 2
    dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
    # Late posting invalidates the count snapshot, but does not change its recorded amounts.
    post('/account-transfers', {'sourceAccountId': bank, 'targetAccountId': cash, 'amount': 25, 'operationDate': yesterday})
    page.get_by_role('button', name='SAYIM gün sonu sayımı', exact=True).click()
    expect(dialog).to_contain_text('Yeniden sayım ve kontrol gerekiyor.')
    expect(dialog.locator('[data-cash-expected]')).to_contain_text('1.100,00')
    page.set_viewport_size({'width': 390, 'height': 844})
    no_overflow(page)
    page.screenshot(path=str(ARTIFACTS / 'kasa-gun-sonu-telefon.png'), full_page=True)
    context.close()


def party_opening_flow(browser, errors):
    context = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR', timezone_id='Europe/Istanbul')
    page = context.new_page(); page.on('pageerror', lambda error: errors.append(str(error)))
    signup(page, 'Devir Sahibi', f'opening-{uuid.uuid4().hex}@example.test')
    page.get_by_label('İşletme adı', exact=True).fill('Devir İşletmesi')
    page.get_by_role('button', name='İşletmemi oluştur').click()
    expect(page.get_by_role('heading', name='Merhaba, Devir')).to_be_visible()
    tenant = page.request.get(BASE + '/api/v1/tenants').json()[0]['tenantId']; api_base = BASE + f'/api/v1/tenants/{tenant}'
    def post(path, body):
        token = page.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']
        response = page.request.post(api_base + path, headers={'X-CSRF-TOKEN': token, 'Idempotency-Key': str(uuid.uuid4())}, data=body)
        assert response.status == 201, response.text()
        return response.json()
    party = post('/parties', {'code': 'DEVIR', 'name': 'Çift rollü cari', 'isCustomer': True, 'isSupplier': True})['id']
    path = f'/parties/{party}/opening-balances'
    page.reload(); nav(page, 'Cariler')
    page.locator('[data-action=party-details]').first.click()
    dialog = page.get_by_role('dialog'); dialog.get_by_role('button', name='Devir bakiyesi', exact=True).click()
    expect(dialog.get_by_role('heading', name='Cari devir bakiyesi', exact=True)).to_be_visible()
    dialog.get_by_label('Devir tutarı (₺)', exact=True).fill('1000')
    dialog.get_by_label('Devir tarihi', exact=True).fill('2026-10-01')
    dialog.get_by_label('Devir / düzeltme açıklaması', exact=True).fill('Eski defter bakiyesi')
    def lose_response(route):
        if route.request.method != 'POST': route.continue_(); return
        response = route.fetch(); assert response.status == 201, response.text(); route.abort('failed')
    page.route('**/opening-balances', lose_response, times=1)
    dialog.get_by_role('button', name='Devri kaydet', exact=True).click()
    expect(dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True)).to_be_visible()
    page.reload(); nav(page, 'Cariler'); page.get_by_role('button', name='Devir sonucunu kontrol et', exact=True).click()
    dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
    expect(dialog.get_by_label('Devir tutarı (₺)', exact=True)).to_have_value('1000')
    expect(dialog.get_by_label('Devir tarihi', exact=True)).to_be_disabled()
    assert page.request.get(api_base + path).json()['totalCount'] == 1
    dialog.get_by_label('Devir türü', exact=True).select_option('Supplier')
    dialog.get_by_label('Devir tutarı (₺)', exact=True).fill('600')
    dialog.get_by_label('Devir tarihi', exact=True).fill('2026-10-01')
    dialog.get_by_label('Devir / düzeltme açıklaması', exact=True).fill('Eski tedarikçi borcu')
    dialog.get_by_role('button', name='Devri kaydet', exact=True).click()
    expect(dialog).to_contain_text('Tedarikçi devri · 1. sürüm')
    # Corrections use the new total, rather than adding the total again.
    dialog.get_by_label('Devir tutarı (₺)', exact=True).fill('750')
    dialog.get_by_label('Devir / düzeltme açıklaması', exact=True).fill('Defter tekrar kontrol edildi')
    dialog.get_by_role('button', name='Devri kaydet', exact=True).click()
    expect(dialog).to_contain_text('Müşteri devri · 2. sürüm')
    assert page.request.get(api_base + path).json()['totalCount'] == 3
    assert page.request.get(api_base + f'/parties/{party}/statement').json()['closingBalance'] == 150
    # An owner in another tab changes the same side while the form remains open.
    post(path, {'side': 'Customer', 'balance': 900, 'operationDate': '2026-10-01', 'expectedRevision': 2, 'reason': 'Diğer oturum düzeltmesi'})
    dialog.get_by_label('Devir tutarı (₺)', exact=True).fill('700')
    dialog.get_by_label('Devir / düzeltme açıklaması', exact=True).fill('Eski ekrandan deneme')
    dialog.get_by_role('button', name='Devri kaydet', exact=True).click()
    expect(dialog.get_by_label('Devir tutarı (₺)', exact=True)).to_have_value('900')
    dialog.get_by_label('Devir tutarı (₺)', exact=True).fill('0')
    dialog.get_by_label('Devir / düzeltme açıklaması', exact=True).fill('Hatalı müşteri devri sıfırlandı')
    dialog.get_by_role('button', name='Devri kaydet', exact=True).click()
    expect(dialog).to_contain_text('Müşteri devri · 4. sürüm')
    assert page.request.get(api_base + f'/parties/{party}/statement').json()['closingBalance'] == -600
    dialog.get_by_role('button', name='Cari ekstreyi aç', exact=True).click()
    expect(dialog).to_contain_text('Cari devir / düzeltme')
    expect(dialog).to_contain_text('DV-2026-000001')
    assert page.request.get(api_base + '/sales').json() == []
    assert page.request.get(api_base + '/goods-receipts').json() == []
    assert page.request.get(api_base + '/financial-accounts').json()['entries'] == []
    dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
    page.locator('[data-action=party-details]').first.click()
    dialog.get_by_role('button', name='Devir bakiyesi', exact=True).click()
    page.set_viewport_size({'width': 390, 'height': 844}); no_overflow(page)
    page.screenshot(path=str(ARTIFACTS / 'cari-devir-telefon.png'), full_page=True)
    context.close()


def collection_flow(browser, errors):
    context=browser.new_context(viewport={'width':1440,'height':1000},locale='tr-TR',timezone_id='Europe/Istanbul')
    page=context.new_page(); page.on('pageerror',lambda error:errors.append(str(error)))
    signup(page,'Tahsilat Sahibi',f'collection-{uuid.uuid4().hex}@example.test')
    page.get_by_label('İşletme adı',exact=True).fill('Toplu Tahsilat İşletmesi')
    page.get_by_role('button',name='İşletmemi oluştur').click()
    expect(page.get_by_role('heading',name='Merhaba, Tahsilat')).to_be_visible()
    tenant=page.request.get(BASE+'/api/v1/tenants').json()[0]['tenantId']; api_base=BASE+f'/api/v1/tenants/{tenant}'
    def post(path,body):
        token=page.request.get(BASE+'/api/v1/auth/csrf').json()['requestToken']
        response=page.request.post(api_base+path,headers={'X-CSRF-TOKEN':token,'Idempotency-Key':str(uuid.uuid4())},data=body)
        assert response.status==201,response.text()
        return response.json()
    party=post('/parties',{'code':'TOPLU','name':'Toplu Tahsilat Müşterisi','isCustomer':True,'isSupplier':True})['id']
    cash=post('/financial-accounts',{'code':'KASA','name':'Nakit','kind':'Cash','openingDate':'2026-10-01','openingBalance':1000})['account']['id']
    pos=post('/financial-accounts',{'code':'POS','name':'POS','kind':'Pos','openingDate':'2026-10-01','openingBalance':0})['account']['id']
    product=post('/products',{'sku':'TOPLU','name':'Hizmet','kind':'Service','unitPrice':120,'taxRate':20,'priceMode':'TaxInclusive'})['id']
    opening=post(f'/parties/{party}/opening-balances',{'side':'Customer','balance':500,'operationDate':'2026-10-01','expectedRevision':0,'reason':'Devir'})['id']
    for _ in range(2): post('/sales',{'customerId':party,'operationDate':'2026-10-20','lines':[{'productId':product,'quantity':1,'unitPrice':120,'taxRate':20,'priceMode':'TaxInclusive'}]})
    path=f'/parties/{party}/collections'
    page.reload(); nav(page,'Cariler'); page.locator('[data-action=party-details]').first.click()
    dialog=page.get_by_role('dialog'); dialog.get_by_role('button',name='Toplu tahsilat',exact=True).click()
    expect(dialog).to_contain_text('740,00')
    total=dialog.get_by_label('Toplam tahsilat (₺)',exact=True)
    total.fill('300'); dialog.get_by_label('Tahsilat hesabı',exact=True).select_option(cash)
    dialog.get_by_role('button',name='Tahsilatı ve dağılımı kaydet',exact=True).click()
    assert total.evaluate('(x)=>!x.validity.valid')
    opening_row=dialog.locator('[data-collection-part][data-kind=Opening]')
    sale_row=dialog.locator('[data-collection-part][data-kind=Sale]').first
    opening_row.locator('input').fill('200'); sale_row.locator('input').fill('100')
    expect(dialog.locator('[data-collection-preview]')).to_contain_text('Dağıtılmayan:')
    def lose_response(route):
        if route.request.method!='POST': route.continue_(); return
        response=route.fetch(); assert response.status==201,response.text(); route.abort('failed')
    page.route('**/collections',lose_response,times=1)
    dialog.get_by_role('button',name='Tahsilatı ve dağılımı kaydet',exact=True).click()
    expect(dialog.get_by_role('button',name='Kaydı kontrol et / tekrar dene',exact=True)).to_be_visible()
    page.reload(); nav(page,'Cariler'); page.get_by_role('button',name='Toplu tahsilat sonucunu kontrol et',exact=True).click()
    dialog.get_by_role('button',name='Kaydı kontrol et / tekrar dene',exact=True).click()
    expect(dialog.get_by_role('heading',name='TT-2026-000001',exact=True)).to_be_visible()
    assert page.request.get(api_base+path).json()['totalCount']==1
    assert page.request.get(api_base+f'/financial-accounts/{cash}').json()['account']['balance']==1300
    assert page.request.get(api_base+path+'/open-items').json()['totalAmount']==440
    dialog.get_by_role('button',name='Açık kalemlere dön',exact=True).click()
    dialog.get_by_label('Toplam tahsilat (₺)',exact=True).fill('200')
    dialog.get_by_label('Tahsilat hesabı',exact=True).select_option(cash)
    dialog.get_by_role('button',name='Eskiden yeniye dağıt',exact=True).click()
    expect(dialog.locator('[data-collection-part][data-kind=Opening] input')).to_have_value('200.00')
    post(f'/parties/{party}/opening-balances',{'side':'Customer','balance':250,'operationDate':'2026-10-01','expectedRevision':1,'reason':'Doğrulanan devir'})
    dialog.get_by_role('button',name='Tahsilatı ve dağılımı kaydet',exact=True).click()
    expect(dialog.get_by_label('Toplam tahsilat (₺)',exact=True)).to_have_value('')
    expect(dialog.locator('[data-collection-part][data-kind=Opening]')).to_contain_text('50,00')
    assert page.request.get(api_base+path).json()['totalCount']==1
    dialog.get_by_label('Toplam tahsilat (₺)',exact=True).fill('100')
    dialog.get_by_label('Tahsilat hesabı',exact=True).select_option(cash)
    dialog.get_by_role('button',name='Eskiden yeniye dağıt',exact=True).click()
    dialog.get_by_role('button',name='Tahsilatı ve dağılımı kaydet',exact=True).click()
    expect(dialog.get_by_role('heading',name='TT-2026-000002',exact=True)).to_be_visible()
    assert page.request.get(api_base+path+'/open-items').json()['totalAmount']==90
    statement=page.request.get(api_base+f'/parties/{party}/statement').json()
    assert len([x for x in statement['entries'] if x['type']=='CustomerCollection'])==2
    assert len([x for x in statement['entries'] if x['type']=='Payment'])==0
    assert statement['closingBalance']==90
    movements=page.request.get(api_base+f'/financial-accounts/{cash}').json()['movements']
    assert len([x for x in movements if x['source']=='CustomerCollection'])==2
    assert len([x for x in movements if x['source']=='SalePayment'])==0
    dialog.get_by_role('button',name='Açık kalemlere dön',exact=True).click()
    dialog.get_by_label('Toplam tahsilat (₺)',exact=True).fill('90')
    dialog.get_by_label('Tahsilat yöntemi',exact=True).select_option('Card')
    dialog.get_by_label('Tahsilat hesabı',exact=True).select_option(pos)
    dialog.get_by_role('button',name='Eskiden yeniye dağıt',exact=True).click()
    dialog.get_by_role('button',name='Tahsilatı ve dağılımı kaydet',exact=True).click()
    expect(dialog.get_by_role('heading',name='TT-2026-000003',exact=True)).to_be_visible()
    assert page.request.get(api_base+path+'/open-items').json()['totalCount']==0
    assert page.request.get(api_base+f'/financial-accounts/{cash}').json()['account']['balance']==1400
    assert page.request.get(api_base+f'/financial-accounts/{pos}').json()['account']['balance']==90
    dialog.get_by_role('button',name='Açık kalemlere dön',exact=True).click()
    expect(dialog).to_contain_text('Bu müşteride açık satış veya pozitif devir kalemi yok.')
    page.set_viewport_size({'width':390,'height':844}); no_overflow(page)
    page.screenshot(path=str(ARTIFACTS/'toplu-tahsilat-telefon.png'),full_page=True)
    context.close()


def sales_memory_flow(browser, errors):
    context=browser.new_context(viewport={'width':1440,'height':1000},locale='tr-TR',timezone_id='Europe/Istanbul')
    page=context.new_page(); page.on('pageerror',lambda error:errors.append(str(error)))
    signup(page,'Fiyat Sahibi',f'memory-{uuid.uuid4().hex}@example.test')
    page.get_by_label('İşletme adı',exact=True).fill('Fiyat Hafızası İşletmesi'); page.get_by_role('button',name='İşletmemi oluştur').click()
    expect(page.get_by_role('heading',name='Merhaba, Fiyat')).to_be_visible()
    tenant=page.request.get(BASE+'/api/v1/tenants').json()[0]['tenantId']; api_base=BASE+f'/api/v1/tenants/{tenant}'
    today=page.request.get(api_base+'/sales/receivables').json()['today']
    def send(actor,method,path,body):
        token=actor.request.get(BASE+'/api/v1/auth/csrf').json()['requestToken']
        response=actor.request.fetch(api_base+path,method=method,headers={'X-CSRF-TOKEN':token,'Idempotency-Key':str(uuid.uuid4())},data=body)
        assert response.status in (200,201),response.text()
        return response.json()
    def post(path,body): return send(page,'POST',path,body)
    customer=post('/parties',{'code':'MEM','name':'Fiyat Müşterisi','isCustomer':True})['id']
    other=post('/parties',{'code':'OTHER','name':'Başka Müşteri','isCustomer':True})['id']
    cash=post('/financial-accounts',{'code':'KASA','name':'Nakit','kind':'Cash','openingDate':'2026-10-01','openingBalance':1000})['account']['id']
    product=post('/products',{'sku':'MEM','name':'Eski ürün adı','kind':'Stock','unitPrice':100,'taxRate':20,'priceMode':'TaxInclusive','initialStockQuantity':10,'initialUnitCost':10,'initialStockDate':'2026-10-01'})['id']
    service=post('/products',{'sku':'SERVICE','name':'Hizmet','kind':'Service','unitPrice':50,'taxRate':20,'priceMode':'TaxInclusive'})['id']
    source=post('/sales',{'customerId':customer,'operationDate':'2026-10-21','reference':'PRIVATE OLD REF','immediatePayment':{'accountId':cash,'method':'Cash'},'lines':[{'productId':product,'quantity':2,'unitPrice':100,'taxRate':20,'priceMode':'TaxInclusive','discountKind':'Percentage','discountValue':10,'discountReason':'PRIVATE OLD DISCOUNT'}]})
    post(f'/sales/{source["id"]}/returns',{'operationDate':'2026-10-22','reason':'Bir ürün iade','lines':[{'saleLineId':source['lines'][0]['id'],'quantity':1}]})
    page.reload(); nav(page,'Satışlar'); page.get_by_role('button',name='Yeni satış',exact=True).click(); dialog=page.get_by_role('dialog')
    dialog.locator('[name=draftTitle]').fill('Korunacak sepet'); dialog.get_by_label('Müşteri',exact=True).select_option(other); dialog.get_by_label('Ürün',exact=True).select_option(service)
    dialog.get_by_role('button',name='Pencereyi kapat',exact=True).click()
    current=page.request.get(api_base+f'/products/{product}').json()
    send(page,'PUT',f'/products/{product}',{'name':'Güncel ürün adı','category':None,'brand':None,'unitPrice':150,'taxRate':10,'priceMode':'TaxExclusive','version':current['version'],'reason':'Yeni fiyat'})
    def open_source():
        page.reload(); nav(page,'Satışlar'); page.locator(f'[data-action=sale-details][data-id="{source["id"]}"]').click()
        dialog.get_by_role('button',name='Bu satıştan yeni sepet',exact=True).click()
        expect(dialog.get_by_role('heading',name='Yeni satış',exact=True)).to_be_visible()
    open_source()
    expect(dialog.get_by_label('Müşteri',exact=True)).to_have_value(customer)
    expect(dialog.get_by_label('Miktar',exact=True)).to_have_value('2')
    expect(dialog.get_by_label('Birim satış fiyatı (₺)',exact=True)).to_have_value('150')
    expect(dialog.get_by_label('KDV (%)',exact=True)).to_have_value('10')
    expect(dialog.locator('[name=priceMode]')).to_have_value('TaxExclusive')
    expect(dialog.locator('[name=discountKind]')).to_have_value('None')
    expect(dialog.locator('[name=reference]')).to_have_value('')
    expect(dialog.locator('[name=dueDate]')).to_have_value('')
    expect(dialog.locator('[name=settlement]')).to_have_value('Credit')
    expect(dialog.get_by_label('İşlem tarihi',exact=True)).to_have_value(today)
    expect(dialog).to_contain_text('Orijinal miktarlar güncel fiyatlarla aktarıldı')
    assert len(page.request.get(api_base+'/sales').json())==1
    saved=page.evaluate("() => JSON.parse(Object.entries(localStorage).find(([k])=>k.startsWith('islek.sale-drafts.v1.'))[1]).drafts")
    assert len(saved)==2 and any(x['title']=='Korunacak sepet' for x in saved)
    assert all(x['id']!=source['id'] for x in saved)
    region=dialog.locator('[data-price-memory]'); expect(region).to_contain_text(source['number']); expect(region).to_contain_text('İskonto sonrası birim:')
    dialog.get_by_role('button',name='İskonto sonrası son fiyatı kullan',exact=True).click()
    expect(dialog.get_by_label('Birim satış fiyatı (₺)',exact=True)).to_have_value('90')
    expect(dialog.get_by_label('KDV (%)',exact=True)).to_have_value('20')
    expect(dialog.locator('[name=priceMode]')).to_have_value('TaxInclusive'); expect(dialog.locator('[name=discountKind]')).to_have_value('None')
    dialog.get_by_role('button',name='Satışı kaydet',exact=True).click(); expect(dialog).not_to_be_visible()
    sales=page.request.get(api_base+'/sales').json(); assert len(sales)==2
    fresh=next(x for x in sales if x['id']!=source['id']); assert fresh['paidAmount']==0 and fresh['totalAmount']==180 and fresh['operationDate']==today
    unchanged=page.request.get(api_base+f'/sales/{source["id"]}').json(); assert unchanged['lines'][0]['unitPrice']==100 and unchanged['lines'][0]['discountKind']=='Percentage' and unchanged['reference']=='PRIVATE OLD REF'
    # A delayed price lookup must not overwrite another customer's result or manual price.
    page.get_by_role('button',name='Yeni satış',exact=True).click()
    dialog.get_by_label('Müşteri',exact=True).select_option(other); dialog.get_by_label('Ürün',exact=True).select_option(product)
    dialog.get_by_label('Birim satış fiyatı (₺)',exact=True).fill('125')
    page.evaluate("""() => { window.__memoryFetch=window.fetch; window.fetch=async (...args)=>{ const r=await window.__memoryFetch(...args); if(String(args[0]).includes('last-customer-price') && String(args[0]).includes('customerId=' + window.__memoryCustomer)) await new Promise(resolve=>window.__releaseMemory=resolve); return r; }; }""")
    page.evaluate('(id)=>window.__memoryCustomer=id',customer)
    dialog.get_by_label('Müşteri',exact=True).select_option(customer); page.wait_for_function("() => typeof window.__releaseMemory==='function'")
    dialog.get_by_label('Müşteri',exact=True).select_option(other)
    expect(dialog.locator('[data-price-memory]')).to_contain_text('önceki satış fiyatı bulunamadı')
    page.evaluate('window.__releaseMemory(); window.fetch=window.__memoryFetch;')
    expect(dialog.locator('[data-price-memory]')).to_contain_text('önceki satış fiyatı bulunamadı')
    expect(dialog.get_by_label('Birim satış fiyatı (₺)',exact=True)).to_have_value('125')
    dialog.get_by_role('button',name='Pencereyi kapat',exact=True).click()
    # The repeated quantities must still fit today's stock, even if the source sale was valid.
    post('/sales',{'customerId':customer,'operationDate':today,'lines':[{'productId':product,'quantity':6,'unitPrice':150,'taxRate':10,'priceMode':'TaxExclusive'}]})
    before=len(page.request.get(api_base+'/sales').json()); open_source()
    expect(dialog.locator('[data-draft-warnings]')).to_contain_text('güncel stok 1')
    dialog.get_by_role('button',name='Satışı kaydet',exact=True).click()
    expect(dialog.locator('.form-error')).to_contain_text('güncel stok 1')
    assert len(page.request.get(api_base+'/sales').json())==before
    dialog.get_by_role('button',name='Vazgeç',exact=True).click()
    current=page.request.get(api_base+f'/products/{product}').json()
    send(page,'PUT',f'/products/{product}/status',{'isActive':False,'version':current['version'],'reason':'Arşiv'})
    open_source(); expect(dialog.locator('[data-draft-warnings]')).to_contain_text('arşivde')
    dialog.get_by_role('button',name='Satışı kaydet',exact=True).click(); expect(dialog.locator('.form-error')).to_contain_text('arşivde')
    page.set_viewport_size({'width':390,'height':844}); no_overflow(page)
    page.screenshot(path=str(ARTIFACTS/'satis-tekrar-fiyat-telefon.png'),full_page=True)
    dialog.get_by_role('button',name='Vazgeç',exact=True).click(); page.set_viewport_size({'width':1440,'height':1000})
    # General Customer gets a new immediate sale with no previous account or payment copied.
    general=post('/sales',{'useGeneralCustomer':True,'operationDate':today,'immediatePayment':{'accountId':cash,'method':'Cash'},'lines':[{'productId':service,'quantity':1,'unitPrice':50,'taxRate':20,'priceMode':'TaxInclusive','discountKind':'Percentage','discountValue':20,'discountReason':'Önceki kampanya'}]})
    page.reload(); nav(page,'Satışlar'); page.locator(f'[data-action=sale-details][data-id="{general["id"]}"]').click()
    dialog.get_by_role('button',name='Bu satıştan yeni sepet',exact=True).click()
    expect(dialog.get_by_label('Müşteri',exact=True)).to_have_value('general'); expect(dialog.locator('[name=settlement]')).to_have_value('Immediate')
    expect(dialog.get_by_label('Tahsilat hesabı',exact=True)).to_have_value(''); expect(dialog.locator('[name=discountKind]')).to_have_value('None')
    expect(dialog.locator('[data-price-memory]')).not_to_be_visible()
    dialog.get_by_role('button',name='Vazgeç',exact=True).click()
    # A positive effective price smaller than four decimals must never turn into a free price.
    tiny=post('/products',{'sku':'TINY','name':'Küçük birim','kind':'Service','unitPrice':0.0001,'taxRate':0,'priceMode':'TaxExclusive'})['id']
    post('/sales',{'customerId':customer,'operationDate':today,'lines':[{'productId':tiny,'quantity':1000000,'unitPrice':0.0001,'taxRate':0,'priceMode':'TaxExclusive','discountKind':'Amount','discountValue':99.99,'discountReason':'Yuvarlama sınırı'}]})
    page.get_by_role('button',name='Yeni satış',exact=True).click()
    dialog.get_by_label('Müşteri',exact=True).select_option(customer); dialog.get_by_label('Ürün',exact=True).select_option(tiny)
    expect(dialog.locator('[data-price-memory]')).to_contain_text('yuvarlanmış sıfır otomatik uygulanamaz')
    expect(dialog.get_by_role('button',name='İskonto sonrası son fiyatı kullan',exact=True)).to_be_disabled()
    expect(dialog.get_by_label('Birim satış fiyatı (₺)',exact=True)).to_have_value('0.0001')
    dialog.get_by_role('button',name='Vazgeç',exact=True).click()
    # Cashier sees only their own last sale; price permission remains required in the UI.
    staff_context=browser.new_context(viewport={'width':1440,'height':1000},locale='tr-TR')
    staff=staff_context.new_page(); staff.on('pageerror',lambda error:errors.append(str(error)))
    signup(staff,'Fiyat Kasiyeri',f'memory-cashier-{uuid.uuid4().hex}@example.test')
    uid=staff.request.get(BASE+'/api/v1/auth/me').json()['userId']; member=post('/memberships',{'userId':uid})
    send(page,'PUT',f'/memberships/{member["id"]}/sales-permissions',{'role':'Cashier','canCollectPayments':False,'canSellOnCredit':True,'canReturnSales':False,'canRefundSales':False,'canChangeSalePrices':False,'maxDiscountPercent':0,'version':member['version'],'reason':'Kasiyer görevi'})
    own=send(staff,'POST','/sales',{'customerId':customer,'operationDate':today,'lines':[{'productId':service,'quantity':1,'unitPrice':50,'taxRate':20,'priceMode':'TaxInclusive'}]})
    staff.reload(); nav(staff,'Satışlar'); staff.locator(f'[data-action=sale-details][data-id="{own["id"]}"]').click()
    sd=staff.get_by_role('dialog'); sd.get_by_role('button',name='Bu satıştan yeni sepet',exact=True).click()
    expect(sd.get_by_label('Birim satış fiyatı (₺)',exact=True)).to_be_disabled()
    expect(sd.locator('[data-price-memory]')).to_contain_text('Kendi satışların')
    expect(sd.get_by_role('button',name='Son fiyatı kullan',exact=True)).to_be_disabled()
    staff_context.close(); context.close()


def run_browser():
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch(channel='chrome', headless=True)
        errors = []
        if '--blazor-only' in sys.argv:
            from blazor_flow import run
            run(browser, BASE, ARTIFACTS)
            browser.close()
            print('Blazor UI testleri geçti: kayıt/giriş, CSRF, işletme seçimi/izolasyonu, stoklu ürün/hizmet, rol, yetki iptali, derin bağlantı ve telefon görünümü.', flush=True)
            return
        if '--sales-memory-only' in sys.argv:
            sales_memory_flow(browser,errors); assert not errors,errors; browser.close()
            print('Son fiyat/tekrar sepet/güncel kart/stok/arşiv/taslak/yarış/Genel Müşteri/kasiyer UI kontrolleri geçti.',flush=True)
            return
        if '--collections-only' in sys.argv:
            collection_flow(browser,errors); assert not errors,errors; browser.close()
            print('Toplu tahsilat/dağılım/devir/satış/hesap/geçmiş/kayıp yanıt/telefon UI kontrolleri geçti.',flush=True)
            return
        if '--party-openings-only' in sys.argv:
            party_opening_flow(browser, errors); assert not errors, errors; browser.close()
            print('Cari devir/düzeltme/ekstre/rol ayrımı/kayıp yanıt/telefon UI kontrolleri geçti.', flush=True)
            return
        if '--cash-count-only' in sys.argv:
            cash_count_flow(browser, errors); assert not errors, errors; browser.close()
            print('Kasa sayımı/fark/güncelleme/geçmiş/kayıp yanıt/telefon UI kontrolleri geçti.', flush=True)
            return
        if '--cashier-only' in sys.argv:
            cashier_flow(browser, errors); assert not errors, errors; browser.close()
            print('Kasiyer yetki/satış/iskonto/gizlilik/iptal UI kontrolleri geçti.', flush=True)
            return
        if '--sale-drafts-only' in sys.argv:
            sale_draft_flow(browser, errors); assert not errors, errors; browser.close()
            print('Sepet taslağı/bekletme/yenileme/fiyat-stok/sekme/izolasyon kontrolleri geçti.', flush=True)
            return
        if '--mixed-checkout-only' in sys.argv:
            mixed_checkout_flow(browser, errors); assert not errors, errors; browser.close()
            print('Karma ödeme/hesaplar/toplam/yuvarlama/güvenli tekrar UI kontrolleri geçti.', flush=True)
            return
        if '--discount-only' in sys.argv:
            discount_flow(browser, errors); assert not errors, errors; browser.close()
            print('İskonto/yüzde/tutar/KDV/peşin satış/özet UI kontrolleri geçti.', flush=True)
            return
        if '--checkout-only' in sys.argv:
            checkout_flow(browser, errors); assert not errors, errors; browser.close()
            print('Peşin satış/Genel Müşteri/atomik tahsilat UI kontrolleri geçti.', flush=True)
            return
        if '--product-edit-only' in sys.argv:
            product_edit_flow(browser, errors); assert not errors, errors; browser.close()
            print('Ürün kartı/fiyat/geçmiş/arşiv UI kontrolleri geçti.', flush=True)
            return
        if '--party-contacts-only' in sys.argv:
            party_contact_flow(browser, errors); assert not errors, errors; browser.close()
            print('Cari iletişim/WhatsApp UI kontrolleri geçti.', flush=True)
            return
        if '--whatsapp-sharing-only' in sys.argv:
            whatsapp_file_flow(browser, errors); assert not errors, errors; browser.close()
            print('WhatsApp metin/dosya paylaşım UI kontrolleri geçti.', flush=True)
            return
        if '--reminders-only' in sys.argv:
            reminder_flow(browser, errors); assert not errors, errors; browser.close()
            print('Hatırlatma UI kontrolleri geçti.', flush=True)
            return
        if '--due-date-edit-only' in sys.argv:
            due_date_edit_flow(browser, errors); assert not errors, errors; browser.close()
            print('Vade düzenleme UI kontrolleri geçti.', flush=True)
            return
        if '--opening-stock-only' in sys.argv:
            opening_stock_flow(browser, errors); assert not errors, errors; browser.close()
            print('Başlangıç stoğu UI kontrolleri geçti.', flush=True)
            return
        if '--receivables-only' in sys.argv:
            receivables_flow(browser, errors); assert not errors, errors; browser.close()
            print('Vade UI testleri geçti: tarih doğrulama, kayıp yanıt sonrası tekrar, filtreler, tahsilat/iade, kapalı satışların dışlanması, sayfalama, XSS ve telefon görünümü.', flush=True)
            return
        if '--barcode-only' in sys.argv:
            barcode_flow(browser, errors)
            assert not errors, errors
            browser.close()
            print('Barkod UI testleri geçti: elle/okuyucu, fiyat koruma, gerçek EAN-13 çözümleme, kamera hataları/izin iptali, kaynak temizliği, XSS, satış onayı ve stok düşümü.', flush=True)
            return
        if '--imports-only' not in sys.argv:
            sales_memory_flow(browser,errors)
            collection_flow(browser,errors)
            party_opening_flow(browser, errors)
            cash_count_flow(browser, errors)
            cashier_flow(browser, errors)
            sale_draft_flow(browser, errors)
            mixed_checkout_flow(browser, errors)
            discount_flow(browser, errors)
            checkout_flow(browser, errors)
            product_edit_flow(browser, errors)
            party_contact_flow(browser, errors)
            whatsapp_file_flow(browser, errors)
            reminder_flow(browser, errors)
            due_date_edit_flow(browser, errors)
            opening_stock_flow(browser, errors)
            receivables_flow(browser, errors)
            barcode_flow(browser, errors)
        card_import_flow(browser, errors)
        if '--imports-only' in sys.argv:
            assert not errors, errors
            browser.close()
            print('CSV UI testleri geçti: ürün/cari, UTF-8, önizleme, dosya değişimi, onay, vazgeçme, kayıp yanıt sonrası tekrar, 100 kayıt sonrası arama/seçim, filtrelerden bağımsız dosya indirme, indirme hatasında tekrar, başka işletmeye geri aktarma ve telefon görünümü.', flush=True)
            return
        desktop = browser.new_context(viewport={'width': 1440, 'height': 1000}, locale='tr-TR', timezone_id='Europe/Istanbul')
        owner = desktop.new_page()
        # Keep the existing October 19 financial scenario stable across calendar days; timers keep running.
        owner.clock.set_fixed_time('2026-10-19T12:00:00Z')
        owner.on('pageerror', lambda error: (errors.append(str(error)), print('Tarayıcı hatası:', str(error), flush=True)))
        owner.goto(BASE)
        expect(owner.get_by_role('heading', name='Yeniden merhaba.')).to_be_visible()
        owner.screenshot(path=str(ARTIFACTS / 'giris-masaustu.png'), full_page=True)
        no_overflow(owner)
        signup(owner, 'Deniz Yılmaz', f'owner-{uuid.uuid4().hex}@example.test')
        owner.get_by_label('İşletme adı', exact=True).fill('Çınar İletişim')
        owner.get_by_role('button', name='İşletmemi oluştur').click()
        expect(owner.get_by_role('heading', name='Merhaba, Deniz')).to_be_visible()
        expect(owner.get_by_role('heading', name='İlk ürününle başlayalım.')).to_be_visible()
        nav(owner, 'Ürünler')
        product(owner, 'iPhone 15 Silikon Kılıf', 'KILIF-001')
        expect(owner.get_by_role('cell', name=re.compile('149,90'))).to_be_visible()
        product(owner, 'Mükerrer ürün', 'KILIF-001', save=False)
        try:
            expect(owner.get_by_role('dialog').get_by_role('alert')).to_contain_text('zaten kullanılıyor', timeout=10000)
        except AssertionError:
            owner.screenshot(path=str(ARTIFACTS / 'hata-mukerrer-urun.png'), full_page=True)
            print('Ürün formu durumu:', owner.locator('#modal').inner_text(), 'JS:', errors, flush=True)
            raise
        owner.get_by_role('dialog').get_by_role('button', name='Vazgeç').click()
        product(owner, 'Ekran Koruyucu Uygulama', 'HIZMET-001', '100', service=True)
        owner.get_by_role('button', name='Hizmetler', exact=True).click()
        expect(owner.get_by_text('Ekran Koruyucu Uygulama', exact=True)).to_be_visible()
        expect(owner.get_by_text('iPhone 15 Silikon Kılıf', exact=True)).to_have_count(0)
        owner.get_by_role('button', name='Aktif kartlar', exact=True).click()
        owner.get_by_role('searchbox').fill('kilif')
        expect(owner.get_by_text('iPhone 15 Silikon Kılıf', exact=True)).to_be_visible()
        expect(owner.get_by_text('Ekran Koruyucu Uygulama', exact=True)).to_have_count(0)
        owner.get_by_role('searchbox').fill('')
        owner.screenshot(path=str(ARTIFACTS / 'urunler-masaustu.png'), full_page=True)
        nav(owner, 'Cariler')
        owner.get_by_role('button', name='Cari ekle', exact=True).click()
        dialog = owner.get_by_role('dialog')
        dialog.get_by_label('Cari adı / unvanı').fill('Deniz İletişim')
        dialog.get_by_label('Cari kodu').fill('CARI-001')
        dialog.get_by_label('Tedarikçi', exact=True).check()
        dialog.get_by_role('button', name='Cariyi kaydet').click()
        expect(dialog).not_to_be_visible()
        expect(owner.get_by_text('Deniz İletişim', exact=True)).to_be_visible()
        owner.get_by_role('button', name='Tedarikçiler', exact=True).click()
        expect(owner.get_by_text('Deniz İletişim', exact=True)).to_be_visible()
        nav(owner, 'Mal girişleri')
        owner.get_by_role('button', name='Mal girişi', exact=True).click()
        dialog = owner.get_by_role('dialog')
        dialog.get_by_label('Tedarikçi', exact=True).select_option(label='CARI-001 · Deniz İletişim')
        dialog.get_by_label('Ürün', exact=True).select_option(label='KILIF-001 · iPhone 15 Silikon Kılıf')
        expect(dialog.get_by_label('Ürün', exact=True).locator('option')).to_have_count(2)  # service excluded
        dialog.get_by_label('İşlem tarihi', exact=True).fill('2026-10-18')
        dialog.get_by_label('Miktar', exact=True).fill('10')
        dialog.get_by_label('Birim alış fiyatı (₺)', exact=True).fill('100')
        dialog.get_by_label('Belge / irsaliye no (isteğe bağlı)').fill('IRS-001')
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'mal-girisi-telefon.png'), full_page=True)
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        dialog.get_by_role('button', name='Satır ekle', exact=True).click()
        expect(dialog.locator('[data-receipt-line]')).to_have_count(2)
        dialog.locator('[data-receipt-line]').last.get_by_role('button', name='Satırı kaldır').click()
        dialog.get_by_label('Miktar', exact=True).fill('5')
        dialog.get_by_role('button', name='Satır ekle', exact=True).click()
        second = dialog.locator('[data-receipt-line]').last
        second.get_by_label('Ürün', exact=True).select_option(label='KILIF-001 · iPhone 15 Silikon Kılıf')
        second.get_by_label('Miktar', exact=True).fill('5')
        second.get_by_label('Birim alış fiyatı (₺)', exact=True).fill('100')

        # Simulate an uncertain response AFTER the server has committed the financial posting.
        def uncertain_response(route):
            response = route.fetch()
            assert response.status == 201
            route.fulfill(status=503, content_type='application/json', body='{"title":"simulated response loss"}')

        owner.route('**/goods-receipts', uncertain_response, times=1)
        dialog.get_by_role('button', name='Mal girişini kaydet', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
        expect(dialog.get_by_label('Tedarikçi', exact=True)).to_be_disabled()
        owner.reload()
        expect(owner.get_by_text('MG-2026-000001', exact=True)).to_be_visible()
        owner.get_by_role('button', name='Mal girişi', exact=True).click()
        expect(owner.get_by_role('heading', name='Mal girişi sonucunu kontrol et')).to_be_visible()
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
        expect(dialog).not_to_be_visible()
        expect(owner.get_by_text('MG-2026-000001', exact=True)).to_be_visible()
        expect(owner.locator('#results-region tbody tr')).to_have_count(1)
        owner.get_by_role('button', name='MG-2026-000001 ayrıntıları').click()
        expect(owner.get_by_role('dialog')).to_contain_text('1.200,00')
        owner.screenshot(path=str(ARTIFACTS / 'mal-girisi-detay.png'), full_page=True)
        owner.get_by_role('dialog').get_by_role('button', name='Tamam', exact=True).click()
        nav(owner, 'Ürünler')
        expect(owner.get_by_text('Stok: 10 Adet', exact=True)).to_be_visible()
        nav(owner, 'Cariler')
        owner.get_by_role('button', name='Deniz İletişim ayrıntıları').click()
        expect(owner.get_by_role('dialog')).to_contain_text('Tedarikçi bakiyesi (alış ve devir)')
        expect(owner.get_by_role('dialog')).to_contain_text('1.200,00')
        owner.get_by_role('dialog').get_by_role('button', name='Tamam', exact=True).click()
        nav(owner, 'Satışlar')
        owner.get_by_role('button', name='Yeni satış', exact=True).click()
        dialog = owner.get_by_role('dialog')
        dialog.get_by_label('Müşteri', exact=True).select_option(label='CARI-001 · Deniz İletişim')
        dialog.get_by_label('Ürün', exact=True).select_option(label='KILIF-001 · iPhone 15 Silikon Kılıf')
        expect(dialog.get_by_label('Birim satış fiyatı (₺)', exact=True)).to_have_value('149.9')
        expect(dialog.get_by_label('Satış fiyatı', exact=True)).to_have_value('TaxInclusive')
        expect(dialog.get_by_text('Mevcut stok: 10 Adet', exact=True)).to_be_visible()
        dialog.get_by_label('İşlem tarihi', exact=True).fill('2026-10-18')
        dialog.get_by_label('Birim satış fiyatı (₺)', exact=True).fill('120')
        dialog.get_by_label('Miktar', exact=True).fill('11')
        dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('stok yetersiz')
        expect(dialog.get_by_label('Müşteri', exact=True)).to_be_enabled()
        dialog.get_by_label('Miktar', exact=True).fill('2')
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'satis-telefon.png'), full_page=True)
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        owner.route('**/sales', uncertain_response, times=1)
        dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
        expect(dialog.get_by_label('Müşteri', exact=True)).to_be_disabled()
        owner.reload()
        expect(owner.get_by_text('ST-2026-000001', exact=True)).to_be_visible()
        owner.get_by_role('button', name='Yeni satış', exact=True).click()
        expect(owner.get_by_role('heading', name='Satış sonucunu kontrol et')).to_be_visible()
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
        expect(dialog).not_to_be_visible()
        expect(owner.locator('#results-region tbody tr')).to_have_count(1)
        owner.get_by_role('button', name='ST-2026-000001 ayrıntıları').click()
        expect(dialog).to_contain_text('Müşteriye eklenen borç')
        expect(dialog).to_contain_text('240,00')
        owner.screenshot(path=str(ARTIFACTS / 'satis-detay.png'), full_page=True)
        summary_url = sale_summary_preview(owner, errors, 'satis-ozeti-odenmemis', '240,00', '0,00')
        dialog.get_by_role('button', name='Paylaşım bağlantıları', exact=True).click()
        expect(dialog.get_by_text('Henüz paylaşım bağlantısı yok.', exact=True)).to_be_visible()
        dialog.get_by_label('Bağlantı geçerliliği', exact=True).select_option('7')
        owner.route('**/shares', uncertain_response, times=1)
        dialog.get_by_role('button', name='Paylaşım bağlantısı oluştur', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
        owner.reload()
        expect(owner.get_by_role('heading', name='Satışlar', exact=True)).to_be_visible()
        owner.get_by_role('button', name='Paylaşım sonucunu kontrol et', exact=True).click()
        dialog.get_by_role('button', name='Önceki bağlantıyı doğrula', exact=True).click()
        expect(dialog.locator('.share-link-list article')).to_have_count(1)
        expect(dialog.locator('.share-link-list')).to_contain_text('Aktif')
        customer_link = dialog.get_by_role('link', name='Önizle', exact=True).get_attribute('href')
        customer_path = urllib.parse.urlparse(customer_link).path
        whatsapp_url = dialog.get_by_role('link', name='WhatsApp’ta aç', exact=True).get_attribute('href')
        assert urllib.parse.urlparse(whatsapp_url).netloc == 'web.whatsapp.com'
        assert customer_link in urllib.parse.parse_qs(urllib.parse.urlparse(whatsapp_url).query)['text'][0]
        # Never open WhatsApp or send a message in tests.
        owner.evaluate("Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: async text => { window.__copiedShare = text; } } })")
        dialog.get_by_role('button', name='Bağlantıyı kopyala', exact=True).click()
        assert owner.evaluate('window.__copiedShare') == customer_link
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'satis-paylasim-baglantisi-telefon.png'), full_page=True)
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        customer_context = browser.new_context(viewport={'width': 390, 'height': 844}, locale='tr-TR')
        customer_page = customer_context.new_page()
        response = customer_page.goto(BASE + customer_path)
        assert response.status == 200
        expect(customer_page.locator('[data-summary-remaining]')).to_contain_text('240,00')
        expect(customer_page.get_by_text('Uygulamaya dön', exact=True)).to_have_count(0)
        expect(customer_page.locator('[data-export-base]')).to_have_count(0)
        no_overflow(customer_page)
        customer_page.screenshot(path=str(ARTIFACTS / 'musteri-satis-baglantisi.png'), full_page=True)
        dialog.get_by_role('button', name='Kapat', exact=True).click()
        owner.get_by_role('button', name='ST-2026-000001 ayrıntıları').click()
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        nav(owner, 'Ürünler')
        expect(owner.get_by_text('Stok: 8 Adet', exact=True)).to_be_visible()
        nav(owner, 'Cariler')
        owner.get_by_role('button', name='Deniz İletişim ayrıntıları').click()
        expect(dialog).to_contain_text('Müşteri bakiyesi (satış ve devir)')
        expect(dialog).to_contain_text('240,00')
        expect(dialog).to_contain_text('1.200,00')  # supplier balance remains separate
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        # Seed explicit flow accounts before collecting or paying. No real bank/POS call is made.
        tenant_id = owner.request.get(BASE + '/api/v1/tenants').json()[0]['tenantId']
        flow_accounts = {}
        for kind in ['Cash', 'Bank', 'Pos']:
            csrf = owner.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']
            opened = owner.request.post(BASE + f'/api/v1/tenants/{tenant_id}/financial-accounts', headers={'X-CSRF-TOKEN': csrf, 'Idempotency-Key': str(uuid.uuid4())}, data={
                'code': f'FLOW-{kind}', 'name': f'Akış {kind}', 'kind': kind, 'openingDate': '2000-01-01', 'openingBalance': 10000 if kind == 'Bank' else 0})
            assert opened.status == 201, opened.text()
            flow_accounts[kind] = opened.json()['account']['id']
        nav(owner, 'Satışlar')
        owner.get_by_role('button', name='ST-2026-000001 ayrıntıları').click()
        dialog.get_by_role('button', name='Tahsilat al', exact=True).click()
        dialog.get_by_label('Hesap', exact=True).select_option(flow_accounts['Cash'])
        expect(dialog.get_by_label('Tahsilat tutarı (₺)', exact=True)).to_have_value('240')
        dialog.get_by_label('Tahsilat tutarı (₺)', exact=True).fill('100')
        dialog.get_by_label('Tahsilat tarihi', exact=True).fill('2026-10-19')
        dialog.get_by_label('Açıklama / referans (isteğe bağlı)').fill('İlk ödeme')
        expect(dialog.get_by_label('Tahsilat tutarı (₺)', exact=True)).to_have_value('100')
        expect(dialog.get_by_label('Açıklama / referans (isteğe bağlı)', exact=True)).to_have_value('İlk ödeme')
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'tahsilat-telefon.png'), full_page=True)
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        owner.route('**/payments', uncertain_response, times=1)
        dialog.get_by_role('button', name='Tahsilatı kaydet', exact=True).click()
        try:
            expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
        except Exception:
            owner.screenshot(path=str(ARTIFACTS / 'tahsilat-hata.png'), full_page=True)
            (ARTIFACTS / 'tahsilat-hata.html').write_text(owner.content())
            print('Tarayıcı hataları:', errors, flush=True)
            raise
        owner.reload()
        expect(owner.get_by_text('ST-2026-000001', exact=True)).to_be_visible()
        owner.get_by_role('button', name='ST-2026-000001 ayrıntıları').click()
        dialog.get_by_role('button', name='Tahsilat sonucunu kontrol et', exact=True).click()
        expect(dialog.get_by_role('heading', name='Tahsilat sonucunu kontrol et')).to_be_visible()
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
        expect(dialog.get_by_role('heading', name='ST-2026-000001', exact=True)).to_be_visible()
        expect(dialog.get_by_text('140,00', exact=False)).to_be_visible()
        expect(dialog.locator('.payment-history article')).to_have_count(1)
        owner.screenshot(path=str(ARTIFACTS / 'kismi-tahsilat-detay.png'), full_page=True)
        sale_summary_preview(owner, errors, 'satis-ozeti-kismi-tahsilat', '140,00', '0,00', payments=1)
        customer_page.reload()
        expect(customer_page.locator('[data-summary-remaining]')).to_contain_text('240,00')  # Fixed snapshot, even after collection.
        dialog.get_by_role('button', name='Paylaşım bağlantıları', exact=True).click()
        dialog.get_by_role('button', name='Bağlantıyı iptal et', exact=True).click()
        expect(dialog.locator('.share-link-list')).to_contain_text('İptal edilmiş')
        assert customer_page.goto(BASE + customer_path).status == 404
        expect(customer_page.get_by_role('heading', name='Bu bağlantı kullanılamıyor.', exact=True)).to_be_visible()
        expect(customer_page.get_by_text('Deniz İletişim', exact=True)).to_have_count(0)
        customer_context.close()
        dialog.get_by_role('button', name='Kapat', exact=True).click()
        owner.get_by_role('button', name='ST-2026-000001 ayrıntıları').click()
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        nav(owner, 'Cariler')
        owner.get_by_role('button', name='Deniz İletişim ayrıntıları').click()
        expect(dialog).to_contain_text('140,00')
        expect(dialog).to_contain_text('1.200,00')
        dialog.get_by_role('button', name='Cari ekstre', exact=True).click()
        expect(dialog.get_by_role('heading', name='Cari ekstre', exact=True)).to_be_visible()
        expect(dialog.locator('.statement-table tbody tr')).to_have_count(3)
        expect(dialog.locator('.statement-totals > div').nth(3)).to_contain_text(re.compile(r'-.*1\.060,00'))
        owner.screenshot(path=str(ARTIFACTS / 'cari-ekstre-masaustu.png'), full_page=True)
        dialog.get_by_label('Başlangıç tarihi', exact=True).fill('2026-10-19')
        dialog.get_by_label('Bitiş tarihi', exact=True).fill('2026-10-19')
        dialog.get_by_role('button', name='Göster', exact=True).click()
        expect(dialog.locator('.statement-table tbody tr')).to_have_count(1)
        expect(dialog.locator('.statement-totals > div').first).to_contain_text(re.compile(r'-.*960,00'))
        expect(dialog.locator('.statement-totals > div').nth(3)).to_contain_text(re.compile(r'-.*1\.060,00'))
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'cari-ekstre-telefon.png'), full_page=True)
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        dialog.get_by_label('Başlangıç tarihi', exact=True).fill('2030-01-01')
        dialog.get_by_label('Bitiş tarihi', exact=True).fill('2030-01-02')
        dialog.get_by_role('button', name='Göster', exact=True).click()
        expect(dialog.get_by_role('heading', name='Bu tarih aralığında hareket yok.')).to_be_visible()
        expect(dialog.locator('.statement-totals > div').first).to_contain_text(re.compile(r'-.*1\.060,00'))
        dialog.get_by_role('button', name='Tüm tarihler', exact=True).click()
        expect(dialog.locator('.statement-table tbody tr')).to_have_count(3)
        dialog.get_by_label('Başlangıç tarihi', exact=True).fill('2026-10-20')
        dialog.get_by_label('Bitiş tarihi', exact=True).fill('2026-10-19')
        dialog.get_by_role('button', name='Göster', exact=True).click()
        assert not dialog.get_by_label('Bitiş tarihi', exact=True).evaluate('(input) => input.validity.valid')
        dialog.get_by_role('button', name='Kapat', exact=True).click()
        nav(owner, 'Satışlar')
        owner.get_by_role('button', name='ST-2026-000001 ayrıntıları').click()
        dialog.get_by_role('button', name='Tahsilat al', exact=True).click()
        dialog.get_by_label('Ödeme yöntemi').select_option('Card')
        dialog.get_by_label('Hesap', exact=True).select_option(flow_accounts['Pos'])
        owner.route('**/payments', uncertain_response, times=1)
        dialog.get_by_role('button', name='Tahsilatı kaydet', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
        owner.reload()
        expect(owner.get_by_text('ST-2026-000001', exact=True)).to_be_visible()
        owner.get_by_role('button', name='ST-2026-000001 ayrıntıları').click()
        # Even a fully paid sale must allow confirmation of its uncertain payment result.
        dialog.get_by_role('button', name='Tahsilat sonucunu kontrol et', exact=True).click()
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
        expect(dialog.get_by_role('heading', name='ST-2026-000001', exact=True)).to_be_visible()
        expect(dialog.locator('.payment-history article')).to_have_count(2)
        expect(dialog.get_by_role('button', name='Tahsilat al', exact=True)).to_have_count(0)
        dialog.get_by_role('button', name='Ürün iadesi', exact=True).click()
        dialog.get_by_label('KILIF-001 · iPhone 15 Silikon Kılıf', exact=True).fill('3')
        dialog.get_by_label('İade nedeni').fill('Ambalaj hasarı')
        dialog.get_by_role('button', name='İadeyi kaydet', exact=True).click()
        assert not dialog.locator('[data-return-line]').evaluate('(input) => input.validity.valid')
        dialog.locator('[data-return-line]').fill('1')
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'satis-iadesi-telefon.png'), full_page=True)
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        dialog.get_by_role('button', name='İadeyi kaydet', exact=True).click()
        expect(dialog.get_by_role('heading', name='ST-2026-000001', exact=True)).to_be_visible()
        expect(dialog.locator('.details-list > div').filter(has=owner.locator('dt', has_text='Müşteriye geri ödenecek'))).to_contain_text('120,00')
        expect(dialog.get_by_text('IA-2026-000001', exact=False)).to_have_count(1)
        owner.screenshot(path=str(ARTIFACTS / 'satis-iadesi-detay-masaustu.png'), full_page=True)
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        nav(owner, 'Ürünler')
        expect(owner.get_by_text('Stok: 9 Adet', exact=True)).to_be_visible()
        product(owner, 'USB Kablo', 'KABLO-001', '50')
        owner.get_by_role('button', name='iPhone 15 Silikon Kılıf ayrıntıları').click()
        owner.route('**/stock-movements?*', lambda route: route.fulfill(status=503, content_type='application/json', body='{"title":"temporary error"}'), times=1)
        dialog.get_by_role('button', name='Stok hareketleri', exact=True).click()
        expect(dialog.get_by_role('alert')).to_be_visible()
        dialog.get_by_role('button', name='Yeniden dene', exact=True).click()
        expect(dialog.get_by_role('heading', name='Stok hareketleri', exact=True)).to_be_visible()
        expect(dialog.locator('.stock-table tbody tr')).to_have_count(4)
        expect(dialog.locator('.stock-totals > div').nth(1)).to_contain_text('11 Adet')
        expect(dialog.locator('.stock-totals > div').nth(2)).to_contain_text('2 Adet')
        expect(dialog.locator('.stock-totals > div').nth(3)).to_contain_text('9 Adet')
        expect(dialog.locator('.stock-table tbody tr').filter(has_text='Satış iadesi')).to_have_count(1)
        expect(dialog.locator('.stock-table tbody tr').last).to_contain_text('Deniz İletişim')
        expect(dialog.get_by_role('button', name='Önceki', exact=True)).to_be_disabled()
        expect(dialog.get_by_role('button', name='Sonraki', exact=True)).to_be_disabled()
        owner.screenshot(path=str(ARTIFACTS / 'stok-hareketleri-masaustu.png'), full_page=True)
        dialog.get_by_label('Başlangıç tarihi', exact=True).fill('2026-10-19')
        dialog.get_by_label('Bitiş tarihi', exact=True).fill('2026-10-19')
        dialog.get_by_role('button', name='Göster', exact=True).click()
        expect(dialog.locator('.stock-table tbody tr')).to_have_count(1)
        expect(dialog.locator('.stock-totals > div').first).to_contain_text('8 Adet')
        expect(dialog.locator('.stock-totals > div').nth(3)).to_contain_text('9 Adet')
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        region = dialog.get_by_role('region', name='Stok hareketleri tablosu')
        assert region.evaluate('(el) => el.scrollWidth > el.clientWidth')
        owner.screenshot(path=str(ARTIFACTS / 'stok-hareketleri-telefon.png'), full_page=True)
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        dialog.get_by_label('Başlangıç tarihi', exact=True).fill('2030-01-01')
        dialog.get_by_label('Bitiş tarihi', exact=True).fill('2030-01-02')
        dialog.get_by_role('button', name='Göster', exact=True).click()
        expect(dialog.get_by_role('heading', name='Bu tarih aralığında stok hareketi yok.')).to_be_visible()
        expect(dialog.locator('.stock-totals > div').first).to_contain_text('9 Adet')
        dialog.get_by_role('button', name='Tüm tarihler', exact=True).click()
        expect(dialog.locator('.stock-table tbody tr')).to_have_count(4)
        expect(dialog.get_by_label('Ürün', exact=True).locator('option')).to_have_count(2)
        dialog.get_by_label('Ürün', exact=True).select_option(label='KABLO-001 · USB Kablo')
        dialog.get_by_role('button', name='Göster', exact=True).click()
        expect(dialog.get_by_role('heading', name='Bu tarih aralığında stok hareketi yok.')).to_be_visible()
        expect(dialog.locator('.stock-totals > div').first).to_contain_text('0 Adet')
        dialog.get_by_label('Ürün', exact=True).select_option(label='KILIF-001 · iPhone 15 Silikon Kılıf')
        dialog.get_by_role('button', name='Göster', exact=True).click()
        expect(dialog.locator('.stock-table tbody tr')).to_have_count(4)
        dialog.get_by_label('Başlangıç tarihi', exact=True).fill('2026-10-20')
        dialog.get_by_label('Bitiş tarihi', exact=True).fill('2026-10-19')
        dialog.get_by_role('button', name='Göster', exact=True).click()
        assert not dialog.get_by_label('Bitiş tarihi', exact=True).evaluate('(input) => input.validity.valid')
        dialog.get_by_role('button', name='Kapat', exact=True).click()
        owner.get_by_role('button', name='Ekran Koruyucu Uygulama ayrıntıları').click()
        expect(dialog.get_by_role('button', name='Stok hareketleri', exact=True)).to_have_count(0)
        expect(dialog.get_by_role('button', name='Stok sayımı', exact=True)).to_have_count(0)
        expect(dialog.get_by_role('button', name='Kritik stok seviyesi', exact=True)).to_have_count(0)
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        nav(owner, 'Satışlar')
        owner.get_by_role('button', name='ST-2026-000001 ayrıntıları').click()
        dialog.get_by_role('button', name='Ürün iadesi', exact=True).click()
        dialog.locator('[data-return-line]').fill('1')
        dialog.get_by_label('İade nedeni').fill('Kalan ürün iadesi')
        owner.route('**/returns', uncertain_response, times=1)
        dialog.get_by_role('button', name='İadeyi kaydet', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
        owner.reload()
        expect(owner.get_by_text('ST-2026-000001', exact=True)).to_be_visible()
        owner.get_by_role('button', name='ST-2026-000001 ayrıntıları').click()
        dialog.get_by_role('button', name='İade sonucunu kontrol et', exact=True).click()
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
        expect(dialog.get_by_role('heading', name='ST-2026-000001', exact=True)).to_be_visible()
        expect(dialog.get_by_role('button', name='Ürün iadesi', exact=True)).to_have_count(0)
        expect(dialog.locator('.details-list > div').filter(has=owner.locator('dt', has_text='Müşteriye geri ödenecek'))).to_contain_text('240,00')
        expect(dialog.get_by_text('IA-2026-000002', exact=False)).to_have_count(1)
        sale_summary_preview(owner, errors, 'satis-ozeti-geri-odenecek', '0,00', '240,00', payments=2, returns=2)
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        nav(owner, 'Cariler')
        owner.get_by_role('button', name='Deniz İletişim ayrıntıları').click()
        expect(dialog).to_contain_text('Müşteriye geri ödenecek')
        dialog.get_by_role('button', name='Cari ekstre', exact=True).click()
        expect(dialog.locator('.statement-table tbody tr')).to_have_count(6)
        expect(dialog.locator('.statement-table tbody tr').filter(has_text='Satış iadesi')).to_have_count(2)
        dialog.get_by_role('button', name='Kapat', exact=True).click()
        nav(owner, 'Satışlar')
        owner.get_by_role('button', name='ST-2026-000001 ayrıntıları').click()
        dialog.get_by_role('button', name='Para iadesi yap', exact=True).click()
        dialog.get_by_label('Hesap', exact=True).select_option(flow_accounts['Cash'])
        dialog.get_by_label('Geri ödeme tutarı (₺)', exact=True).fill('241')
        dialog.get_by_role('button', name='Para iadesini kaydet', exact=True).click()
        assert not dialog.get_by_label('Geri ödeme tutarı (₺)', exact=True).evaluate('(input) => input.validity.valid')
        dialog.get_by_label('Geri ödeme tutarı (₺)', exact=True).fill('140')
        dialog.get_by_role('button', name='Para iadesini kaydet', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('bakiyesi bu ödeme için yetersiz')
        expect(dialog.get_by_label('Hesap', exact=True)).to_be_enabled()
        dialog.get_by_label('Geri ödeme tutarı (₺)', exact=True).fill('100')
        dialog.get_by_label('Ödeme yöntemi', exact=True).select_option('Bank')
        dialog.get_by_label('Hesap', exact=True).select_option(flow_accounts['Bank'])
        dialog.get_by_label('Açıklama / referans (isteğe bağlı)', exact=True).fill('Havale ile geri ödendi')
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'para-iadesi-telefon.png'), full_page=True)
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        dialog.get_by_role('button', name='Para iadesini kaydet', exact=True).click()
        expect(dialog.get_by_role('heading', name='ST-2026-000001', exact=True)).to_be_visible()
        expect(dialog.locator('.details-list > div').filter(has=owner.locator('dt', has_text='Müşteriye geri ödenecek'))).to_contain_text('140,00')
        expect(dialog.locator('.refund-history article')).to_have_count(1)
        dialog.get_by_role('button', name='Para iadesi yap', exact=True).click()
        expect(dialog.get_by_label('Geri ödeme tutarı (₺)', exact=True)).to_have_value('140')
        dialog.get_by_label('Ödeme yöntemi', exact=True).select_option('Card')
        dialog.get_by_label('Hesap', exact=True).select_option(flow_accounts['Pos'])
        owner.route('**/refunds', uncertain_response, times=1)
        dialog.get_by_role('button', name='Para iadesini kaydet', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
        owner.reload()
        expect(owner.get_by_text('ST-2026-000001', exact=True)).to_be_visible()
        owner.get_by_role('button', name='ST-2026-000001 ayrıntıları').click()
        dialog.get_by_role('button', name='Para iadesi sonucunu kontrol et', exact=True).click()
        # A retry rejected before processing (e.g. CSRF) does not resolve the original committed request.
        owner.route('**/refunds', lambda route: route.fulfill(status=400, content_type='application/json', body='{"title":"Bad Request"}'), times=1)
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
        dialog.get_by_role('button', name='Kapat', exact=True).click()
        owner.reload()
        expect(owner.get_by_text('ST-2026-000001', exact=True)).to_be_visible()
        owner.get_by_role('button', name='ST-2026-000001 ayrıntıları').click()
        dialog.get_by_role('button', name='Para iadesi sonucunu kontrol et', exact=True).click()
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
        expect(dialog.get_by_role('heading', name='ST-2026-000001', exact=True)).to_be_visible()
        expect(dialog.get_by_role('button', name='Para iadesi yap', exact=True)).to_have_count(0)
        expect(dialog.get_by_role('button', name='Tahsilat al', exact=True)).to_have_count(0)
        expect(dialog.locator('.refund-history article')).to_have_count(2)
        expect(dialog.locator('.details-list > div').filter(has=owner.locator('dt', has_text='Müşteriye geri ödenecek'))).to_contain_text('0,00')
        expect(dialog.locator('.details-list > div').filter(has=owner.locator('dt', has_text='Geri ödenen'))).to_contain_text('240,00')
        owner.screenshot(path=str(ARTIFACTS / 'para-iadesi-detay-masaustu.png'), full_page=True)
        sale_summary_preview(owner, errors, 'satis-ozeti-kapanmis', '0,00', '0,00', payments=2, returns=2, refunds=2)
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        nav(owner, 'Cariler')
        owner.get_by_role('button', name='Deniz İletişim ayrıntıları').click()
        expect(dialog.locator('.details-list > div').filter(has=owner.locator('dt', has_text='Müşteri bakiyesi (satış ve devir)'))).to_contain_text('0,00')
        dialog.get_by_role('button', name='Cari ekstre', exact=True).click()
        expect(dialog.locator('.statement-table tbody tr')).to_have_count(8)
        expect(dialog.locator('.statement-table tbody tr').filter(has_text='Para iadesi')).to_have_count(2)
        expect(dialog.locator('.statement-totals > div').nth(3)).to_contain_text(re.compile(r'-.*1\.200,00'))
        dialog.get_by_role('button', name='Kapat', exact=True).click()
        nav(owner, 'Mal girişleri')
        owner.get_by_role('button', name='MG-2026-000001 ayrıntıları').click()
        dialog.get_by_role('button', name='Ödeme yap', exact=True).click()
        dialog.get_by_label('Hesap', exact=True).select_option(flow_accounts['Cash'])
        dialog.get_by_label('Ödeme tutarı (₺)', exact=True).fill('1201')
        dialog.get_by_role('button', name='Ödemeyi kaydet', exact=True).click()
        assert not dialog.get_by_label('Ödeme tutarı (₺)', exact=True).evaluate('(input) => input.validity.valid')
        dialog.get_by_label('Ödeme tutarı (₺)', exact=True).fill('500')
        dialog.get_by_label('Ödeme yöntemi', exact=True).select_option('Bank')
        dialog.get_by_label('Hesap', exact=True).select_option(flow_accounts['Bank'])
        dialog.get_by_label('Ödeme tarihi', exact=True).fill('2026-10-19')
        dialog.get_by_label('Açıklama / referans (isteğe bağlı)', exact=True).fill('Tedarikçiye havale')
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'tedarikci-odemesi-telefon.png'), full_page=True)
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        dialog.get_by_role('button', name='Ödemeyi kaydet', exact=True).click()
        expect(dialog.get_by_role('heading', name='MG-2026-000001', exact=True)).to_be_visible()
        expect(dialog.locator('.details-list > div').filter(has=owner.locator('dt', has_text='Tedarikçiye kalan borç'))).to_contain_text('700,00')
        expect(dialog.locator('.supplier-payment-history article')).to_have_count(1)
        owner.screenshot(path=str(ARTIFACTS / 'tedarikci-odemesi-detay-masaustu.png'), full_page=True)
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        nav(owner, 'Cariler')
        owner.get_by_role('button', name='Deniz İletişim ayrıntıları').click()
        expect(dialog.locator('.details-list > div').filter(has=owner.locator('dt', has_text='Tedarikçi bakiyesi (alış ve devir)'))).to_contain_text('700,00')
        expect(dialog.locator('.details-list > div').filter(has=owner.locator('dt', has_text='Müşteri bakiyesi (satış ve devir)'))).to_contain_text('0,00')
        dialog.get_by_role('button', name='Cari ekstre', exact=True).click()
        expect(dialog.locator('.statement-table tbody tr')).to_have_count(9)
        expect(dialog.locator('.statement-table tbody tr').filter(has_text='Tedarikçi ödemesi')).to_have_count(1)
        expect(dialog.locator('.statement-table tbody tr').filter(has_text='Tedarikçi ödemesi')).to_contain_text('Mal girişi: MG-2026-000001')
        expect(dialog.locator('.statement-totals > div').nth(3)).to_contain_text(re.compile(r'-.*700,00'))
        dialog.get_by_role('button', name='Kapat', exact=True).click()
        nav(owner, 'Mal girişleri')
        owner.get_by_role('button', name='MG-2026-000001 ayrıntıları').click()
        dialog.get_by_role('button', name='Ödeme yap', exact=True).click()
        expect(dialog.get_by_label('Ödeme tutarı (₺)', exact=True)).to_have_value('700')
        dialog.get_by_label('Ödeme yöntemi', exact=True).select_option('Card')
        dialog.get_by_label('Hesap', exact=True).select_option(flow_accounts['Bank'])
        owner.route('**/payments', uncertain_response, times=1)
        dialog.get_by_role('button', name='Ödemeyi kaydet', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
        owner.reload()
        expect(owner.get_by_text('MG-2026-000001', exact=True)).to_be_visible()
        owner.get_by_role('button', name='MG-2026-000001 ayrıntıları').click()
        dialog.get_by_role('button', name='Tedarikçi ödemesi sonucunu kontrol et', exact=True).click()
        owner.route('**/payments', lambda route: route.fulfill(status=400, content_type='application/json', body='{"title":"Bad Request"}'), times=1)
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
        dialog.get_by_role('button', name='Kapat', exact=True).click()
        owner.reload()
        expect(owner.get_by_text('MG-2026-000001', exact=True)).to_be_visible()
        owner.get_by_role('button', name='MG-2026-000001 ayrıntıları').click()
        dialog.get_by_role('button', name='Tedarikçi ödemesi sonucunu kontrol et', exact=True).click()
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
        expect(dialog.get_by_role('heading', name='MG-2026-000001', exact=True)).to_be_visible()
        expect(dialog.get_by_role('button', name='Ödeme yap', exact=True)).to_have_count(0)
        expect(dialog.locator('.supplier-payment-history article')).to_have_count(2)
        expect(dialog.locator('.details-list > div').filter(has=owner.locator('dt', has_text='Tedarikçiye kalan borç'))).to_contain_text('0,00')
        expect(dialog.locator('.details-list > div').filter(has=owner.locator('dt', has_text='Tedarikçiye ödenen'))).to_contain_text('1.200,00')
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        nav(owner, 'Cariler')
        owner.get_by_role('button', name='Deniz İletişim ayrıntıları').click()
        expect(dialog.locator('.details-list > div').filter(has=owner.locator('dt', has_text='Tedarikçi bakiyesi (alış ve devir)'))).to_contain_text('0,00')
        dialog.get_by_role('button', name='Cari ekstre', exact=True).click()
        expect(dialog.locator('.statement-table tbody tr')).to_have_count(10)
        expect(dialog.locator('.statement-table tbody tr').filter(has_text='Tedarikçi ödemesi')).to_have_count(2)
        expect(dialog.locator('.statement-totals > div').nth(3)).to_contain_text('0,00')
        dialog.get_by_role('button', name='Kapat', exact=True).click()
        nav(owner, 'Ürünler')
        expect(owner.get_by_text('Stok: 10 Adet', exact=True)).to_be_visible()
        owner.get_by_role('button', name='iPhone 15 Silikon Kılıf ayrıntıları').click()
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        dialog.get_by_role('button', name='Stok sayımı', exact=True).click()
        expect(dialog.get_by_role('heading', name='Stok sayımı', exact=True)).to_be_visible()
        dialog.get_by_label('Sayılan miktar', exact=True).fill('-1')
        dialog.get_by_label('Sayım / düzeltme nedeni', exact=True).fill('Kırık ürün')
        dialog.get_by_role('button', name='Sayımı kaydet', exact=True).click()
        assert not dialog.get_by_label('Sayılan miktar', exact=True).evaluate('(input) => input.validity.valid')
        dialog.get_by_label('Sayılan miktar', exact=True).fill('8')
        expect(dialog.locator('#count-preview')).to_contain_text('2 Adet eksik')
        expect(dialog.get_by_label('KDV hariç birim maliyet (₺)', exact=True)).to_have_count(0)
        no_overflow(owner)
        assert dialog.evaluate('(el) => el.scrollWidth <= el.clientWidth')
        owner.screenshot(path=str(ARTIFACTS / 'stok-sayimi-telefon.png'), full_page=True)
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        dialog.get_by_role('button', name='Sayımı kaydet', exact=True).click()
        expect(dialog.get_by_role('heading', name='Stok hareketleri', exact=True)).to_be_visible()
        expect(dialog.locator('.stock-totals > div').nth(3)).to_contain_text('8 Adet')
        expect(dialog.locator('.stock-table tbody tr').filter(has_text='Stok sayımı')).to_have_count(1)
        expect(dialog.locator('.stock-table tbody tr').filter(has_text='Stok sayımı')).to_contain_text('Kaydeden: Deniz Yılmaz')
        dialog.get_by_role('button', name='Stok sayımı', exact=True).click()
        dialog.get_by_label('Sayılan miktar', exact=True).fill('11')
        dialog.get_by_label('Sayım / düzeltme nedeni', exact=True).fill('Fazla ürün bulundu')
        expect(dialog.locator('#count-preview')).to_contain_text('3 Adet fazla')
        owner.route('**/stock-counts', uncertain_response, times=1)
        dialog.get_by_role('button', name='Sayımı kaydet', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
        owner.reload()
        expect(owner.get_by_text('Stok: 11 Adet', exact=True)).to_be_visible()
        owner.get_by_role('button', name='iPhone 15 Silikon Kılıf ayrıntıları').click()
        dialog.get_by_role('button', name='Stok sayımı', exact=True).click()
        expect(dialog.get_by_role('heading', name='Stok sayımı sonucunu kontrol et', exact=True)).to_be_visible()
        owner.route('**/stock-counts', lambda route: route.fulfill(status=400, content_type='application/json', body='{"title":"Bad Request"}'), times=1)
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
        expect(dialog.get_by_role('heading', name='Stok hareketleri', exact=True)).to_be_visible()
        expect(dialog.locator('.stock-table tbody tr').filter(has_text='Stok sayımı')).to_have_count(2)
        expect(dialog.locator('.stock-totals > div').nth(3)).to_contain_text('11 Adet')
        dialog.get_by_role('button', name='Stok sayımı', exact=True).click()
        dialog.get_by_label('Sayılan miktar', exact=True).fill('9')
        dialog.get_by_label('Sayım / düzeltme nedeni', exact=True).fill('Eski sayım ekranı')
        # Another posting while the count form is open invalidates its quantity AND revision.
        tenant_id = owner.request.get(BASE + '/api/v1/tenants').json()[0]['tenantId']
        product_id = next(x['id'] for x in owner.request.get(BASE + f'/api/v1/tenants/{tenant_id}/products?limit=100').json() if x['sku'] == 'KILIF-001')
        count_path = BASE + f'/api/v1/tenants/{tenant_id}/products/{product_id}/stock-counts'
        snapshot = owner.request.get(count_path + '/state').json()
        csrf = owner.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']
        concurrent = owner.request.post(count_path, headers={'X-CSRF-TOKEN': csrf, 'Idempotency-Key': str(uuid.uuid4())}, data={
            'expectedQuantity': snapshot['systemQuantity'], 'expectedRevision': snapshot['expectedRevision'],
            'countedQuantity': 10, 'operationDate': '2026-10-19', 'reason': 'Başka oturumdaki sayım'})
        assert concurrent.status == 201
        dialog.get_by_role('button', name='Sayımı kaydet', exact=True).click()
        expect(dialog.get_by_role('heading', name='Stok sayımı', exact=True)).to_be_visible()
        expect(dialog.get_by_label('Sayılan miktar', exact=True)).to_have_value('10')
        expect(dialog.get_by_label('Sayım / düzeltme nedeni', exact=True)).to_have_value('')
        dialog.get_by_label('Sayılan miktar', exact=True).fill('0')
        dialog.get_by_label('Sayım / düzeltme nedeni', exact=True).fill('Hasarlı stok ayrıldı')
        dialog.get_by_role('button', name='Sayımı kaydet', exact=True).click()
        expect(dialog.get_by_role('heading', name='Stok hareketleri', exact=True)).to_be_visible()
        expect(dialog.locator('.stock-totals > div').nth(3)).to_contain_text('0 Adet')
        dialog.get_by_role('button', name='Stok sayımı', exact=True).click()
        dialog.get_by_label('Sayılan miktar', exact=True).fill('10')
        dialog.get_by_label('Sayım / düzeltme nedeni', exact=True).fill('Yeni sayımda bulundu')
        dialog.get_by_role('button', name='Sayımı kaydet', exact=True).click()
        assert not dialog.get_by_label('KDV hariç birim maliyet (₺)', exact=True).evaluate('(input) => input.validity.valid')
        dialog.get_by_label('KDV hariç birim maliyet (₺)', exact=True).fill('100')
        dialog.get_by_role('button', name='Sayımı kaydet', exact=True).click()
        expect(dialog.get_by_role('heading', name='Stok hareketleri', exact=True)).to_be_visible()
        expect(dialog.locator('.stock-table tbody tr').filter(has_text='Stok sayımı')).to_have_count(5)
        expect(dialog.locator('.stock-totals > div').nth(3)).to_contain_text('10 Adet')
        owner.screenshot(path=str(ARTIFACTS / 'stok-sayimi-gecmis-masaustu.png'), full_page=True)
        dialog.get_by_role('button', name='Kapat', exact=True).click()
        expect(owner.get_by_text('Stok: 10 Adet', exact=True)).to_be_visible()
        owner.get_by_role('button', name='iPhone 15 Silikon Kılıf ayrıntıları').click()
        dialog.get_by_role('button', name='Kritik stok seviyesi', exact=True).click()
        dialog.get_by_label('Minimum stok seviyesi', exact=True).fill('-1')
        dialog.get_by_role('button', name='Seviyeyi kaydet', exact=True).click()
        assert not dialog.get_by_label('Minimum stok seviyesi', exact=True).evaluate('(input) => input.validity.valid')
        dialog.get_by_label('Minimum stok seviyesi', exact=True).fill('12')
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'kritik-stok-seviyesi-telefon.png'), full_page=True)
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        dialog.get_by_role('button', name='Seviyeyi kaydet', exact=True).click()
        expect(dialog.get_by_role('heading', name='iPhone 15 Silikon Kılıf', exact=True)).to_be_visible()
        expect(dialog).to_contain_text('Stok azalıyor')
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        expect(owner.locator('tr').filter(has_text='KILIF-001').locator('.stock-low')).to_have_text('Stok azalıyor')
        owner.get_by_role('button', name='Azalan stoklar', exact=True).click()
        expect(dialog.get_by_role('heading', name='Stok uyarıları', exact=True)).to_be_visible()
        expect(dialog.locator('.stock-alert-table tbody tr')).to_have_count(1)
        expect(dialog.locator('.stock-alert-table tbody tr')).to_contain_text('10 / 12')
        owner.screenshot(path=str(ARTIFACTS / 'stok-uyarilari-masaustu.png'), full_page=True)
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'stok-uyarilari-telefon.png'), full_page=True)
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        dialog.get_by_role('button', name='KILIF-001 stok ayrıntıları', exact=True).click()
        dialog.get_by_role('button', name='Kritik stok seviyesi', exact=True).click()
        dialog.get_by_label('Minimum stok seviyesi', exact=True).fill('10')
        dialog.get_by_role('button', name='Seviyeyi kaydet', exact=True).click()
        expect(dialog).to_contain_text('Stok yeterli')
        dialog.get_by_role('button', name='Kritik stok seviyesi', exact=True).click()
        dialog.get_by_label('Minimum stok seviyesi', exact=True).fill('9')
        # Another session changes the product configuration while this form is open.
        current = owner.request.get(BASE + f'/api/v1/tenants/{tenant_id}/products/{product_id}').json()
        csrf = owner.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']
        changed = owner.request.put(BASE + f'/api/v1/tenants/{tenant_id}/products/{product_id}/stock-threshold',
                                   headers={'X-CSRF-TOKEN': csrf}, data={'minimumStockQuantity': 15, 'version': current['version']})
        assert changed.status == 200
        dialog.get_by_role('button', name='Seviyeyi kaydet', exact=True).click()
        expect(dialog.get_by_role('heading', name='Kritik stok seviyesi', exact=True)).to_be_visible()
        expect(dialog.get_by_label('Minimum stok seviyesi', exact=True)).to_have_value('15')
        dialog.get_by_label('Minimum stok seviyesi', exact=True).fill('')
        dialog.get_by_role('button', name='Seviyeyi kaydet', exact=True).click()
        expect(dialog).to_contain_text('Tanımlanmadı')
        expect(dialog).to_contain_text('Stok yeterli')
        dialog.get_by_role('button', name='Kritik stok seviyesi', exact=True).click()
        dialog.get_by_label('Minimum stok seviyesi', exact=True).fill('12')
        dialog.get_by_role('button', name='Seviyeyi kaydet', exact=True).click()
        expect(dialog).to_contain_text('Stok azalıyor')
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        owner.get_by_role('button', name='Stoğu tükenenler', exact=True).click()
        expect(dialog.locator('.stock-alert-table tbody tr')).to_have_count(1)
        expect(dialog.locator('.stock-alert-table tbody tr')).to_contain_text('KABLO-001')
        dialog.get_by_label('Stok durumu', exact=True).select_option('All')
        dialog.get_by_role('button', name='Göster', exact=True).click()
        expect(dialog.locator('.stock-alert-table tbody tr')).to_have_count(2)
        dialog.get_by_role('button', name='Kapat', exact=True).click()
        nav(owner, 'Genel bakış')
        expect(owner.locator('.stock-alert-summary button').first).to_contain_text('1 ürün azalıyor')
        expect(owner.locator('.stock-alert-summary button').nth(1)).to_contain_text('1 ürün tükendi')
        owner.screenshot(path=str(ARTIFACTS / 'azalan-stoklar-genel-bakis.png'), full_page=True)
        owner.get_by_role('button', name='Satış raporu', exact=True).click()
        expect(dialog.get_by_role('heading', name='Satış ve brüt kâr raporu', exact=True)).to_be_visible()
        dialog.get_by_role('button', name='Tüm tarihler', exact=True).click()
        expect(dialog.locator('.sales-report-table tbody tr')).to_have_count(1)
        expect(dialog.locator('.report-totals > div').filter(has=owner.locator('span', has_text='Net satış')).first).to_contain_text('0,00')
        owner.screenshot(path=str(ARTIFACTS / 'satis-brut-kar-masaustu.png'), full_page=True)
        dialog.get_by_label('Başlangıç tarihi', exact=True).fill('2026-10-18')
        dialog.get_by_label('Bitiş tarihi', exact=True).fill('2026-10-18')
        dialog.get_by_role('button', name='Göster', exact=True).click()
        expect(dialog.locator('.report-totals > div').filter(has=owner.locator('span', has_text='Satış (KDV hariç)')).first).to_contain_text('200,00')
        expect(dialog.locator('.report-totals > div').filter(has=owner.locator('span', has_text='Brüt kâr')).first).to_contain_text('0,00')
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'satis-brut-kar-telefon.png'), full_page=True)
        dialog.get_by_label('Başlangıç tarihi', exact=True).fill('2026-10-19')
        dialog.get_by_label('Bitiş tarihi', exact=True).fill('2026-10-19')
        dialog.get_by_role('button', name='Göster', exact=True).click()
        expect(dialog.locator('.report-totals > div').filter(has=owner.locator('span', has_text='Net satış')).first).to_contain_text(re.compile(r'-₺?200,00'))
        dialog.get_by_label('Başlangıç tarihi', exact=True).fill('2026-10-20')
        dialog.get_by_label('Bitiş tarihi', exact=True).fill('2026-10-20')
        dialog.get_by_role('button', name='Göster', exact=True).click()
        expect(dialog.get_by_text('Bu tarih aralığında satış veya iade yok.', exact=True)).to_be_visible()
        dialog.get_by_role('button', name='Kapat', exact=True).click()
        owner.set_viewport_size({'width': 1440, 'height': 1000})

        nav(owner, 'Cariler')
        owner.get_by_role('button', name='Deniz İletişim ayrıntıları').click()
        expect(dialog.locator('.details-list > div').filter(has=owner.locator('dt', has_text='Tedarikçi bakiyesi (alış ve devir)'))).to_contain_text('0,00')
        dialog.get_by_role('button', name='Cari ekstre', exact=True).click()
        expect(dialog.locator('.statement-table tbody tr')).to_have_count(10)
        dialog.get_by_role('button', name='Kapat', exact=True).click()
        nav(owner, 'Genel bakış')
        expect(owner.locator('.stat-card strong').first).to_have_text('3')
        expect(owner.locator('.toast')).to_have_count(0, timeout=10000)
        owner.screenshot(path=str(ARTIFACTS / 'genel-bakis-masaustu.png'), full_page=True)
        no_overflow(owner)
        owner.set_viewport_size({'width': 390, 'height': 844})
        nav(owner, 'Ürünler', mobile=True)
        owner.get_by_role('button', name='Ürün ekle', exact=True).click()
        expect(owner.get_by_role('dialog').get_by_label('Ürün adı', exact=True)).to_be_focused()
        owner.screenshot(path=str(ARTIFACTS / 'urun-ekle-telefon.png'), full_page=True)
        no_overflow(owner)
        owner.keyboard.press('Escape')
        expect(owner.get_by_role('dialog')).not_to_be_visible()
        nav(owner, 'Genel bakış', mobile=True)
        owner.set_viewport_size({'width': 1440, 'height': 1000})

        nav(owner, 'Kasa ve banka')
        expect(owner.locator('#accounts-region tbody tr')).to_have_count(3)
        flow_cash = owner.request.get(BASE + f'/api/v1/tenants/{tenant_id}/financial-accounts/{flow_accounts["Cash"]}').json()
        assert flow_cash['account']['balance'] == 100
        assert flow_cash['totalCount'] == 2
        flow_bank = owner.request.get(BASE + f'/api/v1/tenants/{tenant_id}/financial-accounts/{flow_accounts["Bank"]}').json()
        assert flow_bank['account']['balance'] == 8700
        assert len([m for m in flow_bank['movements'] if m['source'] == 'SupplierPayment']) == 2
        assert owner.request.get(BASE + f'/api/v1/tenants/{tenant_id}/financial-accounts/{flow_accounts["Pos"]}').json()['account']['balance'] == 0
        owner.get_by_role('button', name='Hesap ekle', exact=True).click()
        dialog.get_by_label('Hesap kodu', exact=True).fill('KASA-01')
        dialog.get_by_label('Hesap adı', exact=True).fill('Mağaza kasası')
        dialog.get_by_label('Açılış bakiyesi (₺)', exact=True).fill('-1')
        dialog.get_by_role('button', name='Hesabı kaydet', exact=True).click()
        assert not dialog.get_by_label('Açılış bakiyesi (₺)', exact=True).evaluate('(input) => input.validity.valid')
        dialog.get_by_label('Açılış bakiyesi (₺)', exact=True).fill('1250,50')
        dialog.get_by_label('Açılış açıklaması', exact=True).fill('Önceki dönemden devir')
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'hesap-acilisi-telefon.png'), full_page=True)
        dialog.get_by_role('button', name='Hesabı kaydet', exact=True).click()
        expect(owner.locator('#accounts-region tbody tr')).to_have_count(4)
        owner.get_by_role('button', name='KASA-01 hesap ayrıntıları', exact=True).click()
        expect(dialog.get_by_role('heading', name='Mağaza kasası', exact=True)).to_be_visible()
        expect(dialog).to_contain_text('1.250,50')
        expect(dialog).to_contain_text('Deniz Yılmaz')
        expect(dialog).to_contain_text('Önceki dönemden devir')
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'hesap-ayrintisi-telefon.png'), full_page=True)
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        owner.get_by_role('button', name='Hesap ekle', exact=True).click()
        dialog.get_by_label('Hesap kodu', exact=True).fill('KASA-01')
        dialog.get_by_label('Hesap adı', exact=True).fill('Banka hesabı')
        dialog.get_by_label('Hesap türü', exact=True).select_option('Bank')
        dialog.get_by_label('Açılış bakiyesi (₺)', exact=True).fill('-250,25')
        dialog.get_by_role('button', name='Hesabı kaydet', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('hesap kodu zaten kullanılıyor')
        expect(dialog.get_by_label('Hesap kodu', exact=True)).to_be_enabled()
        dialog.get_by_label('Hesap kodu', exact=True).fill('BANKA-01')
        owner.route('**/financial-accounts', uncertain_response, times=1)
        dialog.get_by_role('button', name='Hesabı kaydet', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
        owner.reload()
        expect(owner.locator('#accounts-region tbody tr')).to_have_count(5)
        owner.get_by_role('button', name='Hesap ekle', exact=True).click()
        expect(dialog.get_by_role('heading', name='Hesap açılışı sonucunu kontrol et', exact=True)).to_be_visible()
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
        expect(owner.locator('#accounts-region tbody tr')).to_have_count(5)
        owner.get_by_role('button', name='Hesap ekle', exact=True).click()
        dialog.get_by_label('Hesap kodu', exact=True).fill('POS-01')
        dialog.get_by_label('Hesap adı', exact=True).fill('Mağaza POS')
        dialog.get_by_label('Hesap türü', exact=True).select_option('Pos')
        dialog.get_by_role('button', name='Hesabı kaydet', exact=True).click()
        expect(owner.locator('#accounts-region tbody tr')).to_have_count(6)
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'kasa-banka-masaustu.png'), full_page=True)
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'kasa-banka-telefon.png'), full_page=True, animations='disabled')
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        nav(owner, 'Genel bakış')

        nav(owner, 'Kasa ve banka')
        accounts_path = BASE + f'/api/v1/tenants/{tenant_id}/financial-accounts'
        account_cards = owner.request.get(accounts_path).json()['entries']
        cash_id = next(x['id'] for x in account_cards if x['code'] == 'KASA-01')
        bank_id = next(x['id'] for x in account_cards if x['code'] == 'BANKA-01')
        pos_id = next(x['id'] for x in account_cards if x['code'] == 'POS-01')
        total_before = sum(x['balance'] for x in account_cards)
        owner.get_by_role('button', name='Transfer yap', exact=True).click()
        dialog.get_by_label('Kaynak hesap', exact=True).select_option(cash_id)
        expect(dialog.get_by_label('Hedef hesap', exact=True).locator(f'option[value="{cash_id}"]')).to_be_disabled()
        dialog.get_by_label('Hedef hesap', exact=True).select_option(bank_id)
        dialog.get_by_label('Transfer tutarı (₺)', exact=True).fill('1250,51')
        dialog.get_by_role('button', name='Transferi kaydet', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('bakiyesi yetersiz')
        expect(dialog.get_by_label('Kaynak hesap', exact=True)).to_be_enabled()
        dialog.get_by_label('Transfer tutarı (₺)', exact=True).fill('1250,50')
        dialog.get_by_label('Transfer açıklaması', exact=True).fill('Kasadan bankaya yatırılan')
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'hesap-transferi-telefon.png'), full_page=True, animations='disabled')
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        owner.route('**/account-transfers', uncertain_response, times=1)
        dialog.get_by_role('button', name='Transferi kaydet', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
        owner.reload()
        expect(owner.get_by_role('heading', name='Kasa ve banka', exact=True)).to_be_visible()
        owner.get_by_role('button', name='Transfer yap', exact=True).click()
        expect(dialog.get_by_role('heading', name='Transfer sonucunu kontrol et', exact=True)).to_be_visible()
        expect(dialog).to_contain_text('KASA-01 → BANKA-01')
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
        expect(dialog.get_by_role('heading', name='HF-2026-000001', exact=True)).to_be_visible()
        expect(dialog).to_contain_text('Kasadan bankaya yatırılan')
        expect(dialog).to_contain_text('Deniz Yılmaz')
        owner.screenshot(path=str(ARTIFACTS / 'hesap-transferi-detay-masaustu.png'), full_page=True)
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        source_state = owner.request.get(accounts_path + '/' + cash_id).json()
        target_state = owner.request.get(accounts_path + '/' + bank_id).json()
        assert source_state['account']['balance'] == 0
        assert target_state['account']['balance'] == 1000.25
        assert source_state['totalCount'] == 2 and target_state['totalCount'] == 2
        transfer_id = next(x['transferId'] for x in source_state['movements'] if x['source'] == 'TransferOut')
        assert next(x['transferId'] for x in target_state['movements'] if x['source'] == 'TransferIn') == transfer_id
        owner.get_by_role('button', name='KASA-01 hesap ayrıntıları', exact=True).click()
        expect(dialog).to_contain_text('Transfer çıkışı')
        dialog.get_by_role('button', name='Transfer detayı', exact=True).click()
        expect(dialog.get_by_role('heading', name='HF-2026-000001', exact=True)).to_be_visible()
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        for source_id, target_id, amount, number in [(bank_id, cash_id, '100', 2), (flow_accounts['Bank'], pos_id, '200', 3), (pos_id, flow_accounts['Bank'], '200', 4)]:
            owner.get_by_role('button', name='Transfer yap', exact=True).click()
            dialog.get_by_label('Kaynak hesap', exact=True).select_option(source_id)
            dialog.get_by_label('Hedef hesap', exact=True).select_option(target_id)
            dialog.get_by_label('Transfer tutarı (₺)', exact=True).fill(amount)
            dialog.get_by_role('button', name='Transferi kaydet', exact=True).click()
            expect(dialog.get_by_role('heading', name=f'HF-2026-{number:06}', exact=True)).to_be_visible()
            dialog.get_by_role('button', name='Tamam', exact=True).click()
        assert sum(x['balance'] for x in owner.request.get(accounts_path).json()['entries']) == total_before
        assert owner.request.get(accounts_path + '/' + cash_id).json()['account']['balance'] == 100
        assert owner.request.get(accounts_path + '/' + pos_id).json()['account']['balance'] == 0
        # Fund POS, then settle it to the bank with a separately recorded commission expense.
        owner.get_by_role('button', name='Transfer yap', exact=True).click()
        dialog.get_by_label('Kaynak hesap', exact=True).select_option(flow_accounts['Bank'])
        dialog.get_by_label('Hedef hesap', exact=True).select_option(pos_id)
        dialog.get_by_label('Transfer tutarı (₺)', exact=True).fill('1000')
        expect(dialog.get_by_label('Komisyon tutarı (₺)', exact=True)).not_to_be_visible()
        dialog.get_by_role('button', name='Transferi kaydet', exact=True).click()
        expect(dialog.get_by_role('heading', name='HF-2026-000005', exact=True)).to_be_visible()
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        bank_before_commission = owner.request.get(accounts_path + '/' + bank_id).json()['account']['balance']
        owner.get_by_role('button', name='Transfer yap', exact=True).click()
        dialog.get_by_label('Kaynak hesap', exact=True).select_option(pos_id)
        dialog.get_by_label('Hedef hesap', exact=True).select_option(bank_id)
        expect(dialog.get_by_label('Komisyon tutarı (₺)', exact=True)).to_be_visible()
        dialog.get_by_label('Transfer tutarı (₺)', exact=True).fill('1000')
        dialog.get_by_label('Komisyon tutarı (₺)', exact=True).fill('20')
        dialog.get_by_label('Hedef hesap', exact=True).select_option(cash_id)
        expect(dialog.get_by_label('Komisyon tutarı (₺)', exact=True)).not_to_be_visible()
        dialog.get_by_label('Hedef hesap', exact=True).select_option(bank_id)
        expect(dialog.get_by_label('Komisyon tutarı (₺)', exact=True)).to_have_value('0')
        dialog.get_by_label('Komisyon tutarı (₺)', exact=True).fill('1000')
        dialog.get_by_role('button', name='Transferi kaydet', exact=True).click()
        assert not dialog.get_by_label('Komisyon tutarı (₺)', exact=True).evaluate('(input) => input.validity.valid')
        dialog.get_by_label('Komisyon tutarı (₺)', exact=True).fill('20')
        expect(dialog.locator('#transfer-preview')).to_contain_text('980,00')
        dialog.get_by_label('Transfer açıklaması', exact=True).fill('POS gün sonu aktarımı')
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'pos-komisyon-transferi-telefon.png'), full_page=True, animations='disabled')
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        owner.route('**/account-transfers', uncertain_response, times=1)
        dialog.get_by_role('button', name='Transferi kaydet', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
        owner.reload()
        expect(owner.get_by_role('heading', name='Kasa ve banka', exact=True)).to_be_visible()
        owner.get_by_role('button', name='Transfer yap', exact=True).click()
        expect(dialog).to_contain_text('Komisyon:')
        expect(dialog).to_contain_text('20,00')
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
        expect(dialog.get_by_role('heading', name='HF-2026-000006', exact=True)).to_be_visible()
        expect(dialog.locator('.details-list > div').filter(has=owner.locator('dt', has_text='Komisyon gideri'))).to_contain_text('20,00')
        expect(dialog.locator('.details-list > div').filter(has=owner.locator('dt', has_text='Hedef hesaba giren'))).to_contain_text('980,00')
        owner.screenshot(path=str(ARTIFACTS / 'pos-komisyon-detay-masaustu.png'), full_page=True)
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        assert owner.request.get(accounts_path + '/' + pos_id).json()['account']['balance'] == 0
        assert owner.request.get(accounts_path + '/' + bank_id).json()['account']['balance'] == bank_before_commission + 980
        assert sum(x['balance'] for x in owner.request.get(accounts_path).json()['entries']) == total_before - 20
        expenses_path = BASE + f'/api/v1/tenants/{tenant_id}/pos-commission-expenses'
        expenses = owner.request.get(expenses_path).json()
        assert expenses['totalCount'] == 1 and expenses['totalAmount'] == 20
        assert expenses['entries'][0]['transferAmount'] == 1000 and expenses['entries'][0]['netAmount'] == 980
        report = owner.request.get(BASE + f'/api/v1/tenants/{tenant_id}/reports/sales').json()
        assert report['totals']['grossProfit'] == 0
        owner.get_by_role('button', name='POS komisyonları', exact=True).click()
        expect(dialog.get_by_role('heading', name='POS komisyon giderleri', exact=True)).to_be_visible()
        expect(dialog.locator('.commission-table tbody tr')).to_have_count(1)
        expect(dialog.locator('.report-totals')).to_contain_text('20,00')
        owner.screenshot(path=str(ARTIFACTS / 'pos-komisyon-giderleri-masaustu.png'), full_page=True)
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'pos-komisyon-giderleri-telefon.png'), full_page=True, animations='disabled')
        dialog.get_by_label('Başlangıç tarihi', exact=True).fill('2026-10-20')
        dialog.get_by_label('Bitiş tarihi', exact=True).fill('2026-10-20')
        dialog.get_by_role('button', name='Göster', exact=True).click()
        expect(dialog.get_by_text('Bu tarih aralığında POS komisyon gideri yok.', exact=True)).to_be_visible()
        dialog.get_by_role('button', name='Tüm tarihler', exact=True).click()
        expect(dialog.locator('.commission-table tbody tr')).to_have_count(1)
        dialog.get_by_role('button', name='Transfer detayı', exact=True).click()
        expect(dialog.get_by_role('heading', name='HF-2026-000006', exact=True)).to_be_visible()
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        nav(owner, 'Genel bakış')

        owner.clock.set_fixed_time('2026-10-20T12:00:00Z')
        nav(owner, 'Giderler')
        owner.get_by_role('button', name='Tüm kayıtlar', exact=True).click()
        expect(owner.get_by_text('Bu filtrelerde işletme gideri bulunamadı.', exact=True)).to_be_visible()
        cash_before_expense = owner.request.get(accounts_path + '/' + cash_id).json()['account']['balance']
        bank_before_expense = owner.request.get(accounts_path + '/' + bank_id).json()['account']['balance']
        owner.get_by_role('button', name='Gider ekle', exact=True).click()
        expect(dialog.get_by_label('Ödenen hesap', exact=True).locator(f'option[value="{pos_id}"]')).to_have_count(0)
        dialog.get_by_label('Gider açıklaması', exact=True).fill('Ekim mağaza kirası')
        dialog.get_by_label('Ödenen hesap', exact=True).select_option(cash_id)
        dialog.get_by_label('Gider / ödeme tarihi', exact=True).fill('2026-10-20')
        dialog.get_by_label('Gider tutarı (₺)', exact=True).fill('101')
        dialog.get_by_role('button', name='Gideri kaydet', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('bakiyesini eksiye düşürüyor')
        expect(dialog.get_by_label('Ödenen hesap', exact=True)).to_be_enabled()
        dialog.get_by_label('Gider tutarı (₺)', exact=True).fill('50,25')
        dialog.get_by_label('Belge / referans (isteğe bağlı)', exact=True).fill('KIRA-001')
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'isletme-gideri-ekle-telefon.png'), full_page=True, animations='disabled')
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        owner.route('**/business-expenses', uncertain_response, times=1)
        dialog.get_by_role('button', name='Gideri kaydet', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
        owner.reload()
        expect(owner.get_by_role('heading', name='Giderler', exact=True)).to_be_visible()
        owner.get_by_role('button', name='Gider ekle', exact=True).click()
        expect(dialog.get_by_role('heading', name='Gider sonucunu kontrol et', exact=True)).to_be_visible()
        expect(dialog).to_contain_text('Ekim mağaza kirası')
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
        expect(dialog.get_by_role('heading', name='GD-2026-000001', exact=True)).to_be_visible()
        expect(dialog).to_contain_text('Deniz Yılmaz')
        expect(dialog).to_contain_text('KIRA-001')
        owner.screenshot(path=str(ARTIFACTS / 'isletme-gideri-detay-masaustu.png'), full_page=True)
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        expect(owner.locator('.expense-table tbody tr')).to_have_count(1)
        assert owner.request.get(accounts_path + '/' + cash_id).json()['account']['balance'] == cash_before_expense - 50.25
        owner.get_by_role('button', name='Gider ekle', exact=True).click()
        dialog.get_by_label('Gider kategorisi', exact=True).select_option('Electricity')
        dialog.get_by_label('Gider açıklaması', exact=True).fill('Elektrik faturası')
        dialog.get_by_label('Ödenen hesap', exact=True).select_option(bank_id)
        dialog.get_by_label('Gider tutarı (₺)', exact=True).fill('150')
        dialog.get_by_role('button', name='Gideri kaydet', exact=True).click()
        expect(dialog.get_by_role('heading', name='GD-2026-000002', exact=True)).to_be_visible()
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        expect(owner.locator('.expense-table tbody tr')).to_have_count(2)
        expect(owner.locator('.expense-totals')).to_contain_text('200,25')
        owner.get_by_label('Kategori', exact=True).select_option('Rent')
        owner.get_by_role('button', name='Göster', exact=True).click()
        expect(owner.locator('.expense-table tbody tr')).to_have_count(1)
        expect(owner.locator('.expense-totals')).to_contain_text('50,25')
        owner.get_by_label('Başlangıç tarihi', exact=True).fill('2026-10-21')
        owner.get_by_label('Bitiş tarihi', exact=True).fill('2026-10-21')
        owner.get_by_role('button', name='Göster', exact=True).click()
        expect(owner.get_by_text('Bu filtrelerde işletme gideri bulunamadı.', exact=True)).to_be_visible()
        owner.get_by_role('button', name='Tüm kayıtlar', exact=True).click()
        expect(owner.locator('.expense-table tbody tr')).to_have_count(2)
        owner.screenshot(path=str(ARTIFACTS / 'isletme-giderleri-masaustu.png'), full_page=True)
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'isletme-giderleri-telefon.png'), full_page=True, animations='disabled')
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        nav(owner, 'Kasa ve banka')
        owner.get_by_role('button', name='KASA-01 hesap ayrıntıları', exact=True).click()
        expect(dialog).to_contain_text('İşletme gideri')
        dialog.get_by_role('button', name='Gider detayı', exact=True).click()
        expect(dialog.get_by_role('heading', name='GD-2026-000001', exact=True)).to_be_visible()
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        nav(owner, 'Giderler')
        owner.get_by_role('button', name='Gider ekle', exact=True).click()
        dialog.get_by_label('Gider kategorisi', exact=True).select_option('Other')
        dialog.get_by_label('Gider açıklaması', exact=True).fill('<img src=x onerror=alert(1)>')
        dialog.get_by_label('Ödenen hesap', exact=True).select_option(bank_id)
        dialog.get_by_label('Gider tutarı (₺)', exact=True).fill('5')
        dialog.get_by_role('button', name='Gideri kaydet', exact=True).click()
        expect(dialog.get_by_role('heading', name='GD-2026-000003', exact=True)).to_be_visible()
        expect(dialog.get_by_text('<img src=x onerror=alert(1)>', exact=True)).to_be_visible()
        expect(dialog.locator('img')).to_have_count(0)
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        expense_rows = owner.request.get(BASE + f'/api/v1/tenants/{tenant_id}/business-expenses').json()
        assert expense_rows['totalCount'] == 3 and expense_rows['totalAmount'] == 205.25
        assert owner.request.get(accounts_path + '/' + bank_id).json()['account']['balance'] == bank_before_expense - 155
        assert owner.request.get(BASE + f'/api/v1/tenants/{tenant_id}/reports/sales').json()['totals']['grossProfit'] == 0
        assert owner.request.get(expenses_path).json()['totalAmount'] == 20
        # Profitability combines posted sales costs and dated expenses without counting cash flows twice.
        owner.get_by_role('button', name='Dönem özeti', exact=True).click()
        expect(dialog.get_by_role('heading', name='Dönemsel kârlılık özeti', exact=True)).to_be_visible()
        expect(dialog.locator('.period-result strong')).to_contain_text(re.compile(r'-.*225,25'))
        expect(dialog.locator('.profitability-categories tbody tr')).to_have_count(3)
        expect(dialog).to_contain_text('Vergi sonrası net kâr hesabı içermez.')
        expect(dialog).to_contain_text('3 işletme gideri · 1 POS komisyon kaydı')
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'donemsel-karlilik.png'), full_page=True)
        dialog.get_by_label('Başlangıç tarihi', exact=True).fill('2026-10-20')
        dialog.get_by_label('Bitiş tarihi', exact=True).fill('2026-10-20')
        dialog.get_by_role('button', name='Göster', exact=True).click()
        expect(dialog.locator('.period-result strong')).to_contain_text(re.compile(r'-.*205,25'))
        expect(dialog).to_contain_text('3 işletme gideri · 0 POS komisyon kaydı')
        dialog.get_by_label('Başlangıç tarihi', exact=True).fill('2026-10-21')
        dialog.get_by_role('button', name='Göster', exact=True).click()
        assert dialog.get_by_label('Bitiş tarihi', exact=True).evaluate('(e) => e.validity.customError')
        dialog.get_by_label('Bitiş tarihi', exact=True).fill('2026-10-21')
        dialog.get_by_role('button', name='Göster', exact=True).click()
        expect(dialog.locator('.period-result')).to_contain_text('Başa baş')
        expect(dialog).to_contain_text('Bu dönemde işletme gideri yok.')
        dialog.get_by_label('Başlangıç tarihi', exact=True).fill('2026-10-19')
        dialog.get_by_label('Bitiş tarihi', exact=True).fill('2026-10-19')
        dialog.get_by_role('button', name='Göster', exact=True).click()
        expect(dialog.locator('.period-result strong')).to_contain_text(re.compile(r'-.*20,00'))
        expect(dialog).to_contain_text('0 işletme gideri · 1 POS komisyon kaydı')
        dialog.get_by_role('button', name='Tüm tarihler', exact=True).click()
        expect(dialog.locator('.period-result strong')).to_contain_text(re.compile(r'-.*225,25'))
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'donemsel-karlilik-telefon.png'), full_page=True)
        dialog.get_by_role('button', name='Kapat', exact=True).click()
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        nav(owner, 'Genel bakış')
        owner.route('**/reports/profitability?*', lambda route: route.fulfill(status=503, json={'title': 'Geçici rapor hatası'}), times=1)
        owner.get_by_role('button', name='Dönem özeti', exact=True).click()
        expect(dialog.get_by_role('alert')).to_be_visible()
        dialog.get_by_role('button', name='Yeniden dene', exact=True).click()
        expect(dialog.locator('.period-result strong')).to_contain_text(re.compile(r'-.*225,25'))
        dialog.get_by_role('button', name='Kapat', exact=True).click()

        mobile = browser.new_context(viewport={'width': 390, 'height': 844}, is_mobile=True, has_touch=True, device_scale_factor=1,
                                     locale='tr-TR', timezone_id='Europe/Istanbul')
        employee = mobile.new_page()
        employee.on('pageerror', lambda error: errors.append(str(error)))
        employee.goto(BASE)
        expect(employee.get_by_role('heading', name='Yeniden merhaba.')).to_be_visible()
        employee.screenshot(path=str(ARTIFACTS / 'giris-telefon.png'), full_page=True)
        no_overflow(employee)
        signup(employee, 'Elif Demir', f'employee-{uuid.uuid4().hex}@example.test')
        employee.get_by_role('button', name='Hesabım', exact=True).click()
        code = employee.get_by_role('dialog').locator('code').inner_text()
        employee.get_by_role('dialog').get_by_role('button', name='Tamam', exact=True).click()
        nav(owner, 'Ekip')
        owner.get_by_role('button', name='Çalışan ekle').click()
        owner.get_by_role('dialog').get_by_label('Çalışanın kullanıcı kodu').fill(code)
        owner.get_by_role('dialog').get_by_role('button', name='Çalışanı ekle').click()
        expect(owner.get_by_role('dialog')).not_to_be_visible()
        expect(owner.get_by_role('cell', name=re.compile('Elif Demir'))).to_be_visible()
        employee.get_by_role('button', name='İşletmelerimi yenile').click()
        employee.locator('[data-action="choose-tenant"]').filter(has_text='Çınar İletişim').click()
        expect(employee.get_by_role('heading', name='Merhaba, Elif')).to_be_visible()
        expect(employee.get_by_role('button', name='Satış raporu', exact=True)).to_have_count(0)
        expect(employee.get_by_role('button', name='Dönem özeti', exact=True)).to_have_count(0)
        expect(employee.get_by_role('link', name='Yazdır / PDF olarak kaydet', exact=True)).to_have_count(0)
        assert employee.request.get(summary_url).status == 403
        nav(employee, 'Ürünler', mobile=True)
        expect(employee.get_by_text('iPhone 15 Silikon Kılıf', exact=True)).to_be_visible()
        expect(employee.get_by_role('button', name='Ürün ekle', exact=True)).to_have_count(0)
        expect(employee.get_by_role('button', name='CSV içe aktar', exact=True)).to_have_count(0)
        expect(employee.get_by_role('button', name='CSV dışa aktar', exact=True)).to_have_count(0)
        expect(employee.locator('[data-page="members"]')).to_have_count(0)
        expect(employee.locator('[data-page="receipts"]')).to_have_count(0)
        expect(employee.locator('[data-page="sales"]')).to_have_count(0)
        expect(employee.locator('[data-page="accounts"]')).to_have_count(0)
        expect(employee.locator('[data-page="expenses"]')).to_have_count(0)
        expect(employee.get_by_role('button', name='Transfer yap', exact=True)).to_have_count(0)
        expect(employee.get_by_role('button', name='POS komisyonları', exact=True)).to_have_count(0)
        expect(employee.get_by_text('Stok: 10 Adet', exact=True)).to_be_visible()
        employee.get_by_role('button', name='iPhone 15 Silikon Kılıf ayrıntıları').click()
        expect(employee.get_by_role('dialog').get_by_role('button', name='Stok hareketleri', exact=True)).to_have_count(0)
        expect(employee.get_by_role('dialog').get_by_role('button', name='Stok sayımı', exact=True)).to_have_count(0)
        expect(employee.get_by_role('dialog').get_by_role('button', name='Kritik stok seviyesi', exact=True)).to_have_count(0)
        expect(employee.get_by_role('dialog')).to_contain_text('Stok azalıyor')
        employee.get_by_role('dialog').get_by_role('button', name='Tamam', exact=True).click()
        no_overflow(employee)
        employee.screenshot(path=str(ARTIFACTS / 'urunler-telefon.png'), full_page=True)
        nav(employee, 'Cariler', mobile=True)
        employee.get_by_role('button', name='Deniz İletişim ayrıntıları').click()
        expect(employee.get_by_role('dialog').get_by_role('button', name='Cari ekstre', exact=True)).to_have_count(0)
        employee.get_by_role('dialog').get_by_role('button', name='Tamam', exact=True).click()
        owner.locator('[data-action="remove-member"]').click()
        owner.get_by_role('dialog').get_by_role('button', name='Erişimi kaldır', exact=True).click()
        expect(owner.get_by_role('dialog')).not_to_be_visible()
        employee.get_by_role('button', name='Verileri yenile').click()
        expect(employee.get_by_role('heading', name='İşine bir yer açalım.')).to_be_visible()
        expect(employee.get_by_text('iPhone 15 Silikon Kılıf', exact=True)).to_have_count(0)
        owner.get_by_role('button', name='Etkinleştir', exact=True).click()
        expect(owner.get_by_role('button', name='Erişimi kaldır', exact=True)).to_be_visible()

        owner.locator('.tenant-switch').click()
        owner.get_by_role('button', name='Yeni işletme oluştur').click()
        owner.get_by_role('dialog').get_by_label('İşletme adı', exact=True).fill('Yeni Mağaza')
        owner.get_by_role('dialog').get_by_role('button', name='İşletmeyi oluştur', exact=True).click()
        expect(owner.get_by_role('heading', name='İlk ürününle başlayalım.')).to_be_visible()
        expect(owner.get_by_text('iPhone 15 Silikon Kılıf', exact=True)).to_have_count(0)
        owner.locator('.tenant-switch').click()
        owner.locator('[data-action="choose-tenant"]').filter(has_text='Çınar İletişim').click()
        expect(owner.get_by_text('iPhone 15 Silikon Kılıf', exact=True)).to_be_visible()
        owner.reload()
        expect(owner.get_by_text('iPhone 15 Silikon Kılıf', exact=True)).to_be_visible()
        # Return paid purchases without silently registering a supplier cash refund.
        nav(owner, 'Mal girişleri')
        owner.get_by_role('button', name='MG-2026-000001 ayrıntıları', exact=True).click()
        dialog.get_by_role('button', name='Tedarikçiye iade', exact=True).click()
        expect(dialog.get_by_role('heading', name='Tedarikçiye ürün iadesi', exact=True)).to_be_visible()
        expect(dialog.locator('[data-purchase-return-line]')).to_have_count(2)
        dialog.locator('[data-purchase-return-line]').first.fill('2')
        dialog.get_by_label('İade nedeni', exact=True).fill('<img src=x onerror=alert(1)>')
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'alis-iadesi-telefon.png'), full_page=True)
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        owner.route('**/goods-receipts/*/returns', uncertain_response, times=1)
        dialog.get_by_role('button', name='Alış iadesini kaydet', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
        expect(dialog.get_by_label('İade nedeni', exact=True)).to_be_disabled()
        owner.reload()
        expect(owner.get_by_role('heading', name='Mal girişleri', exact=True)).to_be_visible()
        owner.get_by_role('button', name='Alış iadesi sonucunu kontrol et', exact=True).click()
        expect(dialog.get_by_role('heading', name='Alış iadesi sonucunu kontrol et', exact=True)).to_be_visible()
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
        expect(dialog.get_by_role('heading', name='MG-2026-000001', exact=True)).to_be_visible()
        expect(dialog).to_contain_text('AI-2026-000001')
        expect(dialog).to_contain_text('<img src=x onerror=alert(1)>')
        expect(dialog.locator('img')).to_have_count(0)
        supplier_receipt = owner.request.get(BASE + f'/api/v1/tenants/{tenant_id}/goods-receipts').json()[0]
        supplier_receipt_id = supplier_receipt['id']
        assert supplier_receipt['returnedAmount'] == 240 and supplier_receipt['remainingAmount'] == 0 and supplier_receipt['refundDueAmount'] == 240
        purchase_return_path = BASE + f'/api/v1/tenants/{tenant_id}/goods-receipts/{supplier_receipt_id}/returns'
        assert len(owner.request.get(purchase_return_path).json()['returns']) == 1
        products_after_return = owner.request.get(BASE + f'/api/v1/tenants/{tenant_id}/products').json()
        assert next(p for p in products_after_return if p['sku'] == 'KILIF-001')['stockQuantity'] == 8
        owner.screenshot(path=str(ARTIFACTS / 'alis-iadesi-detay-masaustu.png'), full_page=True)
        dialog.get_by_role('button', name='Tedarikçiye iade', exact=True).click()
        dialog.locator('[data-purchase-return-line]').first.fill('3')
        dialog.locator('[data-purchase-return-line]').last.fill('5')
        dialog.get_by_label('İade nedeni', exact=True).fill('Kalan ürünler')
        dialog.get_by_role('button', name='Alış iadesini kaydet', exact=True).click()
        expect(dialog.get_by_role('heading', name='MG-2026-000001', exact=True)).to_be_visible()
        expect(dialog).to_contain_text('AI-2026-000002')
        expect(dialog.get_by_role('button', name='Tedarikçiye iade', exact=True)).to_have_count(0)
        after_full_return = owner.request.get(BASE + f'/api/v1/tenants/{tenant_id}/goods-receipts/{supplier_receipt_id}').json()
        assert after_full_return['refundDueAmount'] == 1200 and after_full_return['adjustedTotalAmount'] == 0
        assert owner.request.get(accounts_path + '/' + bank_id).json()['account']['balance'] == bank_before_expense - 155
        returned_product = next(p for p in owner.request.get(BASE + f'/api/v1/tenants/{tenant_id}/products').json() if p['sku'] == 'KILIF-001')
        assert returned_product['stockQuantity'] == 0
        stock_history = owner.request.get(BASE + f'/api/v1/tenants/{tenant_id}/products/{returned_product["id"]}/stock-movements').json()
        assert len([e for e in stock_history['entries'] if e['type'] == 'PurchaseReturn']) == 3  # Two source lines in the final document.
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        nav(owner, 'Cariler')
        owner.get_by_role('button', name='Deniz İletişim ayrıntıları').click()
        dialog.get_by_role('button', name='Cari ekstre', exact=True).click()
        expect(dialog.locator('.statement-table')).to_contain_text('Alış iadesi')
        expect(dialog.locator('.statement-table')).to_contain_text('AI-2026-000002')
        expect(dialog.locator('.statement-table')).to_contain_text('MG-2026-000001')
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'alis-iadesi-cari-ekstre.png'), full_page=True)
        dialog.get_by_role('button', name='Kapat', exact=True).click()
        # Receive the supplier's money into cash/bank; safely retry a lost successful response.
        nav(owner, 'Mal girişleri')
        owner.get_by_role('button', name='MG-2026-000001 ayrıntıları', exact=True).click()
        dialog.get_by_role('button', name='Para iadesi al', exact=True).click()
        expect(dialog.get_by_role('heading', name='Tedarikçiden para iadesi al', exact=True)).to_be_visible()
        expect(dialog.get_by_label('İade yöntemi', exact=True).locator('option')).to_have_count(2)
        cash_before_supplier_refund = owner.request.get(accounts_path + '/' + cash_id).json()['account']['balance']
        bank_before_supplier_refund = owner.request.get(accounts_path + '/' + bank_id).json()['account']['balance']
        dialog.get_by_label('Hesap', exact=True).select_option(cash_id)
        dialog.get_by_label('Gelen tutar (₺)', exact=True).fill('1200,01')
        dialog.get_by_role('button', name='Gelen iadeyi kaydet', exact=True).click()
        assert dialog.get_by_label('Gelen tutar (₺)', exact=True).evaluate('(e) => e.validity.customError')
        dialog.get_by_label('Gelen tutar (₺)', exact=True).fill('100')
        dialog.get_by_label('Açıklama / referans (isteğe bağlı)', exact=True).fill('<img src=x onerror=alert(1)>')
        owner.set_viewport_size({'width': 390, 'height': 844})
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'tedarikciden-para-iadesi-telefon.png'), full_page=True)
        owner.set_viewport_size({'width': 1440, 'height': 1000})
        owner.route('**/goods-receipts/*/refunds', uncertain_response, times=1)
        dialog.get_by_role('button', name='Gelen iadeyi kaydet', exact=True).click()
        expect(dialog.get_by_role('alert')).to_contain_text('sonucu doğrulanmadı')
        expect(dialog.get_by_label('Gelen tutar (₺)', exact=True)).to_be_disabled()
        owner.reload()
        expect(owner.get_by_role('heading', name='Mal girişleri', exact=True)).to_be_visible()
        owner.get_by_role('button', name='Tedarikçiden para iadesi sonucunu kontrol et', exact=True).click()
        expect(dialog.get_by_role('heading', name='Tedarikçiden para iadesi sonucunu kontrol et', exact=True)).to_be_visible()
        dialog.get_by_role('button', name='Kaydı kontrol et / tekrar dene', exact=True).click()
        expect(dialog.get_by_role('heading', name='MG-2026-000001', exact=True)).to_be_visible()
        expect(dialog.locator('.supplier-refund-history')).to_contain_text('TI-2026-000001')
        expect(dialog.locator('.supplier-refund-history')).to_contain_text('Deniz Yılmaz')
        expect(dialog.locator('.supplier-refund-history')).to_contain_text('<img src=x onerror=alert(1)>')
        expect(dialog.locator('img')).to_have_count(0)
        assert owner.request.get(accounts_path + '/' + cash_id).json()['account']['balance'] == cash_before_supplier_refund + 100
        supplier_refund_path = BASE + f'/api/v1/tenants/{tenant_id}/goods-receipts/{supplier_receipt_id}/refunds'
        partial_supplier_refund = owner.request.get(supplier_refund_path).json()
        assert len(partial_supplier_refund['refunds']) == 1 and partial_supplier_refund['refundDueAmount'] == 1100
        owner.screenshot(path=str(ARTIFACTS / 'tedarikciden-para-iadesi-detay.png'), full_page=True)
        dialog.get_by_role('button', name='Para iadesi al', exact=True).click()
        dialog.get_by_label('İade yöntemi', exact=True).select_option('Bank')
        expect(dialog.get_by_label('Hesap', exact=True).locator(f'option[value="{cash_id}"]')).to_have_count(0)
        dialog.get_by_label('Hesap', exact=True).select_option(bank_id)
        expect(dialog.get_by_label('Gelen tutar (₺)', exact=True)).to_have_value('1100')
        dialog.get_by_label('Açıklama / referans (isteğe bağlı)', exact=True).fill('Kalan iade bankaya geldi')
        dialog.get_by_role('button', name='Gelen iadeyi kaydet', exact=True).click()
        expect(dialog.get_by_role('heading', name='MG-2026-000001', exact=True)).to_be_visible()
        expect(dialog.locator('.supplier-refund-history')).to_contain_text('TI-2026-000002')
        expect(dialog.get_by_role('button', name='Para iadesi al', exact=True)).to_have_count(0)
        full_supplier_refund = owner.request.get(supplier_refund_path).json()
        assert len(full_supplier_refund['refunds']) == 2 and full_supplier_refund['refundedAmount'] == 1200
        assert full_supplier_refund['refundDueAmount'] == full_supplier_refund['netPaidAmount'] == full_supplier_refund['remainingAmount'] == 0
        assert owner.request.get(accounts_path + '/' + bank_id).json()['account']['balance'] == bank_before_supplier_refund + 1100
        assert owner.request.get(BASE + f'/api/v1/tenants/{tenant_id}/reports/profitability').json()['periodResult'] == -225.25
        assert next(p for p in owner.request.get(BASE + f'/api/v1/tenants/{tenant_id}/products').json() if p['sku'] == 'KILIF-001')['stockQuantity'] == 0
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        nav(owner, 'Cariler')
        owner.get_by_role('button', name='Deniz İletişim ayrıntıları').click()
        dialog.get_by_role('button', name='Cari ekstre', exact=True).click()
        expect(dialog.locator('.statement-table')).to_contain_text('Tedarikçiden para iadesi')
        expect(dialog.locator('.statement-table')).to_contain_text('TI-2026-000002')
        no_overflow(owner)
        owner.screenshot(path=str(ARTIFACTS / 'tedarikciden-para-iadesi-ekstre.png'), full_page=True)
        dialog.get_by_role('button', name='Kapat', exact=True).click()
        nav(owner, 'Kasa ve banka')
        owner.get_by_role('button', name='BANKA-01 hesap ayrıntıları', exact=True).click()
        expect(dialog).to_contain_text('Tedarikçiden para iadesi')
        expect(dialog).to_contain_text('TI-2026-000002')
        dialog.get_by_role('button', name='Tamam', exact=True).click()
        # A 100-line document must print every line, retain four decimal prices and encode names.
        def summary_post(path, body, posting=False):
            token = owner.request.get(BASE + '/api/v1/auth/csrf').json()['requestToken']
            headers = {'X-CSRF-TOKEN': token}
            if posting:
                headers['Idempotency-Key'] = str(uuid.uuid4())
            response = owner.request.post(BASE + f'/api/v1/tenants/{tenant_id}' + path, headers=headers, data=body)
            assert response.status == 201, response.text()
            return response.json()
        long_name = '<img src=x onerror="window.__print_xss=1"> ' + ('ıİşŞğĞçÇöÖüÜ ' * 5)
        printed_product = summary_post('/products', {'sku': 'PRINT-CHECK', 'name': long_name, 'kind': 'Service', 'unitPrice': 0.3333, 'taxRate': 20, 'priceMode': 'TaxExclusive'})
        customer = owner.request.get(BASE + f'/api/v1/tenants/{tenant_id}/parties').json()[0]['id']
        long_sale = summary_post('/sales', {'customerId': customer, 'operationDate': '2026-10-20', 'reference': 'PRIVATE-PRINT-NOTE',
            'lines': [{'productId': printed_product['id'], 'quantity': 0.1234, 'unitPrice': 0.3333, 'taxRate': 20, 'priceMode': 'TaxExclusive'} for _ in range(100)]}, posting=True)
        long_preview = desktop.new_page()
        long_preview.on('pageerror', lambda error: errors.append(str(error)))
        long_preview.goto(BASE + f'/api/v1/tenants/{tenant_id}/sales/{long_sale["id"]}/summary/print')
        expect(long_preview.locator('.sale-lines tbody tr')).to_have_count(100)
        expect(long_preview.locator('.sale-lines tbody tr').last).to_contain_text('0,3333 TL')
        expect(long_preview.locator('.sale-lines tbody tr').last).to_contain_text('0,1234 Adet')
        expect(long_preview.locator('.sale-lines tbody tr').last).to_contain_text(long_name)
        expect(long_preview.locator('img')).to_have_count(0)
        assert long_preview.evaluate('window.__print_xss === undefined')
        assert 'PRIVATE-PRINT-NOTE' not in long_preview.content()
        long_preview.emulate_media(media='print')
        pdf = long_preview.pdf(path=str(ARTIFACTS / 'satis-ozeti-100-satir.pdf'), format='A4', prefer_css_page_size=True, display_header_footer=False)
        assert len(re.findall(rb'/Type\s*/Page\b', pdf)) > 1, 'Uzun belge birden fazla sayfaya basılmalı.'
        long_preview.close()
        nav(owner, 'Ürünler')
        malicious = '<img src=x onerror="window.__xss=1">'
        product(owner, malicious, 'XSS-CHECK', '1')
        assert owner.evaluate('window.__xss === undefined'), 'Kart adı HTML olarak çalıştı.'
        assert owner.locator('table img').count() == 0
        owner.get_by_role('button', name='Çıkış yap', exact=True).click()
        expect(owner.get_by_role('heading', name='Yeniden merhaba.')).to_be_visible()
        expect(owner.get_by_text('Çınar İletişim', exact=True)).to_have_count(0)
        assert not errors, errors
        desktop.close()
        mobile.close()
        browser.close()
    print('UI testleri geçti: ürün/cari CSV aktarımı, dosya değişimi, 100 kayıt sonrası arama/seçim, masaüstü/telefon, kayıt/giriş, işletme seçimi, ürün/cari, mal girişi/satış/satış özeti-PDF/PNG-dosya paylaşımı/süreli bağlantı/tahsilat/ürün iadesi/para iadesi/tedarikçi ödemesi/cari ekstre/stok hareketleri/stok sayımı/kritik stok/uyarılar/satış raporu/brüt kâr/kasa-banka/açılış bakiyesi/hesap transferi/POS komisyonu/işletme gideri/dönemsel kârlılık/alış iadesi/tedarikçiden para iadesi/stok/borç, yetersiz stok, kayıp yanıt sonrası güvenli tekrar, arama, rol, erişim iptali, işletme izolasyonu, yeniden yükleme, XSS ve çıkış.', flush=True)


def main():
    os.chdir(ROOT)
    ARTIFACTS.mkdir(parents=True, exist_ok=True)
    config = HELPERS['settings']()
    database = 'islek_ui_test_' + uuid.uuid4().hex
    HELPERS['sql'](config, f'CREATE DATABASE {database} OWNER islek_migrator;', capture=True)
    process = None
    try:
        admin = HELPERS['connection'](config, admin=True).replace('Database=islek;', f'Database={database};')
        app = HELPERS['connection'](config).replace('Database=islek;', f'Database={database};')
        env = dict(os.environ, ConnectionStrings__Islek=admin)
        with (ARTIFACTS / 'migration.log').open('w') as output:
            for context in ('IslekIdentityDbContext', 'IslekDbContext'):
                subprocess.run(['dotnet', 'ef', 'database', 'update', '--project', 'Islek.Infrastructure', '--context', context, '--no-build'],
                               cwd=ROOT, env=env, check=True, stdout=output, stderr=subprocess.STDOUT)
        HELPERS['sql'](config, (ROOT / 'scripts/grant-runtime.sql').read_text(), database=database, capture=True)
        with tempfile.TemporaryDirectory(prefix='islek-ui-keys-') as key_path, (ARTIFACTS / 'server.log').open('w') as output:
            env = dict(os.environ, ConnectionStrings__Islek=app, ASPNETCORE_ENVIRONMENT='Development', ASPNETCORE_URLS=BASE, DataProtection__KeyPath=key_path, Sharing__PublicBaseUrl='https://sales.example.test')
            api_dll = Path(os.environ.get('ISLEK_UI_TEST_API', str(ROOT / 'İşlek.Api/bin/Debug/net10.0/İşlek.Api.dll'))).resolve()
            content_root = api_dll.parent if 'ISLEK_UI_TEST_API' in os.environ else ROOT / 'İşlek.Api'
            process = subprocess.Popen(['dotnet', str(api_dll)], cwd=content_root,
                                       env=env, stdout=output, stderr=subprocess.STDOUT)
            for _ in range(80):
                try:
                    assert urllib.request.urlopen(BASE + '/health/ready', timeout=2).status == 200
                    break
                except OSError:
                    if process.poll() is not None:
                        raise RuntimeError('UI test sunucusu başlatılamadı; .local/ui-artifacts/server.log dosyasını inceleyin.')
                    time.sleep(0.1)
            else:
                raise RuntimeError('UI test sunucusu zamanında hazır olmadı.')
            try:
                run_browser()
            finally:
                process.terminate()
                process.wait(timeout=10)
                process = None
    finally:
        if process is not None:
            process.terminate()
            process.wait(timeout=10)
        HELPERS['sql'](config, f'DROP DATABASE IF EXISTS {database} WITH (FORCE);', capture=True)
    print('Geçici sunucu kapatıldı; test veritabanı kaldırıldı. Ekran görüntüleri: .local/ui-artifacts', flush=True)


if __name__ == '__main__':
    main()
