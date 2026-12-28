#!/bin/sh
# Pulls and deploys FreeTrain Online (and optionally AdditionalPluginSet) container images
# from GitHub Container Registry (GHCR), with pre-upgrade backup, atomic pack extraction,
# readiness verification, and rollback support.
#
# Usage:
#   deploy/deploy.sh deploy [--channel stable|dev] [--tag <tag|sha256:...>]
#                           [--pack-tag <tag|sha256:...>] [--with-pack|--without-pack]
#                           [--skip-backup] [--force] [--no-wait]
#   deploy/deploy.sh rollback [--restore-backup [<archive>]] [--no-wait]
#   deploy/deploy.sh status
#   deploy/deploy.sh compose [docker compose args...]
#   deploy/deploy.sh prune
set -eu

deploy_dir=$(cd "$(dirname "$0")" && pwd)
env_file=${FREETRAIN_ONLINE_ENV_FILE:-"$deploy_dir/.env"}
state_file=${FREETRAIN_ONLINE_STATE_FILE:-"$deploy_dir/.release-state.prev"}
history_file=${FREETRAIN_ONLINE_HISTORY_FILE:-"$deploy_dir/.release-history"}
docker_bin=${DOCKER:-docker}
default_registry_image="ghcr.io/freetrain-online/freetrain"
default_pack_image="ghcr.io/freetrain-online/additionalpluginset"
default_pack_root="/var/lib/freetrain-online/additional-packs"

usage() {
  cat <<'EOF'
Usage:
  deploy/deploy.sh deploy [options]
  deploy/deploy.sh rollback [--restore-backup [<archive>]] [--no-wait]
  deploy/deploy.sh status
  deploy/deploy.sh compose [args...]
  deploy/deploy.sh prune

Deploy options:
  --channel <stable|dev>      Release channel to pull (default: FREETRAIN_ONLINE_CHANNEL or stable)
  --tag <tag|sha256:...>      Explicit game tag or digest (e.g. v1.0.0, sha-abcdef123456, sha256:...)
  --pack-tag <tag|sha256:...> Explicit AdditionalPluginSet tag or digest
  --with-pack                 Enable AdditionalPluginSet and persist to deploy/.env
  --without-pack              Disable AdditionalPluginSet and persist to deploy/.env
  --skip-backup               Skip running deploy/backup.sh before upgrading
  --force                     Redeploy even if the pulled digest matches the running release
  --no-wait                   Do not wait for /health readiness after starting Compose

Rollback options:
  --restore-backup [<path>]   Restore the pre-upgrade (or specified) backup archive into a fresh volume
  --no-wait                   Do not wait for /health readiness after starting Compose
EOF
}

die() {
  printf 'Error: %s\n' "$*" >&2
  exit 1
}

require_env_file() {
  [ -f "$env_file" ] || die "$env_file does not exist. Copy deploy/env.example to deploy/.env first."
}

# Read the last assignment for KEY in an env file without evaluating shell syntax.
read_env_var() {
  key=$1
  file=$2
  [ -f "$file" ] || return 0
  awk -v k="$key" '
    /^[[:space:]]*#/ || /^[[:space:]]*$/ { next }
    {
      line = $0
      sub(/^[[:space:]]*/, "", line)
      if (index(line, k "=") == 1) {
        val = substr(line, length(k) + 2)
        sub(/\r$/, "", val)
        if ((substr(val, 1, 1) == "\"" && substr(val, length(val), 1) == "\"") ||
            (substr(val, 1, 1) == "\047" && substr(val, length(val), 1) == "\047")) {
          val = substr(val, 2, length(val) - 2)
        }
        found = 1
        out = val
      }
    }
    END { if (found) print out }
  ' "$file"
}

# Update KEY=VALUE in place (or append if absent) while preserving comments and private permissions.
set_env_var() {
  key=$1
  val=$2
  file=$3
  tmp="$file.tmp.$$"
  old_umask=$(umask)
  umask 077
  awk -v k="$key" -v v="$val" '
    BEGIN { updated = 0 }
    {
      line = $0
      trimmed = line
      sub(/^[[:space:]]*/, "", trimmed)
      if (index(trimmed, k "=") == 1) {
        if (!updated) {
          print k "=" v
          updated = 1
        }
        next
      }
      print line
    }
    END {
      if (!updated) print k "=" v
    }
  ' "$file" > "$tmp"
  if [ -f "$file" ]; then
    chmod --reference="$file" "$tmp" 2>/dev/null || chmod 600 "$tmp"
  fi
  mv "$tmp" "$file"
  umask "$old_umask"
}

