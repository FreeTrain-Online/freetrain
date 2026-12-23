# FreeTrain Online deployment and recovery

**7 December 2026 — P9-04:** [Clock speeds](web-parity-workflow-clock.md) advance the wire to **protocol 18** (Save 14 unchanged). Deploy the matching server and web build together; protocol 17 browsers are asked to reload.

**6 December 2026 — P8-27:** [Economy distribution checks](web-parity-economy-delivery.md) verify clean default amd64/arm64 packaging with the economy content, ephemeral bundled/source/prepared registration and byte-identical static files. **Save 14/protocol 17 are current**; deploy the matching server and web build together. Synthetic pack checks do not establish real optional-suite acceptance.

**1 December 2026 — P7-33:** [City distribution checks](web-parity-city-delivery.md) verify clean default amd64/arm64 packaging with the city content, ephemeral bundled/source/prepared registration and byte-identical static files. **Save11/protocol13 are current**; deploy the matching server and web build together. Synthetic pack checks do not establish real optional-suite acceptance. The P6-27 note below is historical.

**11 November 2026 — P6-27:** [Current station distribution checks](web-parity-station-delivery.md) verify clean default image packaging and ephemeral bundled/source/prepared registration. Save10/protocol9 are current. Synthetic pack checks do not establish real optional-suite acceptance; earlier versioned evidence below is historical.

**Owner policy update — 22 October 2026:** [prototype Save 1 support is retired](web-parity-runtime-policy.md). Unsupported inputs report an error and preserve the current world/files; automatic and manual prototype writes are disabled. Earlier Save 1 compatibility/continuation statements below are historical and superseded. P1-01c now supports [canonical spatial Save 2](web-parity-reference-world.md). A rejected startup checkpoint disables automatic/shutdown overwrites for that process; named-slot/download saves remain available. Earlier movement/train/save-version evidence below remains historical. Docker execution was not rerun for this slice.

Deploy one authoritative world with multiple participants and one save-directory writer.
See the [multiplayer operation guide](web-multiplayer-operation.md) for participant
credentials, owner/operator/observer permissions and train leases.
The original deployment measurements below predate this multiplayer milestone.
The [Compose configuration](../deploy/compose.yaml) runs a Linux x64 .NET service
serving the release static client, Caddy for one HTTPS/WSS origin, and named
persistent save and TLS volumes. Production runs neither Deno nor Node.

