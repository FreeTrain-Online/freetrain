#!/usr/bin/env python3
"""Verify a built image's prepared bundled resources on an ephemeral loopback port.

No user save directory, published service or external content repository is used.
The temporary container and its tmpfs saves are removed even on failure.
"""
import argparse
import concurrent.futures
import hashlib
import http.cookiejar
import json
import re
import secrets
import subprocess
import time
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
PLUGINS = ROOT / 'plugins'
CONTRACTS = ROOT / 'src/FreeTrain.Online.Contracts/WireContracts.cs'


def protocol_version():
    """The wire protocol version of this checkout, which the image must be built from."""
    match = re.search(r'class ProtocolIdentity\s*\{\s*public const int Version = (\d+);', CONTRACTS.read_text(encoding='utf-8'))
    if not match:
        raise SystemExit(f'ProtocolIdentity.Version not found in {CONTRACTS}')
    return int(match[1])


def files(value):
    """Every (url, record) in a catalog that names a served file and its SHA-256."""
    if isinstance(value, dict):
        if 'url' in value and 'sha256' in value:
            yield value['url'], value
        value = value.values()
    elif not isinstance(value, list):
        return
    for item in value:
        yield from files(item)


def run(image, platform, packs=(), pack_dirs=()):
    secret = secrets.token_hex(24)
    container = None
    mounts = []
    for i, pack in enumerate(packs):
        mounts.extend(['--mount', f'type=image,source={pack},target=/plugins/{i}', '-e', f'FreeTrainOnline__PluginDirectories__{i}=/plugins/{i}'])
    for i, pack_dir in enumerate(pack_dirs, start=len(packs)):
        mounts.extend(['--mount', f'type=bind,source={Path(pack_dir).resolve()},target=/plugins/{i},readonly', '-e', f'FreeTrainOnline__PluginDirectories__{i}=/plugins/{i}'])
    try:
        container = subprocess.check_output(['docker', 'run', '-d', '--platform', platform,
            '--read-only', '--tmpfs', '/tmp', '--tmpfs', '/data:rw,mode=1777', '-p', '127.0.0.1::8080',
            *mounts,
            '-e', 'FreeTrainOnline__OperatorSecret=' + secret, image], text=True).strip()
        binding = json.loads(subprocess.check_output(['docker', 'inspect', container], text=True))[0]['NetworkSettings']['Ports']['8080/tcp'][0]
        base = 'http://127.0.0.1:' + binding['HostPort']
        opener = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
        def get(path):
            if not path.startswith('/') or path.startswith('//') or '..' in path:
                raise ValueError('Nonlocal artifact path')
            with opener.open(base + urllib.parse.quote(path, safe='/?=&%'), timeout=30) as response:
                return response.read()
        for _ in range(120):
            try:
                health = json.loads(get('/health'))
                break
            except (OSError, urllib.error.URLError):
                time.sleep(.5)
        else:
            raise AssertionError(subprocess.check_output(['docker', 'logs', container], text=True))
        assert health['status'] == 'ok', health
        content = json.loads(get('/api/content'))
        # The default image carries the bundled set only; optional sets are mounted by the operator.
        assert len(content['packs']) == len(packs) + len(pack_dirs), content['packs']
        bundled = content['bundled']
        raw = get(bundled['catalogUrl'])
        digest = hashlib.sha256(raw).hexdigest()
        assert digest == bundled['catalogHash']
        assert hashlib.sha256(get(bundled['profilesUrl'])).hexdigest() == bundled['profilesHash']
        catalog = json.loads(raw)
        assert catalog['packId'] == bundled['id'] == 'fto-bundled'
        shipped = {path.parent.name for path in PLUGINS.glob('*/plugin.xml')}
        assert shipped and {plugin['path'].split('/')[1] for plugin in catalog['plugins']} == shipped
        # Every file the catalog names, wherever it appears, is served with the recorded bytes.
        artifacts = dict(files(catalog))
        artifacts.update(files(bundled['notices']))
        for pack in content['packs']:
            raw = get(pack['catalogUrl'])
            assert hashlib.sha256(raw).hexdigest() == pack['catalogHash'], pack['id']
            artifacts.update(files(json.loads(raw)))
            artifacts.update(files(pack['notices']))
        with concurrent.futures.ThreadPoolExecutor(8) as pool:
            for url, data in zip(artifacts, pool.map(get, artifacts)):
                assert hashlib.sha256(data).hexdigest() == artifacts[url]['sha256'], url
                assert len(data) == artifacts[url].get('bytes', len(data)), url
        assert b'Recipe composition' in get('/content-gallery.html')
        assert b'GNU' in get('/COPYING.txt')
        request = urllib.request.Request(base + '/api/access', data=json.dumps(dict(secret=secret)).encode(),
                                         headers={'Content-Type': 'application/json'})
        with opener.open(request, timeout=5) as response:
            assert response.status == 204
        bootstrap = json.loads(get(f'/api/bootstrap?protocolVersion={protocol_version()}&contentVersion=terrain-content-1&metadataOnly=true'))
        assert bootstrap['type'] == 'sessionOffer'
        assert bootstrap['ruleset'] == 'terrain-state-1'
        assert {pack['id'] for pack in bootstrap['requiredPacks']} == {catalog['packId'], *(pack['id'] for pack in content['packs'])}
        print(json.dumps(dict(health=health['status'], catalogHash=digest, assets=len(catalog['assets']),
                              files=len(artifacts), plugins=len(shipped), packs=[pack['id'] for pack in content['packs']],
                              ruleset=bootstrap['ruleset'], result='container check passed')))
    finally:
        if container:
            subprocess.run(['docker', 'rm', '-f', container], check=False, stdout=subprocess.DEVNULL)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--image', default='freetrain-online:prototype')
    parser.add_argument('--platform', default='linux/amd64')
    parser.add_argument('--pack', action='append', default=[], help='pack image to mount (scripts/build-pack-image.sh); repeatable')
    parser.add_argument('--pack-dir', action='append', default=[], help='extracted pack directory to bind-mount read-only; repeatable')
    args = parser.parse_args()
    run(args.image, args.platform, args.pack, args.pack_dir)


if __name__ == '__main__':
    main()