is_truthy() {
  case "$(printf '%s' "${1:-}" | tr '[:upper:]' '[:lower:]')" in
    1|true|yes|on) return 0 ;;
    *) return 1 ;;
  esac
}

validate_channel() {
  case "$1" in
    stable|dev) ;;
    *) die "Unsupported channel '$1'. Use 'stable' or 'dev'." ;;
  esac
}

validate_ref_part() {
  label=$1
  value=$2
  if ! printf '%s' "$value" | grep -Eq '^(sha256:[0-9a-f]{64}|[A-Za-z0-9_][A-Za-z0-9_.-]{0,127})$'; then
    die "Invalid $label '$value'."
  fi
}

format_image_ref() {
  repo=$1
  ref=$2
  case "$ref" in
    sha256:*) printf '%s@%s' "$repo" "$ref" ;;
    *) printf '%s:%s' "$repo" "$ref" ;;
  esac
}

load_runtime_config() {
  require_env_file
  project=${FREETRAIN_ONLINE_PROJECT:-$(read_env_var FREETRAIN_ONLINE_PROJECT "$env_file")}
  [ -n "$project" ] || project="freetrain-online"

  channel=$(read_env_var FREETRAIN_ONLINE_CHANNEL "$env_file")
  [ -n "$channel" ] || channel="stable"

  registry_image=$(read_env_var FREETRAIN_ONLINE_REGISTRY_IMAGE "$env_file")
  [ -n "$registry_image" ] || registry_image="$default_registry_image"

  current_image=$(read_env_var FREETRAIN_ONLINE_IMAGE "$env_file")
  current_pack_dir=$(read_env_var FREETRAIN_ONLINE_ADDITIONAL_PACK_DIR "$env_file")
  current_pack_hash=$(read_env_var FREETRAIN_ONLINE_ADDITIONAL_PACK_HASH "$env_file")
  current_save_volume=$(read_env_var FREETRAIN_ONLINE_SAVE_VOLUME "$env_file")

  pack_enabled_raw=$(read_env_var FREETRAIN_ONLINE_ADDITIONAL_PACK_ENABLED "$env_file")
  if is_truthy "$pack_enabled_raw"; then
    pack_enabled="true"
  else
    pack_enabled="false"
  fi

  pack_image=$(read_env_var FREETRAIN_ONLINE_ADDITIONAL_PACK_IMAGE "$env_file")
  [ -n "$pack_image" ] || pack_image="$default_pack_image"

  pack_root=$(read_env_var FREETRAIN_ONLINE_ADDITIONAL_PACK_ROOT "$env_file")
  [ -n "$pack_root" ] || pack_root="$default_pack_root"

  site=$(read_env_var FREETRAIN_ONLINE_SITE "$env_file")
  [ -n "$site" ] || site="localhost"
  https_port=$(read_env_var FREETRAIN_ONLINE_HTTPS_PORT "$env_file")
  [ -n "$https_port" ] || https_port="8443"

  backup_bucket=${FREETRAIN_ONLINE_BACKUP_BUCKET:-$(read_env_var FREETRAIN_ONLINE_BACKUP_BUCKET "$env_file")}
  backup_dir=${FREETRAIN_ONLINE_BACKUP_DIRECTORY:-$(read_env_var FREETRAIN_ONLINE_BACKUP_DIRECTORY "$env_file")}
  backup_keep=${FREETRAIN_ONLINE_BACKUP_KEEP:-$(read_env_var FREETRAIN_ONLINE_BACKUP_KEEP "$env_file")}
}

run_compose() {
  if [ "$pack_enabled" = "true" ]; then
    "$docker_bin" compose --env-file "$env_file" -p "$project" \
      -f "$deploy_dir/compose.yaml" \
      -f "$deploy_dir/compose.additional-plugins.yaml" "$@"
  else
    "$docker_bin" compose --env-file "$env_file" -p "$project" \
      -f "$deploy_dir/compose.yaml" "$@"
  fi
}

