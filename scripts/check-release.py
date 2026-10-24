#!/usr/bin/env python3
"""Check a local release against a temporary DB; binds only 127.0.0.1 and never publishes."""
import argparse
from pathlib import Path
import json
import os
import runpy
import subprocess
import tempfile
import time
import urllib.request
import uuid

ROOT = Path(__file__).resolve().parents[1]
HELPERS = runpy.run_path(str(ROOT / 'scripts/dev-db.py'))

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('release', type=Path)
    parser.add_argument('--port', type=int, default=5297)
    args = parser.parse_args()
    release = args.release.resolve()
    if not (release / 'READY').is_file() or not (release / 'app/İşlek.Api.dll').is_file():
        parser.error('A successfully prepared release directory is required.')
    if not 1024 <= args.port <= 65535:
        parser.error('Use a local unprivileged port.')
    # Both Linux architectures must be present even when checking on macOS.
    for architecture in ('linux-x64', 'linux-arm64'):
        if not (release / 'app/.playwright/node' / architecture / 'node').is_file():
            parser.error('Linux Playwright driver missing; rebuild with prepare-release.py.')
    config = HELPERS['settings']()
    database = 'islek_release_check_' + uuid.uuid4().hex
    HELPERS['sql'](config, f'CREATE DATABASE {database} OWNER islek_migrator;', capture=True)
    process = None
    try:
        env = dict(os.environ, PGPASSWORD=config['admin_password'], PGUSER='islek_migrator', PGHOST='127.0.0.1', PGPORT=str(config['port']))
        for attempt in range(2):
            for filename in ('01-identity.sql', '02-islek.sql', '03-grant-runtime.sql'):
                subprocess.run([HELPERS['binary']('psql'), '-X', '-v', 'ON_ERROR_STOP=1', '-d', database, '-f', str(release / 'database' / filename)], check=True, env=env, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)
            print(f'Idempotent SQL pass {attempt + 1} succeeded.', flush=True)
        connection = HELPERS['connection'](config).replace('Database=islek;', f'Database={database};')
        with tempfile.TemporaryDirectory(prefix='islek-release-keys-') as keys:
            env = dict(os.environ, ConnectionStrings__Islek=connection, ASPNETCORE_ENVIRONMENT='Production',
                ASPNETCORE_URLS=f'http://127.0.0.1:{args.port}', ASPNETCORE_HTTPS_PORT='443', AllowedHosts='release.example.test',
                DataProtection__KeyPath=keys, Hosting__ForwardedHeaders__Enabled='true', Hosting__ForwardedHeaders__KnownProxies__0='127.0.0.1',
                Sharing__PublicBaseUrl='https://release.example.test')
            env['Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Command'] = 'Warning'
            # No external listener, Caddy, certificate or real public URL is used.
            with (release / 'CHECK.log').open('w') as log:
                process = subprocess.Popen(['dotnet', str(release / 'app/İşlek.Api.dll')], cwd=release / 'app', env=env, stdout=log, stderr=subprocess.STDOUT)
                def get(path):
                    request = urllib.request.Request(f'http://127.0.0.1:{args.port}' + path, headers={'Host': 'release.example.test', 'X-Forwarded-Proto': 'https', 'X-Forwarded-For': '203.0.113.42'})
                    return urllib.request.urlopen(request, timeout=5)
                for _ in range(100):
                    try:
                        with get('/health/ready') as response:
                            assert response.status == 200
                            assert 'max-age=2592000' in response.headers.get('Strict-Transport-Security', '')
                        break
                    except OSError:
                        if process.poll() is not None:
                            raise RuntimeError('Published app exited; inspect CHECK.log.')
                        time.sleep(0.1)
                else:
                    raise RuntimeError('Published app did not become ready; inspect CHECK.log.')
                with get('/assets/app.js') as response:
                    assert response.status == 200 and b'whatsapp' in response.read()
                with get('/api/v1/auth/csrf') as response:
                    assert json.load(response)['requestToken']
                    assert any('secure' in value.lower() for value in response.headers.get_all('Set-Cookie', []))
                process.terminate(); process.wait(timeout=15); process = None
        (release / 'CHECKED').write_text('Temporary DB double SQL application, Production health/static/CSRF/HSTS passed locally.\n')
        print('Published app local Production check passed. Real Linux/HTTPS/phone checks are still pending.', flush=True)
    finally:
        if process is not None:
            process.terminate(); process.wait(timeout=15)
        HELPERS['sql'](config, f'DROP DATABASE IF EXISTS {database} WITH (FORCE);', capture=True)

if __name__ == '__main__':
    main()
