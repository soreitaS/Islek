#!/usr/bin/env python3
"""Chrome ile ana adresteki Blazor akışı; ayrı geçici PostgreSQL kullanır."""
import os
from pathlib import Path
import runpy
import subprocess
import sys
import tempfile
import time
import urllib.request
import uuid
from playwright.sync_api import sync_playwright

ROOT = Path(__file__).resolve().parents[2]
HELPERS = runpy.run_path(str(ROOT / 'scripts/dev-db.py'))
ARTIFACTS = ROOT / '.local/ui-artifacts'
BASE = 'http://127.0.0.1:5298'


def run_browser():
    focused = {
        '--blazor-work-list-collections-only': 'blazor_work_list_collections',
        '--blazor-customer-work-details-only': 'blazor_customer_work_details',
        '--blazor-aging-collections-only': 'blazor_aging_collections',
        '--blazor-customer-aging-only': 'blazor_customer_aging',
        '--blazor-daily-overview-only': 'blazor_daily_overview',
        '--blazor-members-only': 'blazor_members',
        '--blazor-reports-only': 'blazor_reports',
        '--blazor-expenses-only': 'blazor_expenses',
        '--blazor-accounts-only': 'blazor_accounts',
        '--blazor-supplier-refunds-only': 'blazor_supplier_refunds',
        '--blazor-purchase-returns-only': 'blazor_purchase_returns',
        '--blazor-supplier-payments-only': 'blazor_supplier_payments',
        '--blazor-receipts-only': 'blazor_receipts',
        '--blazor-receivables-only': 'blazor_receivables',
        '--blazor-sharing-only': 'blazor_sharing',
        '--blazor-statement-shares-only': 'blazor_statement_shares',
        '--blazor-settlement-only': 'blazor_settlement',
    }
    unknown = set(sys.argv[1:]) - set(focused) - {'--blazor-only', '--cutover-only'}
    if unknown: raise SystemExit('Bilinmeyen seçenek: ' + ', '.join(sorted(unknown)))
    selected = [name for flag, name in focused.items() if flag in sys.argv]
    if len(selected) > 1: raise SystemExit('Tek bir odaklı test seçin.')
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch(channel='chrome', headless=True)
        try:
            from blazor_cutover import run as cutover
            cutover(browser, BASE, ARTIFACTS)
            if '--cutover-only' in sys.argv:
                pass
            elif selected:
                import importlib
                importlib.import_module(selected[0]).run_focused(browser, BASE, ARTIFACTS)
            else:
                from blazor_flow import run
                run(browser, BASE, ARTIFACTS)
        finally:
            browser.close()
    print('Ana adres ve uyumluluk testleri geçti.' if '--cutover-only' in sys.argv else 'Ana adres Blazor UI testleri geçti: kayıt/giriş, işletme/rol ayrımı, iş akışları, paylaşım ve telefon görünümü.', flush=True)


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