find_game_container() {
  "$docker_bin" ps -aq \
    --filter "label=com.docker.compose.project=$project" \
    --filter "label=com.docker.compose.service=game" | head -n 1
}

game_container_state() {
  cid=$(find_game_container)
  [ -n "$cid" ] || { printf 'missing'; return 0; }
  "$docker_bin" inspect --format '{{.State.Status}}' "$cid" 2>/dev/null || printf 'unknown'
}

resolve_repo_digest() {
  image_ref=$1
  digest=$("$docker_bin" image inspect --format '{{if .RepoDigests}}{{index .RepoDigests 0}}{{end}}' "$image_ref" 2>/dev/null || true)
  if [ -n "$digest" ]; then
    printf '%s' "$digest"
  else
    printf '%s' "$image_ref"
  fi
}

sha256_file() {
  if command -v sha256sum >/dev/null 2>&1; then
    sha256sum "$1" | cut -d ' ' -f 1
  else
    shasum -a 256 "$1" | cut -d ' ' -f 1
  fi
}

# SHA-256 of prepared-pack.json, which lists the hash of every other pack file. Always read from the
# digest-pinned image, never from the extracted directory, so a changed directory cannot vouch for itself.
pack_manifest_hash() {
  manifest_name="freetrain-pack-manifest-$$"
  manifest_file=$(mktemp)
  cleanup_manifest() {
    "$docker_bin" rm -f "$manifest_name" >/dev/null 2>&1 || true
    rm -f "$manifest_file"
  }
  trap cleanup_manifest EXIT INT TERM
  "$docker_bin" create --platform linux/amd64 --name "$manifest_name" "$1" /ignored >/dev/null
  "$docker_bin" cp "$manifest_name:/prepared-pack.json" "$manifest_file" >/dev/null || \
    die "Pack image $1 is missing prepared-pack.json."
  sha256_file "$manifest_file"
  cleanup_manifest
  trap - EXIT INT TERM
}

extract_pack_image() {
  pinned_pack_ref=$1
  expected_pack_hash=$2
  pack_id=$(printf '%s' "$pinned_pack_ref" | sed -n 's/.*sha256:\([0-9a-f]\{12\}\).*/\1/p')
  if [ -z "$pack_id" ]; then
    pack_id=$("$docker_bin" image inspect --format '{{.Id}}' "$pinned_pack_ref" | sed 's/.*sha256://; s/^\(.\{12\}\).*/\1/')
  fi
  [ -n "$pack_id" ] || die "Could not determine content hash for pack image $pinned_pack_ref."

  target_dir="$pack_root/$pack_id"
  if [ -f "$target_dir/prepared-pack.json" ]; then
    [ "$(sha256_file "$target_dir/prepared-pack.json")" = "$expected_pack_hash" ] || \
      die "$target_dir does not match pack image $pinned_pack_ref. Move it away and deploy again."
    printf 'Pack already extracted at %s\n' "$target_dir" >&2
    printf '%s' "$target_dir"
    return 0
  fi

  mkdir -p "$pack_root"
  chmod 755 "$(dirname "$pack_root")" 2>/dev/null || true
  chmod 755 "$pack_root"

  stage_dir="$pack_root/.staging-$pack_id-$$"
  extract_name="freetrain-pack-extract-$$"
  cleanup_extract() {
    "$docker_bin" rm -f "$extract_name" >/dev/null 2>&1 || true
    rm -rf "$stage_dir"
  }
  trap cleanup_extract EXIT INT TERM

  rm -rf "$stage_dir"
  mkdir -p "$stage_dir"
  "$docker_bin" create --platform linux/amd64 --name "$extract_name" "$pinned_pack_ref" /ignored >/dev/null
  "$docker_bin" cp "$extract_name:/." "$stage_dir/"
  "$docker_bin" rm -f "$extract_name" >/dev/null
  [ -f "$stage_dir/prepared-pack.json" ] || die "Extracted pack image $pinned_pack_ref is missing prepared-pack.json."
  chmod -R a+rX "$stage_dir"
  rm -rf "$target_dir"
  mv "$stage_dir" "$target_dir"

  trap - EXIT INT TERM
  printf 'Extracted pack to %s\n' "$target_dir" >&2
  printf '%s' "$target_dir"
}

