#!/bin/sh
# Archives the checkpoint and the manual save slots without stopping the game, keeps the newest
# archives on this machine and, when a bucket is set, copies the archive there.
# The server replaces a save by renaming a finished file, so each archived file is complete.
set -eu
umask 077
project=${FREETRAIN_ONLINE_PROJECT:-freetrain-online}
directory=${FREETRAIN_ONLINE_BACKUP_DIRECTORY:-/var/backups/freetrain-online}
keep=${FREETRAIN_ONLINE_BACKUP_KEEP:-14}
bucket=${FREETRAIN_ONLINE_BACKUP_BUCKET:-} # e.g. gs://my-freetrain-backups

container=$(docker ps -aq --filter "label=com.docker.compose.project=$project" --filter "label=com.docker.compose.service=game")
[ -n "$container" ] || { echo "No game container in the project $project." >&2; exit 1; }
mkdir -p "$directory"
name=saves-$(date -u +%Y%m%dT%H%M%SZ).tar.gz
trap 'rm -f "$directory/$name.part"' EXIT
docker run --rm --network none --volumes-from "$container:ro" --entrypoint tar \
  "$(docker inspect --format '{{.Image}}' "$container")" \
  -czf - -C /data/saves --exclude=./.writer.lock --exclude=./imports '--exclude=./.save-*' . > "$directory/$name.part"
tar -tzf "$directory/$name.part" | grep -Eq '\.json(\.gz)?$' || { echo "The archive holds no saves." >&2; exit 1; }
mv "$directory/$name.part" "$directory/$name"
if [ -n "$bucket" ]; then gcloud storage cp "$directory/$name" "$bucket/$name"; fi
# Names sort by time; delete all but the newest.
ls "$directory" | grep '^saves-.*\.tar\.gz$' | sort -r | tail -n "+$((keep + 1))" | while read -r old; do rm -f "$directory/$old"; done
echo "$directory/$name"
