#!/usr/bin/env python3
"""Fetch the pinned, self-contained ZXing browser bundle; verify the npm archive integrity."""
import base64
import hashlib
import io
from pathlib import Path
import tarfile
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
TARGET = ROOT / 'Islek.Web/wwwroot/assets/vendor'
VERSION = '0.2.1'
INTEGRITY = '92pVfVDUXbc15xu9vIEmhNyqIEASMEkDF92CwT6T+7sg2EHXJRktH9CQKoQSXe51UtbNsj+Fm09H/JBWHMs/Sw=='
URL = f'https://registry.npmjs.org/@zxing/browser/-/browser-{VERSION}.tgz'

def main():
    with urllib.request.urlopen(URL, timeout=30) as response:
        archive = response.read()
    if base64.b64encode(hashlib.sha512(archive).digest()).decode() != INTEGRITY:
        raise SystemExit('ZXing package integrity mismatch; no files were written.')
    with tarfile.open(fileobj=io.BytesIO(archive), mode='r:gz') as package:
        bundle = package.extractfile('package/umd/zxing-browser.min.js').read()
        license_text = package.extractfile('package/LICENSE').read()
    TARGET.mkdir(parents=True, exist_ok=True)
    (TARGET / 'zxing-browser.min.js').write_bytes(bundle)
    (TARGET / 'zxing-browser.LICENSE.txt').write_bytes(license_text)
    (TARGET / 'zxing-browser.NOTICE.txt').write_text(
        f'@zxing/browser {VERSION}\nhttps://github.com/zxing-js/browser\n'
        f'Source archive: {URL}\nArchive SHA512 (base64): {INTEGRITY}\n'
        f'Bundle SHA256: {hashlib.sha256(bundle).hexdigest()}\n'
        'Unmodified prebuilt UMD bundle, served locally. MIT license; see zxing-browser.LICENSE.txt.\n'
        'Reproduce with: python3 scripts/vendor-barcode.py\n', encoding='utf-8')
    print(f'ZXing {VERSION}: {len(bundle)} bytes; archive integrity verified; license included.')

if __name__ == '__main__':
    main()