run_pre_upgrade_backup() {
  cid=$(find_game_container)
  if [ -z "$cid" ]; then
    printf 'No existing game container found; skipping pre-upgrade backup.\n' >&2
    return 0
  fi

  printf 'Creating pre-upgrade backup...\n' >&2
  archive=$(
    FREETRAIN_ONLINE_PROJECT="$project" \
    FREETRAIN_ONLINE_BACKUP_BUCKET="$backup_bucket" \
    FREETRAIN_ONLINE_BACKUP_DIRECTORY="${backup_dir:-/var/backups/freetrain-online}" \
    FREETRAIN_ONLINE_BACKUP_KEEP="${backup_keep:-14}" \
    "$deploy_dir/backup.sh"
  )
  printf 'Backup saved: %s\n' "$archive" >&2
  printf '%s' "$archive"
}

write_rollback_state() {
  prev_backup=$1
  old_umask=$(umask)
  umask 077
  tmp="$state_file.tmp.$$"
  cat > "$tmp" <<EOF
PREV_CHANNEL=$channel
PREV_IMAGE=$current_image
PREV_PACK_ENABLED=$pack_enabled
PREV_PACK_DIR=$current_pack_dir
PREV_PACK_HASH=$current_pack_hash
PREV_SAVE_VOLUME=$current_save_volume
PREV_BACKUP_ARCHIVE=$prev_backup
PREV_RECORDED_AT=$(date -u +%Y-%m-%dT%H:%M:%SZ)
EOF
  mv "$tmp" "$state_file"
  umask "$old_umask"
}

append_history() {
  old_umask=$(umask)
  umask 077
  printf '%s %s\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$*" >> "$history_file"
  umask "$old_umask"
}

wait_for_health() {
  timeout=${FREETRAIN_ONLINE_HEALTH_TIMEOUT:-90}
  if ! command -v curl >/dev/null 2>&1; then
    sleep 3
    state=$(game_container_state)
    [ "$state" = "running" ] || die "Game container is in state '$state'. Inspect logs with: $0 compose logs --tail 50 game"
    printf 'curl not installed; game container is running. Verify https://%s/health externally.\n' "$site"
    return 0
  fi

  printf 'Waiting for /health readiness (timeout %ss)...\n' "$timeout"
  elapsed=0
  while [ "$elapsed" -lt "$timeout" ]; do
    state=$(game_container_state)
    if [ "$state" = "exited" ] || [ "$state" = "dead" ]; then
      printf 'Game container stopped unexpectedly (state: %s).\n' "$state" >&2
      run_compose logs --tail 50 game >&2 || true
      die "Deployment failed health check. You can revert with: $0 rollback"
    fi

    body=$(curl -fsS --max-time 3 "http://172.30.70.2:8080/health" 2>/dev/null || \
           curl -fsSk --max-time 3 --resolve "${site}:${https_port}:127.0.0.1" "https://${site}:${https_port}/health" 2>/dev/null || true)
    if printf '%s' "$body" | grep -Eq '"status"[[:space:]]*:[[:space:]]*"ok"'; then
      printf 'Healthy: %s\n' "$body"
      return 0
    fi

    sleep 2
    elapsed=$((elapsed + 2))
  done

  printf 'Timed out waiting for /health after %ss.\n' "$timeout" >&2
  run_compose logs --tail 50 game >&2 || true
  die "Deployment did not become healthy in time. You can revert with: $0 rollback"
}

