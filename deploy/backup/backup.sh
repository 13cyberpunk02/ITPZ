#!/bin/sh
# Резервное копирование: дамп базы PostgreSQL и архив файлового хранилища SeaweedFS.
# Запускается сервисом backup из docker-compose: раз в сутки в BACKUP_TIME (часовой пояс - TZ),
# хранит копии BACKUP_KEEP_DAYS дней. «backup.sh now» - сделать копию сразу и выйти.
set -eu

BACKUP_TIME="${BACKUP_TIME:-02:30}"
BACKUP_KEEP_DAYS="${BACKUP_KEEP_DAYS:-14}"

backup() {
    stamp="$(date +%Y-%m-%d_%H%M)"
    target="/backups/$stamp"
    work="$target.part"

    rm -rf "$work"
    mkdir -p "$work"

    # Формат custom: сжатый, восстанавливается pg_restore выборочно и с очисткой.
    pg_dump -h postgres -U itpz -d itpz -Fc -f "$work/itpz.dump"

    # Хранилище только дописывается - копия «на ходу» согласована для уже загруженных файлов.
    tar -C /seaweed -czf "$work/files.tar.gz" .

    # Готовая копия появляется под своим именем только целиком.
    mv "$work" "$target"
    echo "$(date '+%F %T') резервная копия: $target ($(du -sh "$target" | cut -f1))"

    find /backups -mindepth 1 -maxdepth 1 -type d -name '20*' -mtime +"$BACKUP_KEEP_DAYS" -exec rm -rf {} + -exec echo "удалена старая копия {}" \;
}

if [ "${1:-}" = "now" ]; then
    backup
    exit 0
fi

echo "Резервные копии: ежедневно в $BACKUP_TIME ($(date +%Z)), хранятся $BACKUP_KEEP_DAYS дн., папка /backups"

while true; do
    now="$(date +%s)"
    next="$(date -d "$BACKUP_TIME" +%s)"
    [ "$next" -le "$now" ] && next=$((next + 86400))
    sleep $((next - now))
    backup || echo "$(date '+%F %T') ОШИБКА резервного копирования" >&2
done
