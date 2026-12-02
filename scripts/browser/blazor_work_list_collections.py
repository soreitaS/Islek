"""Open the existing bulk collection form from a work item and refresh the same list."""
from datetime import date, timedelta
import re
import uuid
from urllib.parse import parse_qs, urlparse

from playwright.sync_api import expect


def run_focused(browser, base, artifacts):
    from blazor_settlement import run_focused as setup
    setup(browser, base, artifacts, workflow=run)


def run(page, base, tenant, artifacts):
    root = base + f'/api/v1/tenants/{tenant}'
    dialog = page.get_by_role('dialog')

    def post(path, body):
        csrf = page.request.get(base + '/api/v1/auth/csrf').json()['requestToken']
        response = page.request.post(root + path, data=body,
            headers={'X-CSRF-TOKEN': csrf, 'Idempotency-Key': str(uuid.uuid4())})
        assert response.ok, response.text()
        return response.json()

    today = date.fromisoformat(page.request.get(root + '/collection-work').json()['today'])
    customers = []
    for code, name, balance in [('WORK-A', 'Takip müşterisi A', 300), ('WORK-B', 'Takip müşterisi B', 120),
                                ('WORK-C', 'Takip müşterisi C', 0)]:
        party = post('/parties', {'code': code, 'name': name, 'isCustomer': True, 'isSupplier': False,
            'phone': '+905551234567' if code == 'WORK-A' else None})
        path = f'/parties/{party["id"]}'
        customers.append(path)
        if balance:
            post(path + '/opening-balances', {'side': 'Customer', 'balance': balance,
                'operationDate': (today - timedelta(days=30)).isoformat(), 'expectedRevision': 0, 'reason': 'Devir'})
        work = {'expectedVersion': 0}
        if code == 'WORK-A':
            work['contact'] = {'contactedAt': (today - timedelta(days=3)).isoformat() + 'T10:00:00Z',
                'channel': 'Phone', 'outcome': 'Reached', 'note': 'Ödeme sözü alındı.'}
            work['promise'] = {'action': 'Created', 'expectedRevision': 0, 'reason': 'Görüşme',
                'amount': 200, 'promisedFor': (today - timedelta(days=1)).isoformat()}
        else:
            work['followUp'] = {'command': 'Plan', 'expectedRevision': 0, 'reason': 'Ara',
                'followUpOn': today.isoformat(), 'action': 'Call', 'instruction': 'Durumu sor.'}
        post(path + '/collection-work/commands', work)
    account = post('/financial-accounts', {'code': 'WORK-CASH', 'name': 'Kasa', 'kind': 'Cash',
        'openingDate': '2000-01-01', 'openingBalance': 0})['account']['id']

    page.get_by_role('button', name='Genel bakış', exact=True).click()
    page.get_by_role('button', name='Tahsilat çalışma listesi', exact=True).click()
    rows = dialog.get_by_role('list', name='Tahsilat işleri').get_by_role('listitem')
    expect(rows).to_have_count(3)
    expect(dialog.get_by_role('button', name='Takip müşterisi C için toplu tahsilat', exact=True)).to_have_count(0)
    dialog.get_by_role('button', name='Takip müşterisi B için toplu tahsilat', exact=True).click()
    expect(dialog.locator('.modal-header')).to_contain_text('Takip müşterisi B')
    expect(dialog).to_contain_text('Açık satış ve müşteri devri toplamı: ₺120,00')
    dialog.get_by_role('button', name='Vazgeç', exact=True).click()
    expect(rows).to_have_count(3)
    assert page.request.get(root + customers[1] + '/collections').json()['totalCount'] == 0

    dialog.get_by_role('button', name='Geciken sözler · 1', exact=True).click()
    expect(rows).to_have_count(1)
    dialog.get_by_label('Müşteri ara', exact=True).fill('WORK-A')
    dialog.get_by_role('button', name='Göster', exact=True).click()
    expect(dialog.get_by_role('button', name='Tüm açık işler · 1', exact=True)).to_be_visible()

    def collect(amount, opening_balance):
        dialog.get_by_role('button', name='Takip müşterisi A için toplu tahsilat', exact=True).click()
        expect(dialog.locator('.modal-header')).to_contain_text('Takip müşterisi A')
        expect(dialog).to_contain_text(f'Açık satış ve müşteri devri toplamı: ₺{opening_balance},00')
        dialog.get_by_label('Toplam tahsilat (₺)', exact=True).fill(str(amount))
        dialog.get_by_label('Tahsilat hesabı', exact=True).select_option(account)
        dialog.get_by_role('button', name='Eskiden yeniye dağıt', exact=True).click()
        dialog.get_by_role('button', name='Tahsilatı ve dağılımı kaydet', exact=True).click()
        expect(dialog.get_by_role('heading', name='Dağıtım', exact=True)).to_be_visible()
        dialog.get_by_role('button', name='Tamam', exact=True).click()

    collect(75, 300)
    expect(dialog.get_by_label('Müşteri ara', exact=True)).to_have_value('WORK-A')
    expect(dialog.get_by_role('button', name='Geciken sözler · 1', exact=True)).to_have_attribute('aria-pressed', 'true')
    expect(rows).to_contain_text('₺225,00')
    expect(rows).to_contain_text('₺125,00')
    collect(125, 225)
    expect(dialog.get_by_role('button', name='Geciken sözler · 0', exact=True)).to_have_attribute('aria-pressed', 'true')
    expect(dialog.get_by_text('Bu kapsamda takip işi veya ödeme sözü yok.', exact=True)).to_be_visible()
    expect(dialog.get_by_label('Müşteri ara', exact=True)).to_have_value('WORK-A')
    dialog.get_by_role('button', name=re.compile(r'^Tüm açık işler')).click()
    expect(rows).to_contain_text('Söz tam karşılandı')
    expect(rows).to_contain_text('₺100,00')
    for width in [390, 320]:
        page.set_viewport_size({'width': width, 'height': 844})
        assert dialog.evaluate('(el) => el.scrollWidth <= el.clientWidth + 1')
        expect(dialog.get_by_role('button', name='Takip müşterisi A için toplu tahsilat', exact=True)).to_be_visible()
    assert page.request.get(root + customers[0] + '/collections').json()['totalCount'] == 2
    assert page.request.get(root + customers[1] + '/collections').json()['totalCount'] == 0

    page.set_viewport_size({'width': 1440, 'height': 900})
    path = customers[0] + '/collections'
    work_path = root + customers[0] + '/collection-work'
    version = page.request.get(work_path).json()['workVersion']
    opening = page.request.get(root + path + '/open-items').json()['entries'][0]
    post(path, {'accountId': account, 'amount': 30, 'method': 'Cash', 'operationDate': today.isoformat(),
        'allocations': [{'kind': 'Opening', 'id': opening['id'], 'amount': 30}]})

    page.evaluate("""() => {
        window.__opened = [];
        window.open = (...args) => { window.__opened.push(args); return null; };
        Object.defineProperty(navigator, 'clipboard', {
            configurable: true, value: {writeText: async text => { window.__copied = text; }}
        });
    }""")
    dialog.get_by_role('button', name='Takip müşterisi A için hatırlatma hazırla', exact=True).click()
    message = dialog.get_by_label('Hatırlatma mesajı', exact=True)
    expect(message).to_have_value(re.compile(r'açık borcunuz 70,00 TL'))
    edited = 'Güncel borcunuz 70 TL. Teşekkür ederiz & iyi günler!'
    message.fill(edited)
    dialog.get_by_role('button', name='Mesajı kopyala', exact=True).click()
    page.wait_for_function('() => Boolean(window.__copied)')
    assert page.evaluate('window.__copied') == edited
    whatsapp = dialog.get_by_role('button', name='WhatsApp’ta aç', exact=True)
    whatsapp.click()
    activity = dialog.get_by_role('region', name='WhatsApp hatırlatma geçmişi')
    attempts = activity.get_by_role('article')
    expect(attempts).to_have_count(1)
    expect(attempts.first).to_contain_text('Beyan yok')
    expect(attempts.first).to_contain_text('Teslim bilgisi yok')
    desktop_url = urlparse(page.evaluate('window.__opened.at(-1)[0]'))
    assert desktop_url.netloc == 'web.whatsapp.com'
    assert parse_qs(desktop_url.query) == {'phone': ['905551234567'], 'text': [edited]}
    page.evaluate("() => Object.defineProperty(navigator, 'userAgentData', {configurable: true, value: {mobile: true}})")
    whatsapp.click()
    expect(attempts).to_have_count(2)
    mobile_url = urlparse(page.evaluate('window.__opened.at(-1)[0]'))
    assert mobile_url.netloc == 'wa.me' and mobile_url.path == '/905551234567'
    assert parse_qs(mobile_url.query) == {'text': [edited]}
    latest_attempt = attempts.first
    latest_attempt.get_by_role('button', name='Gönderdim', exact=True).click()
    expect(latest_attempt.get_by_role('button', name='Gönderdim', exact=True)).to_have_count(0)
    expect(latest_attempt).to_contain_text('Teslim bilgisi yok')
    expect(attempts.nth(1)).to_contain_text('Beyan yok')
    for width in [390, 320]:
        page.set_viewport_size({'width': width, 'height': 844})
        assert dialog.evaluate('(el) => el.scrollWidth <= el.clientWidth + 1')

    # Another payment can close the debt while the reminder is open.
    post(path, {'accountId': account, 'amount': 70, 'method': 'Cash', 'operationDate': today.isoformat(),
        'allocations': [{'kind': 'Opening', 'id': opening['id'], 'amount': 70}]})
    dialog.get_by_role('button', name='Güncel borçla yeniden hazırla', exact=True).click()
    expect(dialog.get_by_text('Bu müşterinin açık borcu kalmamış.', exact=True)).to_be_visible()
    expect(whatsapp).to_have_count(0)
    expect(dialog.get_by_role('button', name='Mesajı kopyala', exact=True)).to_have_count(0)
    assert page.request.get(work_path).json()['workVersion'] == version
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    expect(dialog.get_by_label('Müşteri ara', exact=True)).to_have_value('WORK-A')
    expect(rows).to_contain_text('₺0,00')

    dialog.get_by_label('Müşteri ara', exact=True).fill('WORK-B')
    dialog.get_by_role('button', name='Göster', exact=True).click()
    dialog.get_by_role('button', name='Takip müşterisi B için hatırlatma hazırla', exact=True).click()
    expect(message).to_have_value(re.compile(r'açık borcunuz 120,00 TL'))
    expect(dialog.get_by_text('Alıcıyı WhatsApp’ta seçip gönderimi tamamlayın.', exact=True)).to_be_visible()
    whatsapp.click()
    expect(attempts).to_have_count(1)
    no_phone_url = urlparse(page.evaluate('window.__opened.at(-1)[0]'))
    assert no_phone_url.netloc == 'wa.me' and no_phone_url.path == '/'
    assert 'phone' not in parse_qs(no_phone_url.query)
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    dialog.get_by_role('button', name='Kapat', exact=True).click()
    page.set_viewport_size({'width': 1440, 'height': 900})
    page.get_by_role('button', name='Cariler', exact=True).click()
    page.get_by_role('button', name='Takip müşterisi A ayrıntıları', exact=True).click()
    dialog.get_by_role('button', name='Hatırlatma geçmişi', exact=True).click()
    expect(attempts).to_have_count(2)
    expect(attempts.first).to_contain_text('Teslim bilgisi yok')
