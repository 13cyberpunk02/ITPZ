#!/bin/sh
# Установка или обновление из автономного комплекта - интернет не нужен.
#   sh install.sh
# Первый запуск создаёт .env со случайными паролями и ключами и показывает пароль администратора.
# Повторный запуск (новая версия комплекта поверх старой папки) - обновление: данные и .env сохраняются.
set -eu
cd "$(dirname "$0")"

random() { head -c 48 /dev/urandom | base64 | tr -dc 'A-Za-z0-9' | head -c "$1"; }

echo "Загрузка образов в Docker..."
docker load -i itpz-images.tar.gz

if [ ! -f .env ]; then
    admin=$(random 16)
    storage=$(random 32)
    sed -e "s|^AUTH_SIGNING_KEY=.*|AUTH_SIGNING_KEY=$(random 64)|" \
        -e "s|^ADMIN_PASSWORD=.*|ADMIN_PASSWORD=$admin|" \
        -e "s|^POSTGRES_PASSWORD=.*|POSTGRES_PASSWORD=$(random 24)|" \
        -e "s|^STORAGE_SECRET_KEY=.*|STORAGE_SECRET_KEY=$storage|" \
        -e "s|^AUTH_SECURE_COOKIES=.*|AUTH_SECURE_COOKIES=false|" \
        .env.example > .env
    echo
    echo "Создан .env. Администратор: admin, пароль: $admin"
    echo "Запишите пароль - он хранится только в .env."
    echo
fi

# Ключ хранилища файлов - из .env (при обновлении комплект привозит s3.json с ключом по умолчанию).
storage=$(sed -n 's/^STORAGE_SECRET_KEY=//p' .env)
sed -i.bak "s|\"secretKey\": \".*\"|\"secretKey\": \"$storage\"|" deploy/seaweedfs/s3.json && rm -f deploy/seaweedfs/s3.json.bak

docker compose up -d --wait --wait-timeout 300
port=$(sed -n 's/^WEB_PORT=//p' .env)
echo
echo "Система запущена: http://localhost:${port:-8090} (с других компьютеров - http://<адрес этого компьютера>:${port:-8090})"
