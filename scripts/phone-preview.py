#!/usr/bin/env python3
"""Temporary HTTPS phone preview. Starts only this app/tunnel; never publishes PostgreSQL."""
import argparse
import fcntl
import hashlib
import io
import json
import os
from pathlib import Path
import platform
import re
import runpy
import signal
import subprocess
import sys
import tarfile
import threading
import time
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
LOCAL = ROOT / '.local' / 'phone-preview'
STATE = LOCAL / 'state.json'
TOOL = ROOT / '.local' / 'tools' / 'cloudflared'
SCRIPT = Path(__file__).resolve()
PORT = 5296
HELPERS = runpy.run_path(str(ROOT / 'scripts/dev-db.py'))


def request(url, timeout=30, **kwargs):
    return urllib.request.urlopen(urllib.request.Request(url, headers={'User-Agent': 'Islek-Phone-Preview'}, **kwargs), timeout=timeout)


def install():
    TOOL.parent.mkdir(parents=True, exist_ok=True)
    if TOOL.is_file():
        print(subprocess.check_output([str(TOOL), '--version'], text=True).strip(), flush=True)
        return
    system = platform.system(); architecture = platform.machine()
    if system != 'Darwin' or architecture not in ('arm64', 'x86_64'):
        raise RuntimeError('This installer supports macOS. Install cloudflared separately on this platform.')
    with request('https://api.github.com/repos/cloudflare/cloudflared/releases/latest') as response:
        release = json.load(response)
    name = 'cloudflared-darwin-' + ('arm64' if architecture == 'arm64' else 'amd64') + '.tgz'
    asset = next(item for item in release['assets'] if item['name'] == name)
    expected = asset.get('digest', '')
    if not expected.startswith('sha256:'):
        raise RuntimeError('Official release is missing the SHA256 asset digest.')
    print(f'Downloading official Cloudflare release {release["tag_name"]} ({name}).', flush=True)
    with request(asset['browser_download_url']) as response:
        archive = response.read()
    if hashlib.sha256(archive).hexdigest() != expected.removeprefix('sha256:'):
        raise RuntimeError('Download checksum mismatch.')
    with tarfile.open(fileobj=io.BytesIO(archive), mode='r:gz') as tar:
        member = next(item for item in tar.getmembers() if item.isfile() and Path(item.name).name == 'cloudflared')
        binary = tar.extractfile(member).read()
    temporary = TOOL.with_suffix('.download')
    temporary.write_bytes(binary); temporary.chmod(0o755); temporary.replace(TOOL)
    TOOL.with_suffix('.json').write_text(json.dumps({'version': release['tag_name'], 'archiveSha256': expected, 'binarySha256': hashlib.sha256(binary).hexdigest()}, indent=2))
    print(subprocess.check_output([str(TOOL), '--version'], text=True).strip(), flush=True)


def live_state():
    try:
        state = json.loads(STATE.read_text())
        command = subprocess.check_output(['ps', '-p', str(state['pid']), '-o', 'command='], text=True, stderr=subprocess.DEVNULL)
        if str(SCRIPT) in command and ' run' in command:
            return state
    except (OSError, ValueError, KeyError, subprocess.CalledProcessError):
        pass
    return None


def stop():
    state = live_state()
    if state is None:
        print('No active phone preview found.', flush=True)
        return
    os.kill(state['pid'], signal.SIGTERM)
    for _ in range(80):
        if live_state() is None:
            print('Phone preview stopped. PostgreSQL and Rider were left running.', flush=True)
            return
        time.sleep(0.1)
    raise RuntimeError('Preview is still stopping; inspect .local/phone-preview/preview.log.')


def start():
    state = live_state()
    if state:
        print('Phone preview: ' + state['url'] if state.get('ready') else 'Phone preview is starting; use status shortly.', flush=True)
        return
    install()
    LOCAL.mkdir(parents=True, exist_ok=True, mode=0o700)
    STATE.unlink(missing_ok=True)
    with (LOCAL / 'preview.log').open('w') as log:
        process = subprocess.Popen([sys.executable, str(SCRIPT), 'run'], cwd=ROOT, stdin=subprocess.DEVNULL, stdout=log, stderr=subprocess.STDOUT, start_new_session=True)
    for _ in range(600):
        state = live_state()
        if state and state.get('ready'):
            print('Phone preview ready: ' + state['url'], flush=True)
            print('Stop: python3 scripts/phone-preview.py stop', flush=True)
            return
        if process.poll() is not None:
            raise RuntimeError('Preview failed. Inspect .local/phone-preview/preview.log.')
        time.sleep(0.2)
    raise RuntimeError('Preview not ready yet. Inspect .local/phone-preview/preview.log and use status or stop.')


