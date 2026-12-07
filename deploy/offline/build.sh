#!/bin/sh
# Автономный комплект для установки без интернета: образы всех сервисов в одном архиве + всё для запуска.
# Запускать на машине с интернетом и Docker, из папки проекта:
#   sh deploy/offline/build.sh            (версия - дата и коммит)
#   sh deploy/offline/build.sh 1.0        (своя версия)
# Результат - папка dist/itpz-<версия>: перенести её на сервер и запустить install.sh (или install.ps1 в Windows).
set -eu

cd "$(dirname "$0")/../.."
version="${1:-$(date +%Y.%m.%d)-$(git rev-parse --short HEAD 2>/dev/null || echo local)}"
out="dist/itpz-$version"
export ITPZ_VERSION="$version"
# Ключ нужен только чтобы compose прочитал файл; в комплект он не попадает.
export AUTH_SIGNING_KEY="${AUTH_SIGNING_KEY:-build-only-not-a-real-key-000000000000}"

echo "Сборка образов приложения, версия $version..."
docker compose build api web

images=$(docker compose --profile https config --images | sort -u)
for image in $images; do
    case "$image" in
        itpz-*) ;;
        *) docker image inspect "$image" > /dev/null 2>&1 || docker pull "$image" ;;
    esac
done

rm -rf "$out"
mkdir -p "$out/deploy"
cp -r deploy/backup deploy/caddy deploy/seaweedfs "$out/deploy/"
cp .env.example "$out/.env.example"
cp deploy/offline/install.sh deploy/offline/install.ps1 deploy/offline/УСТАНОВКА.txt "$out/"

# Compose без сборки: образы уже в архиве, версия приложения вписана.
sed -e '/^ *build:/d' -e "s/ITPZ_VERSION:-latest/ITPZ_VERSION:-$version/" docker-compose.yml > "$out/docker-compose.yml"
echo "$version" > "$out/VERSION"

echo "Сохранение образов в архив (несколько минут):"
echo "$images" | sed 's/^/  /'
# shellcheck disable=SC2086
docker save $images | gzip -1 > "$out/itpz-images.tar.gz"

echo
echo "Готово: $out ($(du -sh "$out" | cut -f1))"
echo "Перенесите папку на сервер и запустите: sh install.sh (Linux) или install.ps1 (Windows)."
