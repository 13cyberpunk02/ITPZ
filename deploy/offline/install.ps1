# Установка или обновление из автономного комплекта в Windows (Docker Desktop) - интернет не нужен.
#   powershell -ExecutionPolicy Bypass -File install.ps1
# Первый запуск создаёт .env со случайными паролями и ключами и показывает пароль администратора.
# Повторный запуск (новая версия комплекта поверх старой папки) - обновление: данные и .env сохраняются.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

function New-Secret([int]$length) {
    $chars = [char[]]'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789'
    $bytes = [byte[]]::new($length)
    # Create().GetBytes - есть и во встроенном Windows PowerShell 5 (.NET Framework).
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    -join ($bytes | ForEach-Object { $chars[$_ % $chars.Length] })
}

Write-Host 'Загрузка образов в Docker...'
docker load -i itpz-images.tar.gz
if ($LASTEXITCODE -ne 0) { throw 'Не удалось загрузить образы' }

if (-not (Test-Path .env)) {
    $admin = New-Secret 16
    $storage = New-Secret 32
    $values = @{
        AUTH_SIGNING_KEY    = New-Secret 64
        ADMIN_PASSWORD      = $admin
        POSTGRES_PASSWORD   = New-Secret 24
        STORAGE_SECRET_KEY  = $storage
        AUTH_SECURE_COOKIES = 'false'
    }
    $lines = Get-Content .env.example -Encoding UTF8 | ForEach-Object {
        if ($_ -match '^([A-Z_]+)=' -and $values.ContainsKey($Matches[1])) { "$($Matches[1])=$($values[$Matches[1]])" } else { $_ }
    }
    [IO.File]::WriteAllLines("$PWD\.env", $lines, [Text.UTF8Encoding]::new($false))
    Write-Host ''
    Write-Host "Создан .env. Администратор: admin, пароль: $admin"
    Write-Host 'Запишите пароль - он хранится только в .env.'
    Write-Host ''
}

# Ключ хранилища файлов - из .env (при обновлении комплект привозит s3.json с ключом по умолчанию).
$storage = (Select-String -Path .env -Pattern '^STORAGE_SECRET_KEY=(.*)$').Matches.Groups[1].Value
$s3 = (Get-Content deploy\seaweedfs\s3.json -Raw -Encoding UTF8) -replace '"secretKey": ".*"', "`"secretKey`": `"$storage`""
[IO.File]::WriteAllText("$PWD\deploy\seaweedfs\s3.json", $s3, [Text.UTF8Encoding]::new($false))

docker compose up -d --wait --wait-timeout 300
if ($LASTEXITCODE -ne 0) { throw 'Система не запустилась: docker compose logs api' }
$port = (Select-String -Path .env -Pattern '^WEB_PORT=(.*)$').Matches.Groups[1].Value
if (-not $port) { $port = '8090' }
Write-Host ''
Write-Host "Система запущена: http://localhost:$port"
