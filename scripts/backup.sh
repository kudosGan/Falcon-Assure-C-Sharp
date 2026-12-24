#!/bin/sh
# Back up or restore a Docker Compose installation. Run from the project folder.
#   scripts/backup.sh                         writes backups/<timestamp>/
#   scripts/backup.sh restore <folder>        restores that backup (stop "api" and "worker" first)
set -eu
if [ "${1:-backup}" = restore ]; then
    from=${2:?give a backup folder}
    docker compose exec -T db pg_restore -U falcon_owner --clean --if-exists -d falcon < "$from/database.dump"
    if [ -f "$from/uploads.tar.gz" ]; then
        docker compose run --rm -T --no-deps --entrypoint tar setup -xzf - -C /srv/uploads < "$from/uploads.tar.gz"
    fi
    echo "Restored $from"
    exit 0
fi
to="backups/$(date +%Y%m%d-%H%M%S)"
mkdir -p "$to"
docker compose exec -T db pg_dump -U falcon_owner -Fc falcon > "$to/database.dump"
docker compose run --rm -T --no-deps --entrypoint tar setup -czf - -C /srv/uploads . > "$to/uploads.tar.gz"
echo "Backup written to $to"
