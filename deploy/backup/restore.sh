#!/bin/sh
# Восстановление из резервной копии (запускать на сервере из папки проекта):
#   sh deploy/backup/restore.sh backups/2026-12-04_0230
# Текущие база и файлы заменяются содержимым копии. На время восстановления система останавливается.
set -eu

copy="${1:?Укажите папку резервной копии, например backups/2026-12-04_0230}"
[ -f "$copy/itpz.dump" ] && [ -f "$copy/files.tar.gz" ] || { echo "В $copy нет itpz.dump и files.tar.gz" >&2; exit 1; }
copy="$(cd "$copy" && (pwd -W 2>/dev/null || pwd))"

printf 'База и файлы будут заменены копией %s. Продолжить? [да/нет] ' "$copy"
read -r answer
[ "$answer" = "да" ] || { echo "Отменено"; exit 1; }

docker compose stop web api backup seaweedfs

echo "Восстановление базы..."
docker compose run --rm --no-deps -v "$copy:/restore:ro" --entrypoint sh backup -c \
    'pg_restore -h postgres -U itpz -d itpz --clean --if-exists --no-owner /restore/itpz.dump'

echo "Восстановление файлов..."
docker run --rm -v itpz_seaweedfs-data:/seaweed -v "$copy:/restore:ro" alpine \
    sh -c 'find /seaweed -mindepth 1 -delete && tar -C /seaweed -xzf /restore/files.tar.gz'

docker compose up -d
echo "Готово: система запущена с данными из $copy"
