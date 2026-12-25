#!/bin/sh
# Compiles an optional plugin set with this source tree's loader and puts the result into an
# image that holds only files. Build it from the same commit as the game image.
# Usage: scripts/build-pack-image.sh <plugin-set-directory> <image:tag>
set -eu
[ $# -eq 2 ] || { sed -n '4s/^# //p' "$0" >&2; exit 2; }
set_directory=$(cd "$1" && pwd)
image=$2
[ -f "$set_directory/plugin-set.xml" ] || { echo "$set_directory has no plugin-set.xml." >&2; exit 2; }
# For local use only: its recordings belong to Japanese railway companies.
if grep -q 'id="exav-melody-nonfree"' "$set_directory/plugin-set.xml"; then echo "MelodySet is for local use only: do not package or host it. Run a local game with --plugin-dir instead." >&2; exit 2; fi
cd "$(dirname "$0")/.."
docker build --platform linux/amd64 -f deploy/Dockerfile --target pack \
  --build-context "pack-source=$set_directory" -t "$image" .
mkdir -p tmp/release
archive=$(printf '%s' "$image" | tr '/:' '--').tar.gz
docker save "$image" | gzip > "tmp/release/$archive"
(cd tmp/release && shasum -a 256 "$archive" > "$archive.sha256")
echo "tmp/release/$archive"