cmd_deploy() {
  load_runtime_config

  operator_secret=$(read_env_var FREETRAIN_ONLINE_OPERATOR_SECRET "$env_file")
  if [ -z "$operator_secret" ] || [ "$operator_secret" = "replace-with-a-random-operator-key" ]; then
    die "Set a random FREETRAIN_ONLINE_OPERATOR_SECRET in $env_file before deploying."
  fi

  target_channel="$channel"
  game_tag=""
  pack_tag=""
  target_pack_enabled="$pack_enabled"
  skip_backup="false"
  force_deploy="false"
  no_wait="false"

  while [ $# -gt 0 ]; do
    case "$1" in
      --channel)
        [ $# -ge 2 ] || die "--channel requires a value."
        target_channel=$2
        shift 2
        ;;
      --tag)
        [ $# -ge 2 ] || die "--tag requires a value."
        game_tag=$2
        shift 2
        ;;
      --pack-tag)
        [ $# -ge 2 ] || die "--pack-tag requires a value."
        pack_tag=$2
        shift 2
        ;;
      --with-pack)
        target_pack_enabled="true"
        shift
        ;;
      --without-pack)
        target_pack_enabled="false"
        shift
        ;;
      --skip-backup)
        skip_backup="true"
        shift
        ;;
      --force)
        force_deploy="true"
        shift
        ;;
      --no-wait)
        no_wait="true"
        shift
        ;;
      -h|--help)
        usage
        exit 0
        ;;
      *)
        die "Unknown deploy option: $1"
        ;;
    esac
  done

  validate_channel "$target_channel"
  [ -z "$game_tag" ] || validate_ref_part "--tag" "$game_tag"
  [ -z "$pack_tag" ] || validate_ref_part "--pack-tag" "$pack_tag"

  game_pull_ref=$(format_image_ref "$registry_image" "${game_tag:-$target_channel}")
  printf 'Pulling game image %s...\n' "$game_pull_ref"
  "$docker_bin" pull --platform linux/amd64 "$game_pull_ref"
  pinned_game_image=$(resolve_repo_digest "$game_pull_ref")
  printf 'Resolved game image: %s\n' "$pinned_game_image"

  target_pack_dir="$current_pack_dir"
  target_pack_hash="$current_pack_hash"
  pinned_pack_image=""
  if [ "$target_pack_enabled" = "true" ]; then
    if [ -n "$pack_tag" ]; then
      effective_pack_tag="$pack_tag"
    elif [ -n "$game_tag" ]; then
      case "$game_tag" in
        sha256:*) effective_pack_tag="$target_channel" ;;
        *) effective_pack_tag="$game_tag" ;;
      esac
    else
      effective_pack_tag="$target_channel"
    fi
    pack_pull_ref=$(format_image_ref "$pack_image" "$effective_pack_tag")
    printf 'Pulling pack image %s...\n' "$pack_pull_ref"
    "$docker_bin" pull --platform linux/amd64 "$pack_pull_ref"
    pinned_pack_image=$(resolve_repo_digest "$pack_pull_ref")
    printf 'Resolved pack image: %s\n' "$pinned_pack_image"
    target_pack_hash=$(pack_manifest_hash "$pinned_pack_image")
    target_pack_dir=$(extract_pack_image "$pinned_pack_image" "$target_pack_hash")
  fi

  if [ "$force_deploy" != "true" ] &&
     [ "$pinned_game_image" = "$current_image" ] &&
     [ "$target_pack_enabled" = "$pack_enabled" ] &&
     { [ "$target_pack_enabled" != "true" ] ||
       { [ "$target_pack_dir" = "$current_pack_dir" ] && [ "$target_pack_hash" = "$current_pack_hash" ]; }; } &&
     [ "$(game_container_state)" = "running" ]; then
    if [ "$target_channel" != "$channel" ]; then
      set_env_var FREETRAIN_ONLINE_CHANNEL "$target_channel" "$env_file"
      printf 'Updated channel to %s. ' "$target_channel"
    fi
    printf 'Already running %s' "$pinned_game_image"
    if [ "$target_pack_enabled" = "true" ]; then
      printf ' with pack %s' "$target_pack_dir"
    fi
    printf '. Nothing to do (use --force to restart anyway).\n'
    return 0
  fi

  backup_archive=""
  if [ "$skip_backup" != "true" ]; then
    backup_archive=$(run_pre_upgrade_backup)
  fi

  if [ -n "$current_image" ] && [ -n "$(find_game_container)" ]; then
    write_rollback_state "$backup_archive"
  fi

  set_env_var FREETRAIN_ONLINE_CHANNEL "$target_channel" "$env_file"
  set_env_var FREETRAIN_ONLINE_IMAGE "$pinned_game_image" "$env_file"
  set_env_var FREETRAIN_ONLINE_ADDITIONAL_PACK_ENABLED "$target_pack_enabled" "$env_file"
  if [ "$target_pack_enabled" = "true" ]; then
    set_env_var FREETRAIN_ONLINE_ADDITIONAL_PACK_DIR "$target_pack_dir" "$env_file"
    set_env_var FREETRAIN_ONLINE_ADDITIONAL_PACK_HASH "$target_pack_hash" "$env_file"
  fi

  pack_enabled="$target_pack_enabled"
  printf 'Starting Compose stack (%s)...\n' "$project"
  run_compose up -d --no-build --remove-orphans

  append_history "action=deploy channel=$target_channel image=$pinned_game_image pack_enabled=$target_pack_enabled pack_dir=${target_pack_dir:-none} pack_image=${pinned_pack_image:-none} backup=${backup_archive:-none}"

  if [ "$no_wait" != "true" ]; then
    wait_for_health
  fi

  printf 'Deployment complete.\n'
}

