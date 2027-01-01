# FreeTrain Online deployment and recovery

Deploy one authoritative world with multiple participants and one save-directory writer.
See the [multiplayer operation guide](multiplayer-operation.md) for participant
credentials, owner/operator/observer permissions and train leases.
The [Compose configuration](../../deploy/compose.yaml) runs a Linux x64 .NET service
serving the release static client, Caddy for one HTTPS/WSS origin, and named
persistent save and TLS volumes. Production runs neither Deno nor Node.

Run all commands from the repository root. Building the image locally requires Docker
with Compose; local validation also needs the .NET SDK, Deno and Python versions
described in [the development guide](development.md#toolchain). Deploying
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
[`deploy/Dockerfile`](../../deploy/Dockerfile); the proxy digest is fixed in Compose.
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
| `FREETRAIN_ONLINE_MAXIMUM_SAVE_SLOTS` | Manual save slots the Owner can create, 1 to 1000; default 20. A lower limit keeps the slots already in use |
| `FREETRAIN_ONLINE_SITE`, `FREETRAIN_ONLINE_TLS` | Hostname and private-CA `internal` or public-certificate email |
| `FREETRAIN_ONLINE_BIND`, `FREETRAIN_ONLINE_HTTP_PORT`, `FREETRAIN_ONLINE_HTTPS_PORT` | Host binding and public ports |
| `FREETRAIN_ONLINE_MEMORY` | Game container memory; default `3200m` |
| `FREETRAIN_ONLINE_MAXIMUM_MAP_CELLS` | Largest map (width × length) that can be created, uploaded, imported or loaded; 65,536 to 1,700,000, default 1,700,000 |
| `FREETRAIN_ONLINE_MAXIMUM_FOREST_CELLS` | Most forest cells a newly generated map may ask for; default 400,000. Existing saves and planting during play are not limited |
| `FREETRAIN_ONLINE_LEGACY_IMPORT_BYTES` | Largest legacy save, unpacked, that a [staged import](save-content-compatibility.md#staged-imports) converts; default 512 MiB. No upload can exceed 256 MiB, so a larger save must arrive in a zip archive |
| `FREETRAIN_ONLINE_LEGACY_IMPORT_MEMORY_BYTES` | Managed memory its conversion may use, in bytes; see [Server sizes](#server-sizes). Default 1800 MiB in Compose |
| `FREETRAIN_ONLINE_STARTUP_WIDTH`, `FREETRAIN_ONLINE_STARTUP_HEIGHT` | Map generated when there is no checkpoint; default 400 × 600 |
| `deploy/players.env` | Keys of [invited players](#invited-players) |
| `FreeTrainOnline__AllowedOrigins__0` | Another web origin that may call the server, for a client hosted elsewhere. Number further ones `__1`, `__2`. Not needed when the server and client share one origin, as here |
| `FreeTrainOnline__Network__<Property>` | Optional backend lifecycle/queue settings defined in [NetworkOptions](../../src/FreeTrain.Online.Server/NetworkSession.cs) |

`GET /health` is unauthenticated: 200 with `status: ok`, stage and protocol
version after the service has initialized its world. It returns 503 with
`status: degraded` and `checkpointError` after an automatic checkpoint fails:
`saveTooLarge` when the world no longer fits the save bounds, otherwise
`checkpointFailed`. A failed checkpoint never stops the server: the game keeps
running in memory, the previous `checkpoint.json` is kept, the failure is logged
(the stack when the outcome changes, one line per repeat) and connected players
see it in the news ticker; the next successful checkpoint clears it. An occupied save-directory lease prevents startup. If startup
rejects a checkpoint, the server discards it, starts a fresh world and exposes
the reason in the Saves panel and `/api/saves/status`. This applies to damaged files and unsupported save formats. A good
game that this server cannot use [is kept and stops the server at startup](#checkpoint-kept-at-startup). The proxy can return 502 while the game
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
area. The live city leaves memory while another map is loaded or imported
([loading is exclusive](save-content-compatibility.md#staged-imports)); creating a new world still needs room
for both. Choose the settings for the machine's memory. The table is for maps with few objects;
a large city needs more, see [Large cities](#large-cities):

| Machine memory | `FREETRAIN_ONLINE_MEMORY` | `..._MAXIMUM_MAP_CELLS` | `..._MAXIMUM_FOREST_CELLS` | Allows |
| --- | --- | --- | --- | --- |
| 8 GB | `6500m` | `1700000` | `1700000` | Every map, up to 90% forest |
| 4 GB (default) | `3200m` | `1700000` | `400000` | Every map size; at 1500 × 1090 up to 24% forest, 90% up to about 660 × 660 |
| 2 GB | `1400m` | `490000` | `120000` | Up to 700 × 700 with 24% forest; 90% up to about 360 × 360 |

Converting a legacy save (`.ftgd`, `.ftgt`) has its own limit, `FREETRAIN_ONLINE_LEGACY_IMPORT_MEMORY_BYTES`.
A conversion that needs more fails with a message, and the city continues. The game itself keeps about 0.6 GB
meanwhile, so the limit can be the container's memory minus 1 GB:

| Machine memory | Import memory | Largest save tried | Peak of the container |
| --- | --- | --- | --- |
| 8 GB | `2516582400` (2400 MiB) | 315 MiB SOAP save, 1000 × 1000 map | 2.7 GB (with 2300 MiB) |
| 4 GB (default) | `1887436800` (1800 MiB) | The same | 2.3 GB |
| 2 GB | `629145600` (600 MiB) | 22 MiB binary save, 1500 × 1090 map: fits barely, one of two runs failed | 1.1 GB |

Measured on 30 December 2026 in a container with two CPUs, AdditionalPluginSet and the settings above, each
importing the save twice in a row. Converting the 315 MiB save took 26 to 29 seconds; the game was stopped that
long. The default needs no change for an 8 GB server, because its largest save fits.

The world limits were measured on 25 December 2026 without optional packs, with four clients,
two CPUs, a hilly generated map at each limit and three reloads of that map (peak container memory): 8 GB 4.9 GB (one run), 4 GB
2.4 GB (two runs), 2 GB 1.1 GB (two runs). Imported real cities need less: a 1500 × 1090
city peaked at 0.65 GB inside the 2 GB settings' `1400m`, so a 2 GB server can raise the
map limit to load a particular city. Try that on a copy first. Generated hilly maps of
that size do not fit there, even with little forest.

### Large cities

A world holds up to 65,536 objects: buildings, covered ground, road and track. City growth stops at 56,000.
No setting lowers this, and the map limits do not prevent it, so choose the machine for the city you expect:

| Machine memory | Objects | Map | Runs | Result |
| --- | --- | --- | --- | --- |
| 8 GB | 63,327 | 1500 × 1090, hilly, wooded | 2 | Fits; at most 5.0 GB in use |
| 4 GB (default) | 42,218 | 512 × 956, hilly, wooded | 2 | Fits |
| 4 GB (default) | 63,327 | 512 × 956, hilly, wooded | 1 | Runs, but some checkpoints failed, and so did loading a map over it |
| 4 GB (default) | 21,109 | 1500 × 1090, hilly, wooded | 1 | Runs, but loading a map over it failed twice in three tries |
| 2 GB | 21,109 | 500 × 290, the city's own map | 1 | Fits |
| 2 GB | 21,109 | 512 × 956, hilly, wooded | 2 | Runs, but a checkpoint failed in one run and creating a new world in the other |
| 2 GB | 63,327 | 512 × 956, hilly, wooded | 1 | Does not load; the previous world continues |

AdditionalPluginSet itself takes about 0.6 GB: an idle server uses 0.2 GB without it and 0.8 GB with it. All
these figures include it.

Measured on 30 December 2026 with the settings above, four clients and two CPUs. Each run loaded the city, loaded
it again three times, ran it and created a new world over it. The cities are one to three copies of a real imported
city of 21,109 objects. The hilly maps are generated, with about as much forest as the 4 GB and 2 GB limits allow.
"In use" is process memory, without the file cache. Docker ran the amd64 image on an ARM machine, so another
machine can differ somewhat.

Importing the 315 MiB save on the 4 GB settings while the 63,327-object city was stopped worked (one run), but took
3.0 GB of the 3.1 GB, and saving the city right afterwards ran out of memory once.

### When memory runs out

Players can plant forest beyond the generator's limit, and uploads are limited by map size only, so a world can
outgrow its server. The request that runs out of memory then fails and the world keeps running. For loading, importing
and saving, the player is told that the server does not have enough memory. There are two exceptions to watch for:

- A checkpoint can fail as well. The previous one is kept, but a restart loses everything since then. `/health`
  returns 503 with `checkpointFailed` until a checkpoint succeeds.
- If loading or importing a map fails, the server frees the memory the failed load used and reads the stopped city
  back, trying twice if necessary. If there is still not enough memory, it starts a new world. The city is kept in the
  save directory as `set-aside-*.json`; load that file on a larger server.

When either happens, use the next size.

**A checkpoint larger than the map limit stops the server at startup** and is kept
unchanged. Raise the limit again, or move `checkpoint.json` away to start a new world.

## Invited players

The owner signs in with `FREETRAIN_ONLINE_OPERATOR_SECRET`. For everyone else, copy
[`deploy/players.env.example`](../../deploy/players.env.example) to `deploy/players.env` and
give each person their own id, role and random key. Two people cannot share a key: a key
is one player with one connection. Nobody can see or change the world without a key.

To add or remove people, edit the file and run Compose `up -d --no-build`. That restarts
the game: it saves first, comes back paused, and everybody signs in again with their key.
Roles are described in the [multiplayer operation guide](multiplayer-operation.md).
The server refuses to start with the example keys, and allows ten sign-in attempts per
minute from one address.

## Optional packs

The game image contains the bundled plugins only. AdditionalPluginSet is published as a
separate compiled container package (`ghcr.io/freetrain-online/additionalpluginset:stable`
and `:dev`), or can be built locally into a second image that holds nothing but the
prepared pack, then extracted to a read-only host directory mounted into the game; no
extra container runs.

Set `FREETRAIN_ONLINE_ADDITIONAL_PACK_ENABLED=true` in `deploy/.env` and let
[`deploy/deploy.sh`](../../deploy/deploy.sh) pull the matching channel image, extract it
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
| Desktop save upload (`.ftgd` binary or `.ftgt` SOAP) | 256 MiB per file. The file can be a zip archive with one save in it; the save itself can be up to `FreeTrainOnline__LegacyImport__MaximumBytes`, by default 512 MiB. The reader also bounds object counts, array sizes and nesting; the object and record limits grow with the file limit. |
| Save 16 JSON upload | 256 MiB per request for validation, confirmed upload or content rebind. The browser unpacks a save in a zip archive before sending it. |
| Full live snapshot | 256 MiB serialized payload. Payloads over 256 KiB or with more than 4,096 terrain cells use 48 KiB raw chunks with a SHA-256 integrity check and a 30-second browser assembly window. The incremental delta limit is 16 MiB. |
| Download or named slot | 256 MiB per Save 16 JSON document, before compression. The Owner creates slots as needed, up to 20 by default (`FREETRAIN_ONLINE_MAXIMUM_SAVE_SLOTS`). Slots are stored compressed, as `slot1.json.gz`, `slot2.json.gz` and so on. Real cities of 2 to 19 MB took 0.2 to 3.4 MB, so 20 slots of the largest take about 65 MB, and as much again in every backup archive. |
| Automatic or explicit checkpoint | One rotating `checkpoint.json`, with the same 256 MiB per-file limit. The writer flushes a temporary file before replacing the previous checkpoint. Allow space for both copies during a write. |

A slot written by an earlier release (`slot1.json`) still loads, and is compressed when the Owner saves over it.
Earlier releases do not see compressed slots: before going back to one, unpack them with `gunzip slot*.json.gz`
and keep only slots 1 to 3. To put a slot back by hand, copy in a plain or a compressed file; if both exist, the newer one counts.

These are transfer and storage ceilings. Import, decompression of packed world
data, and save validation also require working memory. The default Compose
memory cap above is a separate constraint.
A staged import runs in its own process but inside the same container, so its memory counts
towards the container's limit. `FreeTrainOnline__LegacyImport__WorkerMemoryBytes` bounds it
(see [Server sizes](#server-sizes)); without it, as outside Compose, the runtime decides. The live city is
stopped and out of memory meanwhile. `FreeTrainOnline__LegacyImport__ReviewTime` (default `00:10:00`) is how
long the city then waits for the Owner's decision. Jobs are staged in `imports` in the save directory
(`FreeTrainOnline__LegacyImport__Directory`), and backups leave them out.
See the [legacy reader limits](../parity/parity-legacy-import-reader.md),
[wire limits](../../src/FreeTrain.Online.Contracts/WireContracts.cs) and
[save storage implementation](../../src/FreeTrain.Online.Persistence/SaveStorage.cs).

## Back up and stop/redeploy

Prefer the browser's **Export** for an independent, consistent JSON
backup while playing. It downloads the selected save as it is stored, without
credentials, so save the running game to a slot first. Copy it outside this repository/container/host and retain dated backups. An
authenticated CLI can exchange the key with `/api/access`, retain its cookie,
and GET `/api/saves/download` for the running game, or `/api/saves/slot1/download`
for a stored save; protect cookie/key files and avoid putting the
key in command history or access logs.

[`deploy/backup.sh`](../../deploy/backup.sh) archives the checkpoint and the manual slots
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
at startup because it is damaged or in an unsupported format is deleted, and fresh checkpointing
remains enabled. Named saves are preserved. An abrupt crash can lose all changes since the last
successful checkpoint; repeated disk-write failures can make that window
longer. HTTP/WS acknowledgement means committed in memory, not crash-durable.
Do not use `docker compose down --volumes` for a real deployment.

### Checkpoint kept at startup

The server refuses to start, and leaves `checkpoint.json` unchanged, when the checkpoint may be a good
game that this server cannot use. The error in the game's log gives the reason:

| Reason | What to do |
| --- | --- |
| The map is larger than the [map limit](#server-sizes) | Raise the limit again |
| A plugin pack is not loaded; the error names the pack IDs | Start with those packs. The usual causes are a Compose command without `-f deploy/compose.additional-plugins.yaml`, or an unset pack directory |
| A pack is loaded in another version, usually after an upgrade, and the city uses content that version lacks or cannot be converted; the error names the versions and the missing content | Go back to the matching release and pack |
| The file cannot be read | Correct its owner or permissions (the game runs as UID 1654), or repair the disk |

In every case, moving `checkpoint.json` out of the save directory starts a new world.

A changed pack version alone does not stop the server. When everything the city uses is still available
under the same IDs, the server loads the city with the new version and logs both versions. The next
checkpoint is written for the new version, so keep the backup if you may go back.

## Upgrade the release

1. [Validate the new release](#release-checks) and copy its artifacts to the host.
2. Run `deploy/backup.sh` and retain the archive with the previous image tag.
   Use `sudo` if required for Docker or the backup directory.
3. [Load and tag the new image](#load-the-release-on-the-host). If using an
   [optional pack](#optional-packs), extract the new pack to a fresh directory.
4. Set `FREETRAIN_ONLINE_IMAGE` and, if used, `FREETRAIN_ONLINE_ADDITIONAL_PACK_DIR`
   in `deploy/.env`. Run `compose up -d --no-build` with the
   [public host configuration](#controlled-public-linux-host). The game saves,
   restarts and comes back paused. Players sign in again. If the release removes content that
   the city uses, the game [keeps the checkpoint and does not start](#checkpoint-kept-at-startup).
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
**Import save data**, and confirm replacement after validation. If a Save 16 file
was written against a different catalog, review the changed-content check before
confirming. Missing referenced IDs or failed admission block the load. The game
opens a restored world paused. For pack errors, ExAV reports and offline import,
see the [save compatibility and plugin authoring guide](save-content-compatibility.md).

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
./scripts/check-all.sh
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
[Measure frame pacing](web-map-rendering.md#measure-frame-pacing).
Deployment evidence goes in `tmp/`; browser
regression captures go in `web/test-results/`.

The browser commands above exercise Chromium. Validate other supported browser
and OS combinations separately before claiming coverage for those targets.
