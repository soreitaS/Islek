#!/usr/bin/env python3
"""Build a local release and idempotent SQL files. Does not deploy or connect to a DB."""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
from datetime import datetime, timezone

ROOT = Path(__file__).resolve().parents[1]

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--name', help='Unique local release name; letters, digits and hyphens only.')
    args = parser.parse_args()
    name = args.name or datetime.now(timezone.utc).strftime('%Y%m%d-%H%M%S')
    if not name or any(c not in 'abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-' for c in name):
        parser.error('Release name must contain only letters, digits and hyphens.')
    destination = ROOT / '.local' / 'releases' / name
    if destination.exists():
        parser.error('Release path already exists; choose another name.')
    destination.mkdir(parents=True)
    def run(command, **kwargs):
        subprocess.run(command, cwd=ROOT, check=True, **kwargs)
    run(['dotnet', 'publish', 'İşlek.Api/İşlek.Api.csproj', '--configuration', 'Release', '--no-restore', '-p:PlaywrightPlatform=all', '-p:UseAppHost=false', '--output', str(destination / 'app')])
    sql = destination / 'database'; sql.mkdir()
    # The EF design-time factory requires a syntactically valid connection; SQL generation does not open it.
    env = dict(os.environ, ConnectionStrings__Islek='Host=127.0.0.1;Database=islek;Username=islek_migrator')
    for context, filename in [('IslekIdentityDbContext', '01-identity.sql'), ('IslekDbContext', '02-islek.sql')]:
        run(['dotnet', 'ef', 'migrations', 'script', '--idempotent', '--project', 'Islek.Infrastructure', '--configuration', 'Release', '--context', context, '--no-build', '--output', str(sql / filename)], env=env)
    shutil.copyfile(ROOT / 'scripts/grant-runtime.sql', sql / '03-grant-runtime.sql')
    shutil.copytree(ROOT / 'deploy', destination / 'deploy')
    shutil.copyfile(ROOT / 'docs/https-yayin.md', destination / 'YAYIN.md')
    (destination / 'READY').write_text('Local package built. Hosting and real-phone checks still required.\n')
    print(f'Release ready: {destination}', flush=True)

if __name__ == '__main__':
    main()