cmd_rollback() {
  load_runtime_config

  restore_backup="false"
  restore_archive=""
  no_wait="false"

  while [ $# -gt 0 ]; do
    case "$1" in
      --restore-backup)
        restore_backup="true"
        if [ $# -ge 2 ]; then
          case "$2" in
            -*) ;;
            *)
              restore_archive=$2
              shift
              ;;
          esac
        fi
        shift
        ;;
      --no-wait)
        no_wait="true"
        shift
        ;;
      -h|--help)
        usage
        exit 0
        ;;
      *)
        die "Unknown rollback option: $1"
        ;;
    esac
  done

  [ -f "$state_file" ] || die "No rollback state found at $state_file."
  prev_channel=$(read_env_var PREV_CHANNEL "$state_file")
  prev_image=$(read_env_var PREV_IMAGE "$state_file")
  prev_pack_enabled=$(read_env_var PREV_PACK_ENABLED "$state_file")
  prev_pack_dir=$(read_env_var PREV_PACK_DIR "$state_file")
  prev_pack_hash=$(read_env_var PREV_PACK_HASH "$state_file")
  prev_backup=$(read_env_var PREV_BACKUP_ARCHIVE "$state_file")

  [ -n "$prev_image" ] || die "Rollback state $state_file does not record a previous image."
  [ -n "$prev_channel" ] || prev_channel="$channel"
  if is_truthy "$prev_pack_enabled"; then
    prev_pack_enabled="true"
  else
    prev_pack_enabled="false"
  fi

  if [ "$prev_pack_enabled" = "true" ]; then
    [ -n "$prev_pack_dir" ] && [ -f "$prev_pack_dir/prepared-pack.json" ] || \
      die "Previous pack directory '$prev_pack_dir' is missing prepared-pack.json."
  fi

  if ! "$docker_bin" image inspect "$prev_image" >/dev/null 2>&1; then
    printf 'Pulling previous image %s...\n' "$prev_image"
    "$docker_bin" pull --platform linux/amd64 "$prev_image"
  fi

  printf 'Stopping game container before rollback...\n'
  run_compose stop game

  restored_volume=""
  if [ "$restore_backup" = "true" ]; then
    archive=${restore_archive:-$prev_backup}
    [ -n "$archive" ] || die "No pre-upgrade backup recorded; pass a backup path to --restore-backup <path>."
    [ -f "$archive" ] || die "Backup archive not found: $archive"

    archive_dir=$(cd "$(dirname "$archive")" && pwd)
    archive_name=$(basename "$archive")
    restored_volume="${project}_restored_$(date -u +%Y%m%dT%H%M%SZ)"

    printf 'Restoring %s into fresh volume %s...\n' "$archive" "$restored_volume"
    "$docker_bin" volume create "$restored_volume" >/dev/null
    "$docker_bin" run --rm --user 0 --entrypoint sh \
      -v "$restored_volume:/data/saves" \
      --mount "type=bind,src=$archive_dir,dst=/backup,readonly" \
      "$prev_image" -c 'tar -xzf "/backup/$1" -C /data/saves && chown -R 1654:1654 /data/saves' _ "$archive_name"
    set_env_var FREETRAIN_ONLINE_SAVE_VOLUME "$restored_volume" "$env_file"
  fi

  set_env_var FREETRAIN_ONLINE_CHANNEL "$prev_channel" "$env_file"
  set_env_var FREETRAIN_ONLINE_IMAGE "$prev_image" "$env_file"
  set_env_var FREETRAIN_ONLINE_ADDITIONAL_PACK_ENABLED "$prev_pack_enabled" "$env_file"
  if [ "$prev_pack_enabled" = "true" ]; then
    set_env_var FREETRAIN_ONLINE_ADDITIONAL_PACK_DIR "$prev_pack_dir" "$env_file"
    # Empty when the previous release was deployed before hashes were recorded: no check.
    set_env_var FREETRAIN_ONLINE_ADDITIONAL_PACK_HASH "$prev_pack_hash" "$env_file"
  fi

  pack_enabled="$prev_pack_enabled"
  printf 'Starting previous release %s...\n' "$prev_image"
  run_compose up -d --no-build --remove-orphans

  append_history "action=rollback channel=$prev_channel image=$prev_image pack_enabled=$prev_pack_enabled pack_dir=${prev_pack_dir:-none} restored_volume=${restored_volume:-none}"

  if [ "$no_wait" != "true" ]; then
    wait_for_health
  fi

  printf 'Rollback complete.\n'
  if [ "$restore_backup" != "true" ] && [ -n "$prev_backup" ]; then
    printf 'Note: pre-upgrade save backup is at %s (pass --restore-backup if the newer release wrote an incompatible save).\n' "$prev_backup"
  fi
}

