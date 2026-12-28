import hashlib
import os
import stat
import subprocess
import tarfile
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DEPLOY_SCRIPT = ROOT / 'deploy' / 'deploy.sh'
BACKUP_SCRIPT = ROOT / 'deploy' / 'backup.sh'


class DeployScriptTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.base = Path(self.tmp.name)
        self.deploy_dir = self.base / 'deploy'
        self.deploy_dir.mkdir()
        for name in ('compose.yaml', 'compose.additional-plugins.yaml', 'Caddyfile'):
            (self.deploy_dir / name).write_text('# stub\n', encoding='utf-8')
        for src in (DEPLOY_SCRIPT, BACKUP_SCRIPT):
            dst = self.deploy_dir / src.name
            dst.write_text(src.read_text(encoding='utf-8'), encoding='utf-8')
            dst.chmod(0o755)

        self.env_file = self.deploy_dir / '.env'
        self.state_file = self.deploy_dir / '.release-state.prev'
        self.history_file = self.deploy_dir / '.release-history'
        self.pack_root = self.base / 'additional-packs'
        self.backup_dir = self.base / 'backups'
        self.docker_log = self.base / 'docker.log'
        self.docker_state = self.base / 'docker-state'
        self.docker_state.mkdir()

        self.bin_dir = self.base / 'bin'
        self.bin_dir.mkdir()
        self.fake_docker = self.bin_dir / 'docker'
        self._write_fake_docker()

        self.env_file.write_text(
            '\n'.join([
                '# Operator config',
                'FREETRAIN_ONLINE_OPERATOR_SECRET=0123456789abcdef0123456789abcdef',
                'FREETRAIN_ONLINE_IMAGE=freetrain-online:prototype',
                'FREETRAIN_ONLINE_CHANNEL=stable',
                'FREETRAIN_ONLINE_ADDITIONAL_PACK_ENABLED=true',
                f'FREETRAIN_ONLINE_ADDITIONAL_PACK_ROOT={self.pack_root}',
                f'FREETRAIN_ONLINE_BACKUP_DIRECTORY={self.backup_dir}',
            ]) + '\n',
            encoding='utf-8',
        )
        self.env_file.chmod(0o600)

    def tearDown(self):
        self.tmp.cleanup()

    def _write_fake_docker(self):
        script = f"""#!/usr/bin/env python3
import io, json, os, shutil, sys, tarfile
from pathlib import Path

log_path = Path({str(self.docker_log)!r})
state_dir = Path({str(self.docker_state)!r})
args = sys.argv[1:]
with log_path.open('a', encoding='utf-8') as f:
    f.write(' '.join(args) + '\\n')

digests_file = state_dir / 'digests.txt'
digests = {{}}
if digests_file.exists():
    for line in digests_file.read_text(encoding='utf-8').splitlines():
        if '=' in line:
            k, v = line.split('=', 1)
            digests[k] = v

running_file = state_dir / 'running.txt'

if not args:
    sys.exit(1)

cmd = args[0]
if cmd == 'pull':
    ref = args[-1]
    if ref not in digests and '@sha256:' not in ref:
        print(f'unknown ref {{ref}}', file=sys.stderr)
        sys.exit(1)
    sys.exit(0)

if cmd == 'image' and len(args) >= 2 and args[1] == 'inspect':
    ref = args[-1]
    fmt = ''
    if '--format' in args:
        fmt = args[args.index('--format') + 1]
    if '@sha256:' in ref:
        digest = ref
    else:
        digest = digests.get(ref, '')
    if not digest:
        sys.exit(1)
    if 'RepoDigests' in fmt:
        print(digest)
    elif '{{{{.Id}}}}' in fmt:
        print(digest.split('@', 1)[-1])
    sys.exit(0)

if cmd == 'create':
    name = args[args.index('--name') + 1]
    ref = args[-2]
    container_dir = state_dir / f'container_{{name}}'
    container_dir.mkdir(parents=True, exist_ok=True)
    (container_dir / 'prepared-pack.json').write_text(json.dumps({{'ref': ref}}), encoding='utf-8')
    print(name)
    sys.exit(0)

if cmd == 'cp':
    src, dst = args[1], args[2]
    cname = src.split(':', 1)[0]
    src_dir = state_dir / f'container_{{cname}}'
    dst_dir = Path(dst)
    if not src.endswith(':/.'):
        shutil.copyfile(src_dir / src.split(':/', 1)[1], dst_dir)
        sys.exit(0)
    dst_dir.mkdir(parents=True, exist_ok=True)
    for item in src_dir.iterdir():
        shutil.copy2(item, dst_dir / item.name)
    sys.exit(0)

if cmd == 'rm':
    for tok in args[1:]:
        if not tok.startswith('-'):
            shutil.rmtree(state_dir / f'container_{{tok}}', ignore_errors=True)
    sys.exit(0)

if cmd == 'ps':
    if running_file.exists():
        print('fake-game-container-1')
    sys.exit(0)

if cmd == 'inspect':
    fmt = args[args.index('--format') + 1] if '--format' in args else ''
    if 'State.Status' in fmt:
        print('running' if running_file.exists() else 'exited')
    elif '{{{{.Image}}}}' in fmt:
        print(running_file.read_text(encoding='utf-8').strip() if running_file.exists() else 'unknown')
    sys.exit(0)

if cmd == 'compose':
    if 'up' in args:
        running_file.write_text('running-image', encoding='utf-8')
    elif 'stop' in args:
        if running_file.exists():
            running_file.unlink()
    elif 'ps' in args:
        print('NAME SERVICE STATUS')
    sys.exit(0)

if cmd == 'volume' and len(args) >= 2 and args[1] == 'create':
    print(args[-1])
    sys.exit(0)

if cmd == 'run':
    if '--entrypoint' in args and args[args.index('--entrypoint') + 1] == 'tar':
        # Emit a real gzipped tar containing checkpoint.json to stdout for backup.sh
        with tarfile.open(fileobj=sys.stdout.buffer, mode='w|gz') as tf:
            payload = b'{{"version":16}}'
            info = tarfile.TarInfo('checkpoint.json')
            info.size = len(payload)
            import io
            tf.addfile(info, io.BytesIO(payload))
        sys.exit(0)
    sys.exit(0)

print(f'Unhandled docker args: {{args}}', file=sys.stderr)
sys.exit(1)
"""
        self.fake_docker.write_text(script, encoding='utf-8')
        self.fake_docker.chmod(0o755)

    def _set_digests(self, mapping):
        lines = [f'{k}={v}' for k, v in mapping.items()]
        (self.docker_state / 'digests.txt').write_text('\n'.join(lines) + '\n', encoding='utf-8')

    def _run(self, *args, check=True):
        env = os.environ.copy()
        env['PATH'] = f'{self.bin_dir}:{env["PATH"]}'
        env['DOCKER'] = str(self.fake_docker)
        env['FREETRAIN_ONLINE_ENV_FILE'] = str(self.env_file)
        env['FREETRAIN_ONLINE_STATE_FILE'] = str(self.state_file)
        env['FREETRAIN_ONLINE_HISTORY_FILE'] = str(self.history_file)
        return subprocess.run(
            [str(self.deploy_dir / 'deploy.sh'), *args],
            env=env,
            text=True,
            capture_output=True,
            check=check,
        )

    def _manifest_hash(self, pack_dir):
        return hashlib.sha256((pack_dir / 'prepared-pack.json').read_bytes()).hexdigest()

    def _read_env(self):
        out = {}
        for line in self.env_file.read_text(encoding='utf-8').splitlines():
            if not line or line.startswith('#') or '=' not in line:
                continue
            k, v = line.split('=', 1)
            out[k] = v
        return out

    def test_deploy_upgrade_rollback_and_prune_lifecycle(self):
        game_v1 = 'ghcr.io/freetrain-online/freetrain@sha256:' + 'a' * 64
        pack_v1 = 'ghcr.io/freetrain-online/additionalpluginset@sha256:' + '1' * 64
        game_v2 = 'ghcr.io/freetrain-online/freetrain@sha256:' + 'b' * 64
        pack_v2 = 'ghcr.io/freetrain-online/additionalpluginset@sha256:' + '2' * 64

        self._set_digests({
            'ghcr.io/freetrain-online/freetrain:stable': game_v1,
            'ghcr.io/freetrain-online/additionalpluginset:stable': pack_v1,
            'ghcr.io/freetrain-online/freetrain:dev': game_v2,
            'ghcr.io/freetrain-online/additionalpluginset:dev': pack_v2,
        })

        # 1. Initial deploy on stable
        res1 = self._run('deploy', '--no-wait')
        self.assertIn('Deployment complete.', res1.stdout)
        env1 = self._read_env()
        self.assertEqual(env1['FREETRAIN_ONLINE_IMAGE'], game_v1)
        self.assertEqual(env1['FREETRAIN_ONLINE_CHANNEL'], 'stable')
        self.assertEqual(env1['FREETRAIN_ONLINE_OPERATOR_SECRET'], '0123456789abcdef0123456789abcdef')
        pack_dir_v1 = self.pack_root / ('1' * 12)
        self.assertEqual(env1['FREETRAIN_ONLINE_ADDITIONAL_PACK_DIR'], str(pack_dir_v1))
        self.assertTrue((pack_dir_v1 / 'prepared-pack.json').is_file())
        pack_hash_v1 = self._manifest_hash(pack_dir_v1)
        self.assertEqual(env1['FREETRAIN_ONLINE_ADDITIONAL_PACK_HASH'], pack_hash_v1)
        self.assertEqual(stat.S_IMODE(self.env_file.stat().st_mode), 0o600)

        # 2. Re-running deploy with identical digest is a no-op (no restart)
        log_before = self.docker_log.read_text(encoding='utf-8')
        res_noop = self._run('deploy', '--no-wait')
        self.assertIn('Nothing to do', res_noop.stdout)
        log_delta = self.docker_log.read_text(encoding='utf-8')[len(log_before):]
        self.assertNotIn('compose ', log_delta)

        # 3. Upgrade to dev channel: takes backup, records rollback state, extracts new pack
        res2 = self._run('deploy', '--channel', 'dev', '--no-wait')
        self.assertIn('Deployment complete.', res2.stdout)
        env2 = self._read_env()
        self.assertEqual(env2['FREETRAIN_ONLINE_IMAGE'], game_v2)
        self.assertEqual(env2['FREETRAIN_ONLINE_CHANNEL'], 'dev')
        pack_dir_v2 = self.pack_root / ('2' * 12)
        self.assertEqual(env2['FREETRAIN_ONLINE_ADDITIONAL_PACK_DIR'], str(pack_dir_v2))
        self.assertTrue((pack_dir_v2 / 'prepared-pack.json').is_file())
        pack_hash_v2 = self._manifest_hash(pack_dir_v2)
        self.assertNotEqual(pack_hash_v1, pack_hash_v2)
        self.assertEqual(env2['FREETRAIN_ONLINE_ADDITIONAL_PACK_HASH'], pack_hash_v2)
        self.assertTrue(pack_dir_v1.is_dir(), 'Previous pack directory must be preserved for rollback')

        state_text = self.state_file.read_text(encoding='utf-8')
        self.assertIn(f'PREV_IMAGE={game_v1}', state_text)
        self.assertIn(f'PREV_PACK_DIR={pack_dir_v1}', state_text)
        self.assertIn(f'PREV_PACK_HASH={pack_hash_v1}', state_text)
        backups = list(self.backup_dir.glob('saves-*.tar.gz'))
        self.assertEqual(len(backups), 1)
        self.assertIn(f'PREV_BACKUP_ARCHIVE={backups[0]}', state_text)

        # 4. Prune removes unrelated older pack dirs while keeping active + rollback
        stale_pack = self.pack_root / ('9' * 12)
        stale_pack.mkdir()
        (stale_pack / 'prepared-pack.json').write_text('{}', encoding='utf-8')
        res_prune = self._run('prune')
        self.assertIn('Pruned 1 pack director(ies).', res_prune.stdout)
        self.assertFalse(stale_pack.exists())
        self.assertTrue(pack_dir_v1.is_dir())
        self.assertTrue(pack_dir_v2.is_dir())

        # 5. Rollback with --restore-backup restores previous digest, pack dir, and fresh volume
        res_rb = self._run('rollback', '--restore-backup', '--no-wait')
        self.assertIn('Rollback complete.', res_rb.stdout)
        env3 = self._read_env()
        self.assertEqual(env3['FREETRAIN_ONLINE_IMAGE'], game_v1)
        self.assertEqual(env3['FREETRAIN_ONLINE_CHANNEL'], 'stable')
        self.assertEqual(env3['FREETRAIN_ONLINE_ADDITIONAL_PACK_DIR'], str(pack_dir_v1))
        self.assertEqual(env3['FREETRAIN_ONLINE_ADDITIONAL_PACK_HASH'], pack_hash_v1)
        self.assertTrue(env3['FREETRAIN_ONLINE_SAVE_VOLUME'].startswith('freetrain-online_restored_'))

        # Verify compose used the additional plugins override file
        full_log = self.docker_log.read_text(encoding='utf-8')
        self.assertIn('compose.additional-plugins.yaml', full_log)

        # 6. Status prints current and rollback metadata cleanly
        res_status = self._run('status')
        self.assertIn(f'Game image:      {game_v1}', res_status.stdout)
        self.assertIn('Pack enabled:    true', res_status.stdout)
        self.assertIn(f'Pack hash:       {pack_hash_v1}', res_status.stdout)

    def test_pack_hash_comes_from_the_image_and_a_changed_directory_is_refused(self):
        pack = 'ghcr.io/freetrain-online/additionalpluginset@sha256:' + '1' * 64
        self._set_digests({
            'ghcr.io/freetrain-online/freetrain:stable': 'ghcr.io/freetrain-online/freetrain@sha256:' + 'a' * 64,
            'ghcr.io/freetrain-online/additionalpluginset:stable': pack,
        })
        self._run('deploy', '--no-wait')
        recorded = self._read_env()['FREETRAIN_ONLINE_ADDITIONAL_PACK_HASH']

        # A release deployed before hashes were recorded gets one on the next deploy.
        text = self.env_file.read_text(encoding='utf-8')
        self.env_file.write_text(text.replace(f'FREETRAIN_ONLINE_ADDITIONAL_PACK_HASH={recorded}\n', ''), encoding='utf-8')
        res = self._run('deploy', '--no-wait')
        self.assertIn('Deployment complete.', res.stdout)
        self.assertEqual(self._read_env()['FREETRAIN_ONLINE_ADDITIONAL_PACK_HASH'], recorded)

        manifest = self.pack_root / ('1' * 12) / 'prepared-pack.json'
        manifest.write_text('{"ref": "something else"}', encoding='utf-8')
        res = self._run('deploy', '--force', '--no-wait', check=False)
        self.assertNotEqual(res.returncode, 0)
        self.assertIn('does not match pack image', res.stderr)
        self.assertEqual(self._read_env()['FREETRAIN_ONLINE_ADDITIONAL_PACK_HASH'], recorded)
        self.assertEqual(manifest.read_text(encoding='utf-8'), '{"ref": "something else"}')

    def test_rejects_placeholder_secret_and_invalid_channel(self):
        self.env_file.write_text(
            'FREETRAIN_ONLINE_OPERATOR_SECRET=replace-with-a-random-operator-key\n',
            encoding='utf-8',
        )
        res = self._run('deploy', '--no-wait', check=False)
        self.assertNotEqual(res.returncode, 0)
        self.assertIn('FREETRAIN_ONLINE_OPERATOR_SECRET', res.stderr)

        self.env_file.write_text(
            'FREETRAIN_ONLINE_OPERATOR_SECRET=0123456789abcdef\n',
            encoding='utf-8',
        )
        res2 = self._run('deploy', '--channel', 'nightly', '--no-wait', check=False)
        self.assertNotEqual(res2.returncode, 0)
        self.assertIn("Unsupported channel 'nightly'", res2.stderr)


if __name__ == '__main__':
    unittest.main()
