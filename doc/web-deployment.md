# FreeTrain Online deployment and recovery

Current formats: **Save 16, protocol 20**. Deploy the matching server and web build
together. For Google Cloud, start with the [Google Cloud deployment](#google-cloud-deployment)
at the end of this guide.

Deploy one authoritative world with multiple participants and one save-directory writer.
See the [multiplayer operation guide](web-multiplayer-operation.md) for participant
credentials, owner/operator/observer permissions and train leases.
The [Compose configuration](../deploy/compose.yaml) runs a Linux x64 .NET service
serving the release static client, Caddy for one HTTPS/WSS origin, and named
persistent save and TLS volumes. Production runs neither Deno nor Node.

Run all commands from the repository root. Building the image locally requires Docker
with Compose; local validation also needs the .NET SDK, Deno and Python versions
described in [the web README](../README.web.md#prerequisites-and-checks). Deploying
published images from GitHub Container Registry (GHCR) requires only Docker with
Compose on the host.

## Container packages and channels (GHCR)

GitHub Actions builds, verifies and publishes `linux/amd64` container packages to
GitHub Container Registry under `FreeTrain-Online`:

| Package | Repository | Contents |
| --- | --- | --- |
| `ghcr.io/freetrain-online/freetrain` | `FreeTrain-Online/freetrain` | Server, bundled plugins and static web client |
| `ghcr.io/freetrain-online/additionalpluginset` | `FreeTrain-Online/AdditionalPluginSet` | Compiled optional plugin pack (`FROM scratch`, files only) |

Both repositories publish the same two release channels plus immutable commit tags:

| Channel | Mutable tag | Trigger | Additional immutable tags |
| --- | --- | --- | --- |
| Development | `:dev` | Every push to `main` (and manual `workflow_dispatch`) | `:sha-<12-char-sha>` |
| Stable | `:stable` | Version tag push (`v*`) / GitHub Release, or manual `workflow_dispatch` promotion | `:vX.Y.Z`, `:sha-<12-char-sha>` |

- **Verification before push:** `freetrain` runs `scripts/check-bundled-deployment.py`
  against the built image before pushing. `AdditionalPluginSet` compiles against the
  matching `FreeTrain-Online/freetrain` tag (for `v*` tags) or `main` (for `main`
  pushes), extracts the pack image via `docker cp`, and verifies it with
  `check-bundled-deployment.py --pack-dir` before pushing.
- **Promoting a tested build to `stable` without rebuilding:** run the **Publish container**
  (and **Publish pack container** in `AdditionalPluginSet`) workflow manually with
  `channel: stable`, `promote_source` set to a tested tag or digest (for example `dev`,
  `sha-abcdef123456`, or `sha256:...`), and an optional `release_tag` (for example `v1.0.0`).
  `docker buildx imagetools create` re-tags the exact existing manifest on GHCR.
- **Package visibility:** new GHCR packages under an organization default to private.
  After the first workflow push for each repository, set package visibility to **Public**
  in GitHub (**Package settings → Change visibility**) so hosts can pull without
  credentials.
- **Rebuilding the pack for engine updates:** the two workflows run independently. When a
  `freetrain` change updates the plugin preparation format or bundled catalog, trigger
  **Publish pack container** in `AdditionalPluginSet` (optionally setting `freetrain_ref`)
  so the pack image is recompiled against that engine revision.

## Build and transfer

From the repository root, with Docker Desktop or Linux Docker Engine/Compose:

```sh
./scripts/build-web-release.sh
cat tmp/release/SHA256SUMS
```

The build pins base-image digests, .NET SDK 10.0.405, Deno 2.9.8 and frozen
frontend/backend dependency locks. Native build stages produce portable managed
assemblies; the final image targets `linux/amd64`. On an ARM Mac, Docker's x64
emulation must be enabled. The final runtime is .NET/ASP.NET Core 10.0.16,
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

### Load the release on the host

Copy the image archive, `SHA256SUMS`, and the deployment files to the host. Create
`deploy/.env` and `deploy/players.env` there so local keys stay on your computer.
From the directory containing the archive, verify it before loading it:

```sh
sha256sum -c --ignore-missing SHA256SUMS && gzip -dc freetrain-online-linux-x64.tar.gz | docker load
```

`--ignore-missing` allows for the static archive, which the host does not need.
On macOS, use `shasum -a 256 -c --ignore-missing SHA256SUMS` for verification.
If your Docker installation requires `sudo`, use it for the Docker commands in this guide.

For a hosted rollout, give the image a release-specific tag so the previous tag
stays available for rollback:

```sh
RELEASE=$(date -u +%Y%m%dT%H%M%SZ)
docker tag freetrain-online:prototype "freetrain-online:$RELEASE"
```

Set `FREETRAIN_ONLINE_IMAGE` in `deploy/.env` to that tag or to a registry digest.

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

On a single persistent Linux x64 machine, install Docker/Compose,
[transfer and load the release](#load-the-release-on-the-host), and point the DNS
hostname at the machine. For a new deployment, create the environment files
from the directory containing `deploy/`:

```sh
umask 077
cp deploy/env.example deploy/.env
cp deploy/players.env.example deploy/players.env
openssl rand -hex 32   # one for the owner and one for each player
```

Set the owner key, the release image tag, and the settings for the host's
[server size](#server-sizes) in `deploy/.env`, along with these public settings:

```dotenv
FREETRAIN_ONLINE_SITE=game.example.org
FREETRAIN_ONLINE_TLS=operator@example.org
FREETRAIN_ONLINE_BIND=0.0.0.0
FREETRAIN_ONLINE_HTTP_PORT=80
FREETRAIN_ONLINE_HTTPS_PORT=443
```

Use your hostname and email, and configure the [invited player keys](#invited-players)
in `deploy/players.env`. Allow inbound TCP 80/443 for HTTP redirect, ACME and
HTTPS/WSS. Caddy uses the email form of `tls` for a publicly issued certificate.
Preserve its volumes through deployment.

Start the stack and inspect its logs. Use the same Compose shorthand for upgrades
and restores. If Docker needs root access, put `sudo` before `docker` in the function.
If you installed an [optional pack](#optional-packs), add its Compose file to the function.

```sh
compose() { docker compose --env-file deploy/.env -p freetrain-online -f deploy/compose.yaml "$@"; }
compose up -d --no-build
compose logs --tail 50
```

From another computer, run `curl https://game.example.org/health` and confirm it
reports `"status":"ok"` with a trusted certificate. Verify public DNS, firewall
access, and HTTPS/WSS by signing in as owner and as an invited player. Verify
persistent storage after a host restart and test an independent backup restore
on the target host. Record those host checks separately from local emulation results.

## Configuration and readiness

| Setting | Meaning |
| --- | --- |
| `FREETRAIN_ONLINE_OPERATOR_SECRET` | Compose injects server-only operator key; never put it in a bundle or URL |
| `FREETRAIN_ONLINE_IMAGE` | Matched server/static image; default `freetrain-online:prototype` (pinned to a GHCR `@sha256:...` digest by `deploy/deploy.sh`) |
| `FREETRAIN_ONLINE_CHANNEL` | GHCR channel for `deploy/deploy.sh`: `stable` (default) or `dev` |
| `FREETRAIN_ONLINE_REGISTRY_IMAGE` | GHCR game repository; default `ghcr.io/freetrain-online/freetrain` |
| `FREETRAIN_ONLINE_ADDITIONAL_PACK_ENABLED` | Set `true` so `deploy/deploy.sh` pulls, extracts and mounts AdditionalPluginSet; default `false` |
| `FREETRAIN_ONLINE_ADDITIONAL_PACK_IMAGE` | GHCR pack repository; default `ghcr.io/freetrain-online/additionalpluginset` |
| `FREETRAIN_ONLINE_ADDITIONAL_PACK_ROOT` | Parent directory for digest-versioned extracted packs; default `/var/lib/freetrain-online/additional-packs` |
| `FREETRAIN_ONLINE_ADDITIONAL_PACK_HASH` | SHA-256 of the pack's `prepared-pack.json`, recorded by `deploy/deploy.sh`. The game refuses to start with any other pack; empty (default) means no check. See [Pack check](#pack-check) |
| `FREETRAIN_ONLINE_SAVE_VOLUME` | Optional existing/new named save volume; default `<project>_saves` |
| `FREETRAIN_ONLINE_CHECKPOINT_INTERVAL` | Default `00:00:30`; supported range one second to five minutes |
| `FREETRAIN_ONLINE_SITE`, `FREETRAIN_ONLINE_TLS` | Hostname and private-CA `internal` or public-certificate email |
| `FREETRAIN_ONLINE_BIND`, `FREETRAIN_ONLINE_HTTP_PORT`, `FREETRAIN_ONLINE_HTTPS_PORT` | Host binding and public ports |
| `FREETRAIN_ONLINE_MEMORY` | Game container memory; default `3200m` |
| `FREETRAIN_ONLINE_MAXIMUM_MAP_CELLS` | Largest map (width × length) that can be created, uploaded, imported or loaded; 65,536 to 1,700,000, default 1,700,000 |
| `FREETRAIN_ONLINE_MAXIMUM_FOREST_CELLS` | Most forest cells a newly generated map may ask for; default 400,000. Existing saves and planting during play are not limited |
| `FREETRAIN_ONLINE_STARTUP_WIDTH`, `FREETRAIN_ONLINE_STARTUP_HEIGHT` | Map generated when there is no checkpoint; default 400 × 600 |
| `deploy/players.env` | Keys of [invited players](#invited-players) |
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

The game is limited to 2 CPUs and `FREETRAIN_ONLINE_MEMORY` (see [Server sizes](#server-sizes)),
the proxy to 128 MiB. Container logs rotate at 5 files of 10 MB each. The game root filesystem is read-only, `/tmp` is
temporary, and the save directory is the writable persistent mount. Only one
process may own a save directory. Never run replicas against that directory.

Protocol 20, the active world's content version, and canonical Save 16 are
independent compatibility identifiers. Update the service and its static client together;
incompatible bootstraps/sockets return 426. HTML and assets without content
hashes revalidate; hashed Vite JS/CSS can be immutable. No service worker caches
an obsolete client. Reload after an update. Restart invalidates credentials and
command receipts; sign in again and review state before retrying an uncertain
operation. Camera/layout preferences remain browser-local.

## Server sizes

Memory depends on the map: mostly on how many cells hold forest or a slope, less on its
area. Replacing a world needs room for the old and the new one together. Choose the
settings for the machine's memory:

| Machine memory | `FREETRAIN_ONLINE_MEMORY` | `..._MAXIMUM_MAP_CELLS` | `..._MAXIMUM_FOREST_CELLS` | Allows |
| --- | --- | --- | --- | --- |
| 8 GB | `6500m` | `1700000` | `1700000` | Every map, up to 90% forest |
| 4 GB (default) | `3200m` | `1700000` | `400000` | Every map size; at 1500 × 1090 up to 24% forest, 90% up to about 660 × 660 |
| 2 GB | `1400m` | `490000` | `120000` | Up to 700 × 700 with 24% forest; 90% up to about 360 × 360 |

Measured on 25 December 2026 with four clients, two CPUs, a hilly generated map at each
limit and three reloads of that map (peak container memory): 8 GB 4.9 GB (one run), 4 GB
2.4 GB (two runs), 2 GB 1.1 GB (two runs). Imported real cities need less: a 1500 × 1090
city peaked at 0.65 GB inside the 2 GB settings' `1400m`, so a 2 GB server can raise the
map limit to load a particular city. Try that on a copy first. Generated hilly maps of
that size do not fit there, even with little forest.

Two limits remain the operator's to watch: players can plant forest beyond the generator's
limit, and uploads are limited by map size only. If the game runs out of memory, the
request fails and the world keeps running; when that happens, use the next size.

**A checkpoint larger than the map limit stops the server at startup** and is kept
unchanged. Raise the limit again, or move `checkpoint.json` away to start a new world.

## Invited players

The owner signs in with `FREETRAIN_ONLINE_OPERATOR_SECRET`. For everyone else, copy
[`deploy/players.env.example`](../deploy/players.env.example) to `deploy/players.env` and
give each person their own id, role and random key. Two people cannot share a key: a key
is one player with one connection. Nobody can see or change the world without a key.

To add or remove people, edit the file and run Compose `up -d --no-build`. That restarts
the game: it saves first, comes back paused, and everybody signs in again with their key.
Roles are described in the [multiplayer operation guide](web-multiplayer-operation.md).
The server refuses to start with the example keys, and allows ten sign-in attempts per
minute from one address.

## Optional packs

The game image contains the bundled plugins only. AdditionalPluginSet is published as a
separate compiled container package (`ghcr.io/freetrain-online/additionalpluginset:stable`
and `:dev`), or can be built locally into a second image that holds nothing but the
prepared pack, then extracted to a read-only host directory mounted into the game; no
extra container runs.

With [GHCR deployment](#google-cloud-deployment), set
`FREETRAIN_ONLINE_ADDITIONAL_PACK_ENABLED=true` in `deploy/.env` and let
[`deploy/deploy.sh`](../deploy/deploy.sh) pull the matching channel image, extract it
atomically to `/var/lib/freetrain-online/additional-packs/<digest>`, and include
`deploy/compose.additional-plugins.yaml` automatically.

To build the pack locally instead, run from the same commit as the game image with a copy
of [AdditionalPluginSet](https://github.com/FreeTrain-Online/AdditionalPluginSet):

```sh
./scripts/build-pack-image.sh ../AdditionalPluginSet freetrain-pack-additional:prototype
./scripts/check-bundled-deployment.py --pack freetrain-pack-additional:prototype
```

The script writes `tmp/release/freetrain-pack-additional-prototype.tar.gz` (76 MB; about
700 MB when loaded) and a `.sha256` file. On the server, verify and load the archive, then
extract its compiled files to a host directory readable by the unprivileged game user (UID 1654):

```sh
sha256sum -c freetrain-pack-additional-prototype.tar.gz.sha256
gzip -dc freetrain-pack-additional-prototype.tar.gz | sudo docker load
sudo mkdir -p /var/lib/freetrain-online/additional-pack
sudo chmod 755 /var/lib/freetrain-online
sudo docker create --name pack-extract freetrain-pack-additional:prototype /ignored
sudo docker cp pack-extract:/. /var/lib/freetrain-online/additional-pack/
sudo docker rm pack-extract
sudo chmod -R a+rX /var/lib/freetrain-online/additional-pack
```

Set `FREETRAIN_ONLINE_ADDITIONAL_PACK_DIR` in `deploy/.env` if you extract to a different or
dated directory (default `/var/lib/freetrain-online/additional-pack`), and add
`-f deploy/compose.additional-plugins.yaml` after `-f deploy/compose.yaml` in every Compose command.
For each new game release, rebuild the pack and extract it to a fresh directory.
Keep the previous pack directory for rollback.

### Pack check

Every pack lists the hashes of its own files, so the game notices a damaged or incomplete pack
without any setting. It cannot tell that a complete pack is not the one you meant to deploy.
`FREETRAIN_ONLINE_ADDITIONAL_PACK_HASH` closes that gap: with it set, the game refuses to start
with a different pack, and the error names both hashes.

`deploy/deploy.sh` reads the hash from the pulled image and records it in `deploy/.env` on every
deploy and rollback. If you extract a pack yourself, set it by hand, and change it whenever you
change the pack:

```sh
sha256sum /var/lib/freetrain-online/additional-pack/prepared-pack.json
```

Without Compose, the setting is `FreeTrainOnline__ExpectedPackHashes__0` (`__1` and so on for more
packs). The list must name every optional pack. Plugin hot reload is off while it is set.

- The pack must be compiled beforehand: compiling needs about 3.2 GB of memory and fails
  inside a 4 GB server's game container. Compiled, it starts in about 8 seconds and adds
  up to 0.8 GB to the memory peak at startup.
- **Adding it is hard to undo:** a save made with the pack needs the pack to load again.
  Back up first.
- Compose mounts the extracted host directory read-only rather than using a `type: image`
  volume mount. Docker's `type: image` mounts hit
  [moby/moby#53931](https://github.com/moby/moby/issues/53931) after a Docker daemon restart or
  host reboot, leaving an empty `0700` stub directory that fails with `Permission denied` for
  UID 1654. (`check-bundled-deployment.py --pack` still uses `--mount type=image` for its
  one-shot local verification container.)
- The pack may be published with FreeTrain (owner's statement, 25 December 2026).
  **Do not package MelodySet or load it on a hosted server:** its recordings belong to
  Japanese railway companies. People can use it locally with their own copy of the game.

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

[`deploy/backup.sh`](../deploy/backup.sh) archives the checkpoint and the manual slots
**while the game runs**, and can copy the archive to a Cloud Storage bucket. Run it on a
schedule; the archive holds the last checkpoint, at most 30 seconds old by default.

| Setting | Meaning |
| --- | --- |
| `FREETRAIN_ONLINE_BACKUP_DIRECTORY` | Local archives; default `/var/backups/freetrain-online` |
| `FREETRAIN_ONLINE_BACKUP_KEEP` | Newest local archives to keep; default 14 |
| `FREETRAIN_ONLINE_BACKUP_BUCKET` | Optional `gs://...` destination |
| `FREETRAIN_ONLINE_PROJECT` | Compose project; default `freetrain-online` |

To archive the volume by hand instead, stop the sole writer cleanly first:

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
60-second shutdown grace. A normal stop pauses and writes a final checkpoint,
including when an operator WebSocket remains open. Startup restores paused,
with a fresh server incarnation/epoch; credentials must be exchanged again.

Automatic checkpoints run every 30 seconds by default, after load/disconnect,
and at graceful shutdown. Checkpoints are transient: a checkpoint that fails to load
at startup is deleted, and fresh checkpointing remains enabled. Named saves are
preserved. An abrupt crash can lose all changes since the last
successful checkpoint; repeated disk-write failures can make that window
longer. HTTP/WS acknowledgement means committed in memory, not crash-durable.
Do not use `docker compose down --volumes` for a real deployment.

## Upgrade the release

1. [Validate the new release](#release-checks) and copy its artifacts to the host.
2. Run `deploy/backup.sh` and retain the archive with the previous image tag.
   Use `sudo` if required for Docker or the backup directory.
3. [Load and tag the new image](#load-the-release-on-the-host). If using an
   [optional pack](#optional-packs), extract the new pack to a fresh directory.
4. Set `FREETRAIN_ONLINE_IMAGE` and, if used, `FREETRAIN_ONLINE_ADDITIONAL_PACK_DIR`
   in `deploy/.env`. Run `compose up -d --no-build` with the
   [public host configuration](#controlled-public-linux-host). The game saves,
   restarts and comes back paused. Players sign in again.
5. Check `/health`, sign in, and verify the city before retiring the previous release.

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

Here `backup.json` is an independent downloaded Save 16 JSON file. To restore a
`backup.sh` archive into the empty volume instead:

```sh
docker run --rm --user 0 --entrypoint sh \
  -v freetrain-online_restored:/data/saves \
  --mount "type=bind,src=/var/backups/freetrain-online,dst=/backup,readonly" \
  freetrain-online:prototype -c 'tar -xzf /backup/saves-<time>.tar.gz -C /data/saves && chown -R 1654:1654 /data/saves'
```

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

For code rollback, stop the game, select the prior image and its matching pack
directory if used, then restore the compatible pre-upgrade backup into a fresh
volume. Start and verify the restored game before retiring the upgraded volume.

## Repeat validation

Install Chromium for the local browser and deployment checks.

```sh
deno task --cwd web install:browser
```

### Release checks

Run these checks before transferring a release. If needed, install Chromium
as described under [Repeat validation](#repeat-validation).

```sh
./scripts/check-web-prototype.sh
./scripts/build-web-release.sh
deno task --cwd web test:deployment
./scripts/check-bundled-deployment.py
```

### Browser regression checks

```sh
FREETRAIN_ONLINE_TEST_SERVER_PORT=5182 FREETRAIN_ONLINE_TEST_WEB_PORT=4182 \
  deno task --cwd web test:browser
```

These commands use Playwright's default browser cache. If you use a custom
cache, set `PLAYWRIGHT_BROWSERS_PATH` consistently for installation and checks.
`test:deployment` exclusively owns the `freetrain-online-stage7-check` Compose
project/volumes, uses ports 8080/8443 and the
documented subnet, and removes those test resources afterward. Never attach
production data to that project. Its temporary access key is random and stays
out of saved evidence. `check-bundled-deployment.py` starts the image with no optional
packs and compares every served content file with the catalog. For frame pacing, see
`profile:zoom` in [the web README](../README.web.md#mixed-world-frame-pacing).
Deployment evidence goes in `tmp/`; browser
regression captures go in `web/test-results/`.

The browser commands above exercise Chromium. Validate other supported browser
and OS combinations separately before claiming coverage for those targets.

## Google Cloud deployment

One Compute Engine VM runs the game and its HTTPS proxy with Docker Compose.
Only invited people with an access key can play.

Use Compute Engine for the long-lived game process and connections. Cloud Run
[ends WebSocket connections after at most 60 minutes](https://docs.cloud.google.com/run/docs/triggering/websockets).

Two deployment models share the same VM, firewall, backup and monitoring setup:

- **GHCR container pull (recommended):** the VM pulls signed-off `:stable` or `:dev`
  images directly from `ghcr.io/freetrain-online/freetrain` (and optionally
  `ghcr.io/freetrain-online/additionalpluginset`) using [`deploy/deploy.sh`](../deploy/deploy.sh).
  No local Docker build or large archive upload is needed.
- **Local archive transfer:** build release archives locally and copy them over IAP for
  offline testing or unpushed commits.

**Status as of 25 December 2026.** The image, Compose stack, backup and restore
have been tested locally. The first deployment still needs to verify the Google Cloud steps.

### 1. Choose the size

| Machine type | Memory | Settings to use |
| --- | --- | --- |
| `e2-standard-2` | 8 GB | 8 GB row of [Server sizes](#server-sizes) |
| `e2-medium` | 4 GB | 4 GB row (default) |
| `e2-small` | 2 GB | 2 GB row |

The game used 3–12% of one CPU core at normal speed with four clients. Memory decides the
size. See [current prices](https://cloud.google.com/products/compute/pricing/general-purpose).
The machine type can be changed later while the VM is stopped.

### 2. Create the resources

You need a project with billing, the [gcloud CLI](https://docs.cloud.google.com/sdk/docs/install)
on your computer, and a DNS name you control. Set these values for your deployment.

```sh
PROJECT=my-project REGION=europe-north1 ZONE=europe-north1-a
BUCKET=my-freetrain-backups   # globally unique
gcloud config set project "$PROJECT"
gcloud services enable compute.googleapis.com iap.googleapis.com monitoring.googleapis.com storage.googleapis.com
```

Create a separate network so that only the web ports are public. SSH is reachable
through Google's Identity-Aware Proxy (`35.235.240.0/20`).

```sh
gcloud compute networks create freetrain --subnet-mode=auto
gcloud compute firewall-rules create freetrain-web --network=freetrain --allow=tcp:80,tcp:443 --target-tags=freetrain
gcloud compute firewall-rules create freetrain-ssh --network=freetrain --allow=tcp:22 --source-ranges=35.235.240.0/20 --target-tags=freetrain
gcloud compute addresses create freetrain --region="$REGION"
gcloud compute addresses describe freetrain --region="$REGION" --format='value(address)'
```

Point the DNS name's A record at that address for certificate issuance.

Create a backup bucket. Give the VM's service account permission to add and read
backups. The bucket's lifecycle rule removes old backups.

```sh
gcloud storage buckets create "gs://$BUCKET" --location="$REGION" --uniform-bucket-level-access --public-access-prevention
cat > lifecycle.json <<'JSON'
{"rule": [{"action": {"type": "Delete"}, "condition": {"age": 60}}]}
JSON
gcloud storage buckets update "gs://$BUCKET" --lifecycle-file=lifecycle.json
gcloud iam service-accounts create freetrain-vm
for role in objectCreator objectViewer; do
  gcloud storage buckets add-iam-policy-binding "gs://$BUCKET" \
    --member="serviceAccount:freetrain-vm@$PROJECT.iam.gserviceaccount.com" --role="roles/storage.$role"
done
```

Create the VM with daily disk snapshots in addition to the save backups. Use the
machine type selected in step 1 in place of `e2-medium` if needed.

```sh
gcloud compute instances create freetrain --zone="$ZONE" --machine-type=e2-medium \
  --network=freetrain --address=freetrain --tags=freetrain \
  --image-family=debian-13 --image-project=debian-cloud \
  --boot-disk-size=30GB --boot-disk-type=pd-balanced \
  --service-account="freetrain-vm@$PROJECT.iam.gserviceaccount.com" --scopes=cloud-platform \
  --shielded-secure-boot --deletion-protection
gcloud compute resource-policies create snapshot-schedule freetrain-daily --region="$REGION" \
  --daily-schedule --start-time=03:00 --max-retention-days=7
gcloud compute disks add-resource-policies freetrain --zone="$ZONE" --resource-policies=freetrain-daily
```

### 3. Copy deployment files (or local archives)

#### Option A: GHCR container pull (recommended)

Copy only the Compose files and host scripts to the VM (no local build needed):

```sh
gcloud compute ssh freetrain --zone="$ZONE" --tunnel-through-iap --command='mkdir -p freetrain/deploy'
gcloud compute scp --zone="$ZONE" --tunnel-through-iap \
  deploy/compose.yaml deploy/compose.additional-plugins.yaml deploy/Caddyfile \
  deploy/env.example deploy/players.env.example deploy/backup.sh deploy/deploy.sh \
  freetrain:freetrain/deploy/
```

Ensure both GHCR packages (`ghcr.io/freetrain-online/freetrain` and, if used,
`ghcr.io/freetrain-online/additionalpluginset`) are published and set to **Public**
(see [Container packages and channels (GHCR)](#container-packages-and-channels-ghcr)).

#### Option B: Local build and archive transfer

Run the [release checks](#release-checks) on your computer. From the repository
root, copy the image, checksum manifest, and deployment files through IAP.

```sh
gcloud compute ssh freetrain --zone="$ZONE" --tunnel-through-iap --command='mkdir -p freetrain/deploy'
gcloud compute scp --zone="$ZONE" --tunnel-through-iap \
  tmp/release/freetrain-online-linux-x64.tar.gz tmp/release/SHA256SUMS freetrain:freetrain/
gcloud compute scp --zone="$ZONE" --tunnel-through-iap \
  deploy/compose.yaml deploy/compose.additional-plugins.yaml deploy/Caddyfile \
  deploy/env.example deploy/players.env.example deploy/backup.sh freetrain:freetrain/deploy/
```

If using AdditionalPluginSet, [build the pack](#optional-packs) and copy its
archive and `.sha256` file to `freetrain:freetrain/` as well.

### 4. Start the game

```sh
gcloud compute ssh freetrain --zone="$ZONE" --tunnel-through-iap
```

On the VM, install Docker using [Docker's Debian guide](https://docs.docker.com/engine/install/debian/).

#### Option A: GHCR container pull

From `~/freetrain`, create `deploy/.env` and `deploy/players.env` as described in
[Controlled public Linux host](#controlled-public-linux-host), using the DNS name from
step 2 and the size from step 1. Configure the GHCR channel and optional pack in
`deploy/.env`:

```dotenv
FREETRAIN_ONLINE_CHANNEL=stable                     # or dev
FREETRAIN_ONLINE_ADDITIONAL_PACK_ENABLED=true       # or false for bundled plugins only
FREETRAIN_ONLINE_BACKUP_BUCKET=gs://my-freetrain-backups
```

No `stable` image has been published yet; use `dev` until then.

Pull and start the stack:

```sh
chmod +x deploy/backup.sh deploy/deploy.sh
sudo ./deploy/deploy.sh deploy
sudo ./deploy/deploy.sh status
```

`deploy/deploy.sh` pulls `ghcr.io/freetrain-online/freetrain:<channel>` (and
`ghcr.io/freetrain-online/additionalpluginset:<channel>` when enabled), pins
`FREETRAIN_ONLINE_IMAGE` to the pulled `@sha256:...` digest, extracts the pack to a
digest-named read-only host directory under `/var/lib/freetrain-online/additional-packs/`,
starts Compose, and waits until `/health` reports `"status":"ok"`. Send each player their
key privately.

#### Option B: Local archive transfer

From `~/freetrain`, [verify, load and tag the release](#load-the-release-on-the-host)
using `sudo` for Docker. Extract the [optional pack](#optional-packs) if using it.
Follow the [public Linux host setup](#controlled-public-linux-host) with the DNS
name from step 2 and the size from step 1. Use `sudo docker` in the Compose
shorthand. Send each player their key privately.

### 5. Backups and monitoring

Install the [gcloud CLI](https://docs.cloud.google.com/sdk/docs/install) on the
VM for the scheduled upload. Replace `my-freetrain-backups` with the bucket from
step 2 and schedule an hourly backup on the VM. See [Back up and stop/redeploy](#back-up-and-stopredeploy)
for the backup script settings.

```sh
sudo tee /etc/cron.d/freetrain-backup <<CRON
SHELL=/bin/sh
PATH=/usr/sbin:/usr/bin:/sbin:/bin:/snap/bin
FREETRAIN_ONLINE_BACKUP_KEEP=48
FREETRAIN_ONLINE_BACKUP_BUCKET=gs://my-freetrain-backups
17 * * * * root $HOME/freetrain/deploy/backup.sh 2>&1 | logger -t freetrain-backup
CRON
sudo env FREETRAIN_ONLINE_BACKUP_BUCKET=gs://my-freetrain-backups "$HOME/freetrain/deploy/backup.sh"
```

The last command must print an archive name, and the file must be in the bucket. Later
runs are in `journalctl -t freetrain-backup`. Check weekly that new archives arrive.

Create an uptime check from your computer. `/health` answers with an error status when a
checkpoint fails as well as when the game is down.

```sh
gcloud monitoring uptime create freetrain --resource-type=uptime-url \
  --resource-labels=host=game.example.org,project_id="$PROJECT" --protocol=https --path=/health --period=5 --timeout=30
```

In the console, add an alert for that check with your email address (Monitoring → Uptime
checks → the check's menu → Add alert policy), and a budget alert (Billing → Budgets).
A budget alert does not stop spending.

Test a [restore](#restore-and-rollback) with an archive downloaded from the bucket,
on your computer or into a new volume on the VM.

### 6. Upgrade and roll back

#### Option A: GHCR container pull

On the VM, pull and deploy the latest image on the configured channel:

```sh
sudo ~/freetrain/deploy/deploy.sh deploy
```

Switch channels or deploy a specific version tag when needed:

```sh
sudo ~/freetrain/deploy/deploy.sh deploy --channel dev
sudo ~/freetrain/deploy/deploy.sh deploy --channel stable --tag v1.0.0
sudo ~/freetrain/deploy/deploy.sh deploy --channel stable --tag v1.0.0 --pack-tag v1.0.1
```

If the pulled digest matches the running release, `deploy.sh` exits without restarting the
game. Otherwise it runs `deploy/backup.sh`, records the previous image digest, pack
directory and backup archive in `deploy/.release-state.prev`, extracts any new pack into a
fresh directory, restarts Compose, and verifies `/health`.

To roll back to the previous pinned digest and matching pack directory:

```sh
sudo ~/freetrain/deploy/deploy.sh rollback
```

If the newer release wrote a save format or catalog that the previous release cannot load,
restore the recorded pre-upgrade backup into a fresh save volume during rollback (leaving
the upgraded volume untouched for diagnosis):

```sh
sudo ~/freetrain/deploy/deploy.sh rollback --restore-backup
```

Inspect logs or remove older extracted packs (keeping the active and rollback directories):

```sh
sudo ~/freetrain/deploy/deploy.sh compose logs --tail 50
sudo ~/freetrain/deploy/deploy.sh prune
```

#### Option B: Local archive transfer

Follow the [release upgrade procedure](#upgrade-the-release), using the IAP transfer
in [step 3](#3-copy-deployment-files-or-local-archives). To return to the previous
release, follow [Restore and rollback](#restore-and-rollback).

Update Debian and Docker monthly with `sudo apt update && sudo apt full-upgrade`, then
restart the VM. The game starts again by itself. Rebuild (or pull updated GHCR builds)
for security updates to .NET and Caddy. Their versions are pinned in `deploy/Dockerfile`
and `deploy/compose.yaml`.

### 7. Go-live checklist

- [ ] The site opens with a valid certificate, and `http://` redirects to `https://`.
- [ ] A browser without a key sees only the sign-in form.
- [ ] The owner and one invited player play together for an hour.
- [ ] After `sudo reboot` the same city is back, paused.
- [ ] A backup is in the bucket, and one has been restored.
- [ ] Stopping the game for ten minutes sends you an uptime alert.
- [ ] `gcloud compute firewall-rules list --filter=network:freetrain` shows only the two rules above.