cmd_status() {
  load_runtime_config
  printf 'Project:         %s\n' "$project"
  printf 'Env file:        %s\n' "$env_file"
  printf 'Channel:         %s\n' "$channel"
  printf 'Game image:      %s\n' "${current_image:-<unset>}"
  printf 'Pack enabled:    %s\n' "$pack_enabled"
  if [ "$pack_enabled" = "true" ]; then
    printf 'Pack directory:  %s\n' "${current_pack_dir:-<unset>}"
    printf 'Pack hash:       %s\n' "${current_pack_hash:-<unset; not checked>}"
  fi
  printf 'Save volume:     %s\n' "${current_save_volume:-${project}_saves}"
  if [ -f "$state_file" ]; then
    printf 'Rollback image:  %s\n' "$(read_env_var PREV_IMAGE "$state_file")"
    printf 'Rollback pack:   %s (enabled=%s)\n' "$(read_env_var PREV_PACK_DIR "$state_file")" "$(read_env_var PREV_PACK_ENABLED "$state_file")"
    printf 'Pre-up backup:   %s\n' "$(read_env_var PREV_BACKUP_ARCHIVE "$state_file")"
  else
    printf 'Rollback state:  none\n'
  fi
  printf '\n'
  run_compose ps
}

cmd_prune() {
  load_runtime_config
  [ -d "$pack_root" ] || { printf 'No pack root at %s; nothing to prune.\n' "$pack_root"; return 0; }

  prev_pack_dir=""
  if [ -f "$state_file" ]; then
    prev_pack_dir=$(read_env_var PREV_PACK_DIR "$state_file")
  fi

  removed=0
  for entry in "$pack_root"/*; do
    [ -d "$entry" ] || continue
    if [ "$entry" = "$current_pack_dir" ] || [ "$entry" = "$prev_pack_dir" ]; then
      printf 'Keeping %s\n' "$entry"
      continue
    fi
    printf 'Removing old extracted pack %s\n' "$entry"
    rm -rf "$entry"
    removed=$((removed + 1))
  done
  printf 'Pruned %d pack director(ies).\n' "$removed"
}

cmd=${1:-deploy}
if [ $# -gt 0 ]; then
  shift
fi

case "$cmd" in
  deploy|update) cmd_deploy "$@" ;;
  rollback) cmd_rollback "$@" ;;
  status) cmd_status "$@" ;;
  compose)
    load_runtime_config
    run_compose "$@"
    ;;
  prune) cmd_prune "$@" ;;
  help|-h|--help) usage ;;
  *) die "Unknown command '$cmd'. Run '$0 help' for usage." ;;
esac
