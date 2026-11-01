"""Root hosting, backward links, removed files and reserved server routes."""
from playwright.sync_api import expect


def run(browser, base, artifacts):
    with browser.new_context(locale='tr-TR') as context:
        page=context.new_page();errors=[]
        page.on('pageerror',lambda error:errors.append(str(error)))
        page.goto(base)
        expect(page).to_have_url(base+'/login',timeout=30000)
        expect(page.get_by_role('heading',name='Yeniden merhaba.',exact=True)).to_be_visible()
        assert page.locator('base').get_attribute('href')=='/'
        assert not page.locator('script[src="/assets/app.js"]').count()
        for suffix,expected in [('/ui','/'),('/ui/','/'),('/ui/sales?id=abc','/sales?id=abc'),('/ui/receipts?id=abc&x=a%20b','/receipts?id=abc&x=a%20b')]:
            response=page.request.get(base+suffix,max_redirects=0)
            assert response.status in (307,308),(suffix,response.status,response.text())
            assert response.headers['location']==expected,response.headers
        for suffix in ['/api/not-a-route','/api/v1/not-a-route','/s/no/such/path','/health/missing']:
            response=page.request.get(base+suffix)
            assert response.status in (401,404) and 'blazor.webassembly' not in response.text(),suffix
        invalid_share=page.request.get(base+'/s/not-a-valid-token')
        assert invalid_share.status==404 and 'Bu bağlantı kullanılamıyor.' in invalid_share.text()
        assert 'wasm-unsafe-eval' not in invalid_share.headers['content-security-policy']
        for suffix in ['/assets/app.js','/assets/api.js','/assets/views.js','/assets/icons.js','/assets/sale-totals.js','/missing.js']:
            response=page.request.get(base+suffix)
            assert response.status in (401,404) and 'blazor.webassembly' not in response.text(),suffix
        for suffix in ['/assets/app.css','/assets/favicon.svg','/assets/sale-drafts.js','/assets/barcode-camera.js','/assets/vendor/zxing-browser.min.js','/assets/whatsapp.js','/assets/sale-summary.css','/assets/sale-summary.js','/js/ui.js','/css/app.css']:
            response=page.request.get(base+suffix)
            assert response.ok and '<html' not in response.text().lower(),(suffix,response.status)
        page.goto(base+'/ui/products')
        expect(page).to_have_url(base+'/products')
        expect(page.get_by_role('heading',name='Giriş gerekli',exact=True)).to_be_visible()
        page.screenshot(path=str(artifacts/'root-cutover-gate.png'),animations='disabled')
        assert not errors,errors