def run():
    if not TOOL.is_file():
        install()
    LOCAL.mkdir(parents=True, exist_ok=True, mode=0o700)
    with (LOCAL / 'run.lock').open('w') as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            state = live_state()
            print('Phone preview already running: ' + (state.get('url') or 'starting') if state else 'Another preview is starting.', flush=True)
            print('Stop with python3 scripts/phone-preview.py stop.', flush=True)
            return
        shutdown = threading.Event()
        for sig in (signal.SIGTERM, signal.SIGINT):
            signal.signal(sig, lambda *_: shutdown.set())
        tunnel = api = None
        STATE.write_text(json.dumps({'pid': os.getpid(), 'url': None, 'port': PORT, 'ready': False})); STATE.chmod(0o600)
        try:
            # Keep Rider's normal launch process/port independent of this preview.
            config = HELPERS['settings'](); HELPERS['start'](config)
            subprocess.run(['dotnet', 'build', 'İşlek.Api/İşlek.Api.csproj', '--no-restore', '-m:1'], cwd=ROOT, check=True)
            if shutdown.is_set(): return
            (LOCAL / 'empty-config.yml').write_text('{}\n')
            with (LOCAL / 'tunnel.log').open('w') as tunnel_log, (LOCAL / 'api.log').open('w') as api_log:
                tunnel_command = [str(TOOL), '--no-autoupdate', 'tunnel']
                if any((Path.home() / '.cloudflared' / name).exists() for name in ('config.yml', 'config.yaml')):
                    tunnel_command += ['--config', str(LOCAL / 'empty-config.yml')]
                tunnel_command += ['--url', f'http://127.0.0.1:{PORT}']
                tunnel = subprocess.Popen(tunnel_command, cwd=ROOT, stdout=tunnel_log, stderr=subprocess.STDOUT)
                url = None
                for _ in range(450):
                    if shutdown.is_set(): return
                    if tunnel.poll() is not None: raise RuntimeError('Cloudflare tunnel exited. Inspect tunnel.log.')
                    matches = re.findall(r'https://[a-z0-9-]+\.trycloudflare\.com', (LOCAL / 'tunnel.log').read_text())
                    if matches: url = matches[0]; break
                    shutdown.wait(0.2)
                if url is None: raise RuntimeError('Cloudflare did not return a preview URL. Inspect tunnel.log.')
                hostname = url.removeprefix('https://')
                env = dict(os.environ, ConnectionStrings__Islek=HELPERS['connection'](config), ASPNETCORE_ENVIRONMENT='Production',
                    ASPNETCORE_URLS=f'http://127.0.0.1:{PORT}', ASPNETCORE_HTTPS_PORT='443', AllowedHosts=hostname,
                    DataProtection__KeyPath=str(ROOT / '.local/data-protection'), Sharing__PublicBaseUrl=url,
                    Hosting__ForwardedHeaders__Enabled='true', Hosting__ForwardedHeaders__KnownProxies__0='127.0.0.1')
                env['Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Command'] = 'Warning'
                api = subprocess.Popen(['dotnet', str(ROOT / 'İşlek.Api/bin/Debug/net10.0/İşlek.Api.dll')], cwd=ROOT / 'İşlek.Api', env=env, stdout=api_log, stderr=subprocess.STDOUT)
                # An HTTPS response through the real tunnel must work before we expose the ready state.
                ready = False; last_error = "No successful response"
                for _ in range(180):
                    if shutdown.is_set(): return
                    if api.poll() is not None: raise RuntimeError('Preview API exited. Inspect api.log.')
                    if tunnel.poll() is not None: raise RuntimeError('Cloudflare tunnel exited. Inspect tunnel.log.')
                    try:
                        with request(url + '/health/ready', timeout=8) as response:
                            body = response.read()
                            ready = response.status == 200 and body == b'Healthy'
                            if not ready: last_error = f'HTTP {response.status}: {body[:100]!r}'
                    except OSError as error:
                        last_error = str(error)
                    if ready: break
                    shutdown.wait(1)
                if not ready: raise RuntimeError('Public HTTPS health check failed: ' + last_error)
                temporary = STATE.with_suffix('.tmp')
                temporary.write_text(json.dumps({'pid': os.getpid(), 'apiPid': api.pid, 'tunnelPid': tunnel.pid, 'url': url, 'port': PORT, 'ready': True}, indent=2)); temporary.chmod(0o600); temporary.replace(STATE)
                print('Phone preview ready: ' + url, flush=True)
                while not shutdown.wait(1):
                    if api.poll() is not None or tunnel.poll() is not None:
                        raise RuntimeError('Preview process exited. Inspect api.log/tunnel.log.')
        finally:
            for process in (api, tunnel):
                if process is not None and process.poll() is None:
                    process.terminate()
                    try: process.wait(timeout=10)
                    except subprocess.TimeoutExpired: process.kill(); process.wait(timeout=5)
            if STATE.exists():
                state = json.loads(STATE.read_text())
                if state.get('pid') == os.getpid(): STATE.unlink(missing_ok=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=['install', 'start', 'run', 'status', 'stop', 'probe'])
    action = parser.parse_args().action
    if action == 'install': install()
    elif action == 'start': start()
    elif action == 'run': run()
    elif action == 'stop': stop()
    elif action == 'probe':
        urls = re.findall(r'https://[a-z0-9-]+\.trycloudflare\.com', (LOCAL / 'tunnel.log').read_text())
        try:
            with request(urls[0] + '/health/ready') as response: print(response.status, response.read(150), flush=True)
        except OSError as error: print(type(error).__name__, str(error), error.read(300).decode(errors="replace") if hasattr(error, "read") else "", flush=True)
    else:
        state = live_state()
        print(('Phone preview: ' + state['url'] if state.get('ready') else 'Phone preview is starting; inspect preview.log.') if state else 'No active phone preview.', flush=True)

if __name__ == '__main__':
    main()
