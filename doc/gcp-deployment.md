# Google Cloud runbook

One Compute Engine VM runs the game and its HTTPS proxy with Docker Compose. Only invited
people with an access key can play. The [deployment guide](web-deployment.md) explains
the settings, backups and limits used here.

Cloud Run is not suitable: the world lives in the memory of one process, and Cloud Run
[ends WebSocket connections after at most 60 minutes](https://docs.cloud.google.com/run/docs/triggering/websockets).

**Status, 25 December 2026:** the image, Compose stack, backup and restore are tested
locally. The Google Cloud commands follow the current `gcloud` reference but have not been
run yet; check each result during the first deployment.

## 1. Choose the size

| Machine type | Memory | Settings to use |
| --- | --- | --- |
| `e2-standard-2` | 8 GB | 8 GB row of [Server sizes](web-deployment.md#server-sizes) |
| `e2-medium` | 4 GB | 4 GB row (default) |
| `e2-small` | 2 GB | 2 GB row |

The game used 3–12% of one CPU core at normal speed with four clients. Memory decides the
size. See [current prices](https://cloud.google.com/products/compute/pricing/general-purpose).
The machine type can be changed later while the VM is stopped.

## 2. Create the resources

You need a project with billing, the [gcloud CLI](https://docs.cloud.google.com/sdk/docs/install)
on your computer, and a DNS name you control. Set your own values:

```sh
PROJECT=my-project REGION=europe-north1 ZONE=europe-north1-a
BUCKET=my-freetrain-backups   # globally unique
gcloud config set project "$PROJECT"
gcloud services enable compute.googleapis.com iap.googleapis.com monitoring.googleapis.com storage.googleapis.com
```

A separate network, so that only the web ports are public. SSH is reachable only through
Google's Identity-Aware Proxy (`35.235.240.0/20`):

```sh
gcloud compute networks create freetrain --subnet-mode=auto
gcloud compute firewall-rules create freetrain-web --network=freetrain --allow=tcp:80,tcp:443 --target-tags=freetrain
gcloud compute firewall-rules create freetrain-ssh --network=freetrain --allow=tcp:22 --source-ranges=35.235.240.0/20 --target-tags=freetrain
gcloud compute addresses create freetrain --region="$REGION"
gcloud compute addresses describe freetrain --region="$REGION" --format='value(address)'
```

Point the DNS name's A record at that address now; the certificate needs it.

A backup bucket. The VM's own account may add and read backups, but not delete or
overwrite them:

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

The VM, with daily disk snapshots as a second line of defence:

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

## 3. Build and copy the release

From the repository root on your computer:

```sh
./scripts/check-web-prototype.sh
./scripts/build-web-release.sh
python3 scripts/check-bundled-deployment.py
deno task --cwd web test:deployment
gcloud compute ssh freetrain --zone="$ZONE" --tunnel-through-iap --command='mkdir -p freetrain'
gcloud compute scp --recurse --zone="$ZONE" --tunnel-through-iap \
  tmp/release/freetrain-online-linux-x64.tar.gz tmp/release/SHA256SUMS deploy freetrain:freetrain/
```

To include AdditionalPluginSet, also build and copy its pack archive as described in
[Optional packs](web-deployment.md#optional-packs). On the VM, load it with `docker load`,
extract it into `/var/lib/freetrain-online/additional-pack` (or a dated directory set via
`FREETRAIN_ONLINE_ADDITIONAL_PACK_DIR` in `deploy/.env`) with `chmod -R a+rX`, and add
`-f deploy/compose.additional-plugins.yaml` to the `compose` shorthand below. Rebuild and
re-extract it together with every new game release (extract into a fresh directory when
upgrading so the previous pack stays intact for rollback).

Do not copy a `deploy/.env` or `deploy/players.env` with test keys; create them on the VM.

## 4. Start the game

```sh
gcloud compute ssh freetrain --zone="$ZONE" --tunnel-through-iap
```

On the VM, install Docker with the commands in
[Docker's Debian guide](https://docs.docker.com/engine/install/debian/). Then:

```sh
cd ~/freetrain
sha256sum -c --ignore-missing SHA256SUMS
gzip -dc freetrain-online-linux-x64.tar.gz | sudo docker load
RELEASE=$(date +%Y-%m-%d)
sudo docker tag freetrain-online:prototype "freetrain-online:$RELEASE"
umask 077
cp deploy/env.example deploy/.env
cp deploy/players.env.example deploy/players.env
openssl rand -hex 32   # one for the owner and one for each player
nano deploy/.env deploy/players.env
```

In `deploy/.env` set the owner key, `FREETRAIN_ONLINE_IMAGE=freetrain-online:<release>`,
the size settings, and:

```dotenv
FREETRAIN_ONLINE_SITE=game.example.org
FREETRAIN_ONLINE_TLS=operator@example.org
FREETRAIN_ONLINE_BIND=0.0.0.0
FREETRAIN_ONLINE_HTTP_PORT=80
FREETRAIN_ONLINE_HTTPS_PORT=443
```

Start it. `compose` here is a shorthand used in the rest of this page:

```sh
compose() { sudo docker compose --env-file deploy/.env -p freetrain-online -f deploy/compose.yaml "$@"; }
compose up -d --no-build
compose logs --tail 50
```

From your own computer, `curl https://game.example.org/health` must report `"status":"ok"`
without a certificate warning. Sign in as owner, then ask one invited player to sign in.
Send each key privately.

## 5. Backups and monitoring

Schedule an hourly backup on the VM:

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
checkpoint fails as well as when the game is down:

```sh
gcloud monitoring uptime create freetrain --resource-type=uptime-url \
  --resource-labels=host=game.example.org,project_id="$PROJECT" --protocol=https --path=/health --period=5 --timeout=30
```

In the console, add an alert for that check with your email address (Monitoring → Uptime
checks → the check's menu → Add alert policy), and a budget alert (Billing → Budgets).
A budget alert does not stop spending.

**Before inviting people, test a restore:** follow
[Restore and rollback](web-deployment.md#restore-and-rollback) with an archive downloaded
from the bucket, on your computer or into a new volume on the VM.

## 6. Upgrade and roll back

1. Build, check and copy the new release as in step 3.
2. On the VM, run `backup.sh`, then load the image and tag it with the new date. If using
   AdditionalPluginSet, also extract the new pack archive into a fresh directory (e.g.
   `/var/lib/freetrain-online/additional-pack-<release>`) with `chmod -R a+rX`.
3. Set `FREETRAIN_ONLINE_IMAGE` (and `FREETRAIN_ONLINE_ADDITIONAL_PACK_DIR` if used) to the new
   release and run `compose up -d --no-build`. The game
   saves, restarts and comes back paused; everybody signs in again.
4. Check `/health`, sign in and look at the city.

To roll back, stop the game, set the previous tag, and restore the backup from step 2 into
a new volume. An older release cannot always read a newer save, so do not start it on the
upgraded volume. Remove old images only when the new release has proved itself.

Update Debian and Docker monthly with `sudo apt update && sudo apt full-upgrade`, then
restart the VM. The game starts again by itself. Rebuild the release for security updates
to .NET and Caddy; their versions are pinned in `deploy/Dockerfile` and `deploy/compose.yaml`.

## 7. Go-live checklist

- [ ] The site opens with a valid certificate, and `http://` redirects to `https://`.
- [ ] A browser without a key sees only the sign-in form.
- [ ] The owner and one invited player play together for an hour.
- [ ] After `sudo reboot` the same city is back, paused.
- [ ] A backup is in the bucket, and one has been restored.
- [ ] Stopping the game for ten minutes sends you an uptime alert.
- [ ] `gcloud compute firewall-rules list --filter=network:freetrain` shows only the two rules above.