Run all commands from the repository root. Building the image requires Docker
with Compose; local validation also needs the .NET SDK, Deno and Python versions
described in [the web README](../README.web.md#prerequisites-and-checks).

## Build and transfer

From the repository root, with Docker Desktop or Linux Docker Engine/Compose:

```sh
./scripts/build-web-release.sh
cat tmp/release/SHA256SUMS
```

The build pins base-image digests, .NET SDK 10.0.402, Deno 2.9.8 and frozen
frontend/backend dependency locks. Native build stages produce portable managed
assemblies; the final image targets `linux/amd64`. On an ARM Mac, Docker's x64
emulation must be enabled. The final runtime is .NET/ASP.NET Core 10.0.13,
unprivileged UID/GID 1654, HTTP port 8080, static root `/app/wwwroot`, saves
`/data/saves`. The image contains asset notices and the GPL license copy.

Outputs under `tmp/release/`:

| Artifact | Use |
| --- | --- |
| `freetrain-online-linux-x64.tar.gz` | `docker load` image archive, tagged `freetrain-online:prototype` |
| `freetrain-online-static.tar.gz` | Exact `/app/wwwroot` from that same image; no frontend runtime needed |
| `image.json`, `SHA256SUMS` | Image metadata and transfer checksums |
| `static/` | Extracted matching static files for inspection |

The SDK/runtime/frontend image digests are fixed in
[`deploy/Dockerfile`](../deploy/Dockerfile); the proxy digest is fixed in Compose.
Debian's build-only Python installation uses the configured package repositories;
byte-identical image rebuilds are not
claimed. Rebuild deliberately when updating security patches. Keep the prior
image and save backup for rollback. The archives are local artifacts, not a
published registry release.

On another host, copy the archive/checksums and the `deploy/` directory, verify
the hashes in their archive directory, then load:

```sh
sha256sum -c SHA256SUMS
gzip -dc freetrain-online-linux-x64.tar.gz | docker load
```

On macOS, use `shasum -a 256 -c SHA256SUMS` for verification.

Use a release-specific tag or registry digest for a hosted rollout rather than
overwriting the only retained image. Set `FREETRAIN_ONLINE_IMAGE` in `deploy/.env`.

## Local HTTPS/WSS

```sh
cp deploy/env.example deploy/.env
```

Replace the example key with a long random key, e.g. output from
`openssl rand -hex 32`. Keep `deploy/.env` private (it is ignored). Run:

```sh
docker compose --env-file deploy/.env -p freetrain-online -f deploy/compose.yaml up -d --no-build
docker compose --env-file deploy/.env -p freetrain-online -f deploy/compose.yaml logs --tail 50
```

Open `https://localhost:8443`, enter the operator key, and play. Local HTTP port
8080 redirects to that HTTPS port. Caddy uses a private CA for this local setup;
the browser must trust its root certificate to avoid a trust prompt. Export the
public certificate if needed (do not export the CA private key):

```sh
mkdir -p tmp
docker cp freetrain-online-proxy-1:/data/caddy/pki/authorities/local/root.crt tmp/freetrain-online-local-root.crt
curl --cacert tmp/freetrain-online-local-root.crt https://localhost:8443/health
```

The automated deployment check verifies CA trust and the `localhost` hostname
with an explicit Deno trust store. Its Chromium context bypasses browser trust
for this disposable private CA; this is not public certificate validation.

Compose reserves `172.30.70.0/28`; backend `.2`, proxy `.3`. If it conflicts with
another local network, update the subnet, both addresses and
`FreeTrainOnline__TrustedProxy` together. Only one stack using that subnet can run at
a time. The game has no host-published port. Forwarded scheme/client headers
are accepted only from the configured adjacent proxy; host/origin checks and
secure cookies operate on the HTTPS origin. Keep the internal backend port
inaccessible to public clients.

## Controlled public Linux host

On a single persistent Linux x64 machine, install Docker/Compose, transfer/load
the image and deploy configuration, point the intended DNS hostname at the
machine, and set these values in `deploy/.env`:

```dotenv
FREETRAIN_ONLINE_SITE=game.example.org
FREETRAIN_ONLINE_TLS=operator@example.org
FREETRAIN_ONLINE_BIND=0.0.0.0
FREETRAIN_ONLINE_HTTP_PORT=80
FREETRAIN_ONLINE_HTTPS_PORT=443
```

Replace the example hostname/email/key with actual values. Allow inbound TCP
80/443 for HTTP redirect, ACME and HTTPS/WSS. Caddy uses the email form of `tls`
for a publicly issued certificate; preserve its volumes through deployment.
Verify public DNS, certificate issuance, browser trust, firewall access,
persistent storage, HTTPS/WSS from an external client, host restart and an
independent backup restore on the target host. Local emulation checks cover
the container workflow; record host-specific validation separately.

## Configuration and readiness

| Setting | Meaning |
| --- | --- |
| `FREETRAIN_ONLINE_OPERATOR_SECRET` | Compose injects server-only operator key; never put it in a bundle or URL |
| `FREETRAIN_ONLINE_IMAGE` | Matched server/static image; default `freetrain-online:prototype` |
| `FREETRAIN_ONLINE_SAVE_VOLUME` | Optional existing/new named save volume; default `<project>_saves` |
| `FREETRAIN_ONLINE_CHECKPOINT_INTERVAL` | Default `00:00:30`; supported range one second to five minutes |
| `FREETRAIN_ONLINE_SITE`, `FREETRAIN_ONLINE_TLS` | Hostname and private-CA `internal` or public-certificate email |
| `FREETRAIN_ONLINE_BIND`, `FREETRAIN_ONLINE_HTTP_PORT`, `FREETRAIN_ONLINE_HTTPS_PORT` | Host binding and public ports |
| `FreeTrainOnline__Network__<Property>` | Optional backend lifecycle/queue settings defined in [NetworkOptions](../src/FreeTrain.Online.Server/NetworkSession.cs) |

`GET /health` is unauthenticated: 200 with `status: ok`, stage and protocol
version after the service has initialized its world. It returns 503 with
`status: degraded` and `checkpointError` after an automatic checkpoint fails:
`saveTooLarge` when the world no longer fits the save bounds, otherwise
`checkpointFailed`. A failed checkpoint never stops the server: the game keeps
running in memory, the previous `checkpoint.json` is kept, the failure is logged
(the stack when the outcome changes, one line per repeat) and connected players
see it in the news ticker; the next successful checkpoint clears it. An occupied save-directory lease prevents startup. If startup
rejects a checkpoint, the server discards it, starts a fresh world and exposes
the reason in the Saves panel and `/api/saves/status`. The proxy can return 502 while the game
starts; readiness means the proxied health endpoint returns 200. Compose starts
the dependencies but does not itself gate traffic on a healthcheck; monitor the
endpoint and logs externally. A healthy process is not a substitute for a
recent external backup.

The game is limited to 2 CPUs/512 MiB; proxy 128 MiB. These are prototype caps,
not capacity guarantees. The game root filesystem is read-only, `/tmp` is
temporary, and the save directory is the writable persistent mount. Only one
process may own a save directory. Never run replicas against that directory.

Protocol 20, the active world's content version, and canonical Save 16 are
independent compatibility identifiers. Update the service and its static client together;
incompatible bootstraps/sockets return 426. HTML and assets without content
hashes revalidate; hashed Vite JS/CSS can be immutable. No service worker caches
an obsolete client. Reload after an update. Restart invalidates credentials and
command receipts; sign in again and review state before retrying an uncertain
operation. Camera/layout preferences remain browser-local.

## Transfer and storage limits

| Operation | Limit |
| --- | --- |
| ExAV upload (`.ftgd` binary or `.ftgt` SOAP) | 64 MiB per file for analysis and confirmation. The reader also bounds object counts, array sizes and nesting. |
| Save 16 JSON upload | 256 MiB per request for validation, confirmed upload or content rebind. |
| Full live snapshot | 256 MiB serialized payload. Payloads over 256 KiB or with more than 4,096 terrain cells use 48 KiB raw chunks with a SHA-256 integrity check and a 30-second browser assembly window. The incremental delta limit is 16 MiB. |
| Download or named slot | 256 MiB per Save 16 JSON document. The server provides three named slots. |
| Automatic or explicit checkpoint | One rotating `checkpoint.json`, with the same 256 MiB per-file limit. The writer flushes a temporary file before replacing the previous checkpoint. Allow space for both copies during a write. |

These are transfer and storage ceilings. Import, decompression of packed world
data, and save validation also require working memory. The default Compose
memory cap above is a separate constraint.
See the [legacy reader limits](web-parity-legacy-import-reader.md),
[wire limits](../src/FreeTrain.Online.Contracts/WireContracts.cs) and
[save storage implementation](../src/FreeTrain.Online.Persistence/SaveStorage.cs).

## Back up and stop/redeploy

Prefer the browser's **Download save** for an independent, consistent JSON
backup while playing. It captures through the host queue, without credentials.
Copy it outside this repository/container/host and retain dated backups. An
authenticated CLI can exchange the key with `/api/access`, retain its cookie,
and GET `/api/saves/download`; protect cookie/key files and avoid putting the
key in command history or access logs.

To back up checkpoint plus all manual slots, stop the sole writer cleanly,
then archive the named volume using the release image:

```sh
docker compose --env-file deploy/.env -p freetrain-online -f deploy/compose.yaml stop game
mkdir -p tmp/backups
docker run --rm --user 0 --entrypoint sh \
  -v freetrain-online_saves:/saves:ro \
  --mount "type=bind,src=$PWD/tmp/backups,dst=/backup" \
  freetrain-online:prototype -c 'tar -czf /backup/freetrain-online-volume.tar.gz -C /saves .'
```

Replace `freetrain-online_saves` if using a custom project/volume. Copy the archive to
independent storage, verify it, and start the game again or load the new image
and run Compose `up -d --no-build`. Keep the same save volume and allow the
20-second shutdown grace. A normal stop pauses and writes a final checkpoint,
including when an operator WebSocket remains open. Startup restores paused,
with a fresh server incarnation/epoch; credentials must be exchanged again.

Automatic checkpoints run every 30 seconds by default, after load/disconnect,
and at graceful shutdown. Checkpoints are transient: a checkpoint that fails to load
at startup is deleted, and fresh checkpointing remains enabled. Named saves are
preserved. An abrupt crash can lose all changes since the last
successful checkpoint; repeated disk-write failures can make that window
longer. HTTP/WS acknowledgement means committed in memory, not crash-durable.
Do not use `docker compose down --volumes` for a real deployment.

## Restore and rollback

Stop the writer before touching its files. If you suspect checkpoint corruption,
copy the file for diagnosis before the next start. Keep the original backup
and restore a copy into a fresh volume:

```sh
docker volume create freetrain-online_restored
docker run --rm --user 0 --entrypoint sh \
  -v freetrain-online_restored:/data/saves \
  --mount "type=bind,src=$PWD/tmp/backups/backup.json,dst=/backup.json,readonly" \
  freetrain-online:prototype -c 'cp /backup.json /data/saves/checkpoint.json && chown -R 1654:1654 /data/saves'
```

Here `backup.json` is an independent downloaded Save 16 JSON file. For a full
volume archive, extract it into the empty volume instead, then set ownership.
Set `FREETRAIN_ONLINE_SAVE_VOLUME=freetrain-online_restored` in `deploy/.env`, start the
stack, require healthy startup, sign in, and confirm paused state, station name,
cash, train and manual slots before retiring the old volume. If it fails, stop
and retain both copies; inspect logs/version compatibility. A second writer
must never start on the original directory during this exercise.

To restore through the running game, sign in as Owner, open **Saves**, choose
**Upload save**, and confirm replacement after validation. If a Save 16 file
was written against a different catalog, review the changed-content check before
confirming. Missing referenced IDs or failed admission block the load. The game
opens a restored world paused. For pack errors, ExAV reports and offline import,
see the [save compatibility and plugin authoring guide](web-save-content-compatibility.md).

For code rollback, stop the game, select the retained prior image together with
a compatible backup, then start and verify. Arbitrary backwards save migration
is not implemented; older images must not overwrite a newer unsupported save.

## Repeat validation

```sh
./scripts/check-web-prototype.sh
deno task --cwd web install:browser
FREETRAIN_ONLINE_TEST_SERVER_PORT=5182 FREETRAIN_ONLINE_TEST_WEB_PORT=4182 \
  deno task --cwd web test:browser
./scripts/build-web-release.sh
deno task --cwd web test:deployment
deno task --cwd web profile
dotnet src/FreeTrain.Online.Server/bin/Release/net10.0/FreeTrain.Online.Server.dll --headless-profile
```

These commands use Playwright's default browser cache. If you use a custom
cache, set `PLAYWRIGHT_BROWSERS_PATH` consistently for installation and checks.
`test:deployment` exclusively owns the `freetrain-online-stage7-check` Compose
project/volumes, uses ports 8080/8443 and the
documented subnet, and removes those test resources afterward. Never attach
production data to that project. Its temporary access key is random and stays
out of saved evidence. `profile` chooses unused loopback ports and temporary save
data; the renderer stress artifact is built only into `tmp/web-profile`, not the
shipping `web/dist`. Deployment/profiling evidence goes in `tmp/`; browser
regression captures go in `web/test-results/`.

The browser commands above exercise Chromium. Validate other supported browser
and OS combinations separately before claiming coverage for those targets.
