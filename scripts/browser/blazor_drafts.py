"""Durable, shared-format browser carts: recovery, review, CAS conflicts and posting."""
from datetime import date
import re
import uuid
from playwright.sync_api import expect


def run(page, base, tenant, artifacts):
    root = base + f'/api/v1/tenants/{tenant}'
    user = page.request.get(base + '/api/v1/auth/me').json()['userId']
    slot = f'islek.sale-drafts.v1.{user}.{tenant}'
    dialog = page.get_by_role('dialog')
    title = 'Tezgâh <img src=x onerror=alert(1)>'

    def send(method, path, body):
        token = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        response = page.request.fetch(root + path, method=method, data=body, headers={'X-CSRF-TOKEN': token, 'Idempotency-Key': str(uuid.uuid4())})
        assert response.ok, response.text()
        return response.json()

    customer = send('POST', '/parties', {'code': 'DRAFT-CUSTOMER', 'name': 'Taslak Müşterisi', 'isCustomer': True, 'isSupplier': False})
    product = send('POST', '/products', {'sku': 'DRAFT-STOCK', 'name': 'Taslak Ürünü', 'kind': 'Stock', 'unitPrice': 120,
        'taxRate': 20, 'priceMode': 'TaxInclusive', 'initialStockQuantity': 10, 'initialUnitCost': 50, 'initialStockDate': date.today().isoformat()})

    def data():
        return page.evaluate('(key) => JSON.parse(localStorage.getItem(key))', arg=slot)

    def wait_saved():
        expect(dialog.locator('.draft-status')).to_contain_text('kaydedildi')

    def form(name):
        dialog.get_by_label('Sepet adı (isteğe bağlı)', exact=True).fill(name)
        dialog.get_by_label('Müşteri', exact=True).select_option(customer['id'])
        dialog.get_by_label('Ürün', exact=True).select_option(product['id'])

    def open_from_list(name, target_page=page):
        target_page.get_by_role('button', name='Sepetler', exact=True).click()
        target_page.get_by_role('dialog').locator('article.receipt-line').filter(has=target_page.get_by_text(name, exact=True)).get_by_role('button', name='Sepeti aç', exact=True).click()
        expect(target_page.get_by_role('dialog').get_by_label('Sepet adı (isteğe bağlı)', exact=True)).to_have_value(name)

    def close():
        dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
        expect(dialog).to_have_count(0)

    def quantity():
        return page.request.get(root + f'/products/{product["id"]}').json()['stockQuantity']

    page.get_by_role('button', name='Satışlar', exact=True).click()
    page.get_by_role('button', name='Yeni satış', exact=True).click()
    form(title)
    dialog.get_by_label('Miktar', exact=True).fill('12,')
    dialog.get_by_label('Sepet adı (isteğe bağlı)', exact=True).focus()
    page.wait_for_function('(key) => JSON.parse(localStorage.getItem(key))?.drafts.some(x => x.content.lines[0].quantity === "12,")', arg=slot)
    draft_id = next(x['id'] for x in data()['drafts'] if x['title'] == title)
    assert quantity() == 10
    close()
    page.reload()
    page.get_by_role('main').get_by_role('link', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
    page.get_by_role('button', name='Satışlar', exact=True).click()
    page.get_by_role('button', name='Yeni satış', exact=True).click()
    expect(dialog.get_by_label('Miktar', exact=True)).to_have_value('12,')
    expect(dialog.get_by_label('Sepet adı (isteğe bağlı)', exact=True)).to_have_value(title)
    expect(dialog.locator('img')).to_have_count(0)
    dialog.get_by_label('Miktar', exact=True).fill('2')
    dialog.get_by_role('button', name='Beklet ve yeni satış', exact=True).click()
    expect(dialog.get_by_label('Müşteri', exact=True)).to_have_value('')
    assert next(x for x in data()['drafts'] if x['id'] == draft_id)['status'] == 'Held'
    form('İkinci sepet')
    close()
    open_from_list(title)
    expect(dialog.get_by_label('Miktar', exact=True)).to_have_value(re.compile(r'^2(?:[.,]0+)?$'))
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    expect(dialog.get_by_role('region', name='Satış satırları')).to_be_visible()
    assert quantity() == 8 and draft_id in data()['completed']
    assert not any(x['id'] == draft_id for x in data()['drafts'])
    dialog.get_by_role('button', name='Tamam', exact=True).click()
    page.get_by_role('button', name='Sepetler', exact=True).click()
    dialog.locator('article').filter(has=page.get_by_text('İkinci sepet', exact=True)).get_by_role('button', name='Sil', exact=True).click()
    expect(dialog.get_by_text('İkinci sepet', exact=True)).to_have_count(0)
    dialog.get_by_role('button', name='Yeni boş satış', exact=True).click()
    form('Fiyat kontrolü')
    close()
    current = page.request.get(root + f'/products/{product["id"]}').json()
    send('PUT', f'/products/{product["id"]}', {'name': current['name'], 'unitPrice': 150, 'taxRate': 20, 'priceMode': 'TaxInclusive',
        'category': None, 'brand': None, 'version': current['version'], 'reason': 'Taslak fiyat testi'})
    open_from_list('Fiyat kontrolü')
    expect(dialog.get_by_text(re.compile('kart bilgileri/fiyatı değişti'))).to_be_visible()
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_contain_text('kart değişikliklerini kontrol edin')
    assert quantity() == 8
    dialog.get_by_role('button', name='Güncel kart fiyatlarını uygula', exact=True).click()
    expect(dialog.get_by_label('Birim satış fiyatı (₺)', exact=True)).to_have_value(re.compile(r'^150(?:[.,]0+)?$'))
    page.wait_for_function('(key) => JSON.parse(localStorage.getItem(key)).drafts.some(x => x.title === "Fiyat kontrolü" && Number(x.content.lines[0].unitPrice.replace(",", ".")) === 150)', arg=slot)
    close()

    # Another tab changes the same draft; the first tab never overwrites it or posts.
    open_from_list('Fiyat kontrolü')
    other = page.context.new_page()
    other.goto(base + '/ui/tenants')
    other.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
    other.get_by_role('button', name='Satışlar', exact=True).click()
    open_from_list('Fiyat kontrolü', other)
    other.get_by_role('dialog').get_by_label('Açıklama / referans (isteğe bağlı)', exact=True).fill('Başka sekmenin güncel açıklaması')
    other.get_by_role('dialog').get_by_label('Sepet adı (isteğe bağlı)', exact=True).focus()
    expect(dialog.locator('.draft-status')).to_contain_text('başka sekmede')
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    assert quantity() == 8
    dialog.get_by_role('button', name='Sepetler', exact=True).click()
    dialog.locator('article').filter(has=page.get_by_text('Fiyat kontrolü', exact=True)).get_by_role('button', name='Sepeti aç', exact=True).click()
    expect(dialog.get_by_label('Açıklama / referans (isteğe bağlı)', exact=True)).to_have_value('Başka sekmenin güncel açıklaması')
    other.close()
    page.screenshot(path=str(artifacts / 'blazor-draft-review-desktop.png'), animations='disabled')
    close()

    # Block persistent storage: backup remains, closing is vetoed and no sale is sent.
    page.get_by_role('button', name='Sepetler', exact=True).click()
    dialog.get_by_role('button', name='Yeni boş satış', exact=True).click()
    page.evaluate("""() => { window.__draftSet=Storage.prototype.setItem;
        Storage.prototype.setItem=function(key,value){if(key.startsWith('islek.sale-drafts.v1.')&&!key.endsWith('.current'))throw new DOMException('full','QuotaExceededError');return window.__draftSet.call(this,key,value);}; }""")
    form('Saklama hatası')
    expect(dialog.locator('.draft-status')).to_contain_text('kaydedilemedi')
    dialog.get_by_role('button', name='Pencereyi kapat', exact=True).click()
    expect(dialog).to_be_visible()
    dialog.get_by_role('button', name='Satışı kaydet', exact=True).click()
    expect(dialog.get_by_role('alert')).to_be_visible()
    assert quantity() == 8
    page.evaluate('() => { Storage.prototype.setItem=window.__draftSet; }')
    close()
    open_from_list('Saklama hatası')
    expect(dialog.get_by_label('Ürün', exact=True)).to_have_value(product['id'])
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()
    expect(dialog).to_have_count(0)

    page.get_by_role('button', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor İkinci İşletme')).click()
    page.get_by_role('button', name='Satışlar', exact=True).click()
    page.get_by_role('button', name='Sepetler', exact=True).click()
    expect(dialog.get_by_text('Fiyat kontrolü', exact=True)).to_have_count(0)
    close()
    page.get_by_role('button', name='İşletmelerim', exact=True).click()
    page.get_by_role('button', name=re.compile(r'İşletmeyi aç\s*:\s*Blazor Birinci İşletme')).click()
    page.get_by_role('button', name='Satışlar', exact=True).click()
    page.get_by_role('button', name='Sepetler', exact=True).click()
    page.set_viewport_size({'width':390,'height':844})
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    page.screenshot(path=str(artifacts / 'blazor-drafts-phone.png'), animations='disabled')
    close()
    page.set_viewport_size({'width':1440,'height':1000})
    page.get_by_role('button', name='Ürünler', exact=True).click()
