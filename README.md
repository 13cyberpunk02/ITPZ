# ИТПЗ - Пояснительная записка

[![CI](https://github.com/13cyberpunk02/ITPZ/actions/workflows/ci.yml/badge.svg)](https://github.com/13cyberpunk02/ITPZ/actions/workflows/ci.yml)

![.NET](https://img.shields.io/badge/.NET-11-512BD4?logo=dotnet&logoColor=white) ![C#](https://img.shields.io/badge/C%23-15%20%C2%B7%20union-239120?logo=dotnet&logoColor=white) ![ASP.NET Core](https://img.shields.io/badge/ASP.NET%20Core-Minimal%20API-512BD4?logo=dotnet&logoColor=white) ![EF Core](https://img.shields.io/badge/EF%20Core-11-512BD4?logo=dotnet&logoColor=white)

![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-4169E1?logo=postgresql&logoColor=white) ![SeaweedFS](https://img.shields.io/badge/SeaweedFS-S3-1E90FF?logo=amazons3&logoColor=white) ![Docker](https://img.shields.io/badge/Docker-Compose-2496ED?logo=docker&logoColor=white)

![Архитектура](https://img.shields.io/badge/%D0%90%D1%80%D1%85%D0%B8%D1%82%D0%B5%D0%BA%D1%82%D1%83%D1%80%D0%B0-Vertical%20Slice%20%2B%20CQRS-6E40C9) ![FluentValidation](https://img.shields.io/badge/FluentValidation-12-D63B3B) ![Serilog](https://img.shields.io/badge/Serilog-console%20%2B%20file-1A73E8) ![Scalar](https://img.shields.io/badge/Scalar-OpenAPI-1A1A1A?logo=openapiinitiative&logoColor=white) ![Auth](https://img.shields.io/badge/Auth-JWT%20%D0%B2%20HttpOnly%20cookie-000000?logo=jsonwebtokens&logoColor=white)

![Тесты](https://img.shields.io/badge/%D0%A2%D0%B5%D1%81%D1%82%D1%8B-xUnit%20v3-5E1F87) ![Testcontainers](https://img.shields.io/badge/Testcontainers-PostgreSQL-2496ED?logo=docker&logoColor=white) ![Frontend](https://img.shields.io/badge/Frontend-Angular%20%2B%20Taiga%20UI-DD0031?logo=angular&logoColor=white)

Система подготовки пояснительных записок по XML-схемам Минстроя.
ITPZ - краткое название проекта (в коде, образах, базе и cookie).

Backend: ASP.NET Core 11 Minimal API, CQRS, вертикальные срезы, EF Core + PostgreSQL, SeaweedFS (S3).
Frontend: Angular + Taiga UI (переносится из текущей версии на этот API).

## Структура

```
src/
  Itpz.Domain          сущности и перечисления, без зависимостей
  Itpz.Application     срезы (Features/<Область>/<Операция>.cs) и общие сервисы приложения (Common/)
  Itpz.Infrastructure  EF Core (IEntityTypeConfiguration, миграции), JWT, хэширование паролей, фоновая очистка
  Itpz.Api             хост: Program.cs, Serilog, Scalar, ограничение попыток входа
tests/
  Itpz.Tests           модульные + интеграционные (настоящий PostgreSQL в Testcontainers)
```

## Как устроен срез

Один файл - одна операция: запрос, валидатор, обработчик, endpoint. Пример - `Features/Users/CreateUser.cs`.

```csharp
public sealed record CreateUserRequest(...);                                  // запрос
internal sealed class CreateUserValidator : AbstractValidator<CreateUserRequest>; // FluentValidation
public sealed class CreateUserHandler(IAppDbContext db, ...)                  // обработчик
    : ICommandHandler<CreateUserRequest, UserResponse, Conflict> { ... }
internal sealed class CreateUserEndpoint : IEndpoint { ... }                  // маршрут
```

- **Без репозиториев**: обработчик работает с `IAppDbContext` напрямую.
- **Результат** - union C# 15, без сторонних библиотек:
  ```csharp
  public union Result<T, TError>(T, TError, ValidationFailed) where TError : Error;
  ```
  Обработчик возвращает вариант как есть: `return user;`, `return new NotFound("...");`, `return ValidationFailed.For("field", "...")`.
  Если ошибок несколько видов - `TError = Error` (базовая запись для `NotFound`, `Conflict`, `Forbidden`, `Unauthorized`).
- **HTTP-ответ** - тоже union: `ApiResult<T>(Ok<T>, NoContent, ProblemHttpResult, ValidationProblem)`.
  `result.ToHttp()` - единственное место сопоставления ошибок с кодами (`ResultHttp.Describe`).
  Новый тип ошибки без HTTP-кода не пройдёт тест `Every_error_type_has_http_status`;
  пропущенный вариант union в `switch` - ошибка компиляции (CS8509).
- **Проверка ввода** - `.Validate<TRequest>()` на endpoint: 400 с ошибками по полям (camelCase, на русском) до вызова обработчика.
- Обработчики, валидаторы и endpoint'ы регистрируются автоматически (`AddApplication`, `MapApplicationEndpoints`).

## Вход

JWT в HttpOnly-cookie `itpz_access` (15 мин, путь `/api`), токен обновления - в `itpz_refresh` (14 дней, путь `/api/session`),
оба `SameSite=Strict`. Заголовок `Authorization` не принимается.
Токен обновления заменяется при каждом обновлении; повторное использование старого (позже 30 с) отзывает все сессии пользователя.
Блокировка пользователя и смена пароля завершают его сессии. Попыток входа - не больше 10 в минуту с адреса.

## Схемы

Версии XSD Минстроя (01.03, 01.05, 01.06, 01.07) встроены в приложение и добавляются в базу при первом запуске;
новые администратор загружает через `POST /api/formats` (XSD + XSL). Номер версии берётся из атрибута `SchemaVersion` корневого элемента.
Схема разбирается по скомпилированному `XmlSchemaSet` (`Common/Schemas/SchemaCompiler.cs`): наследование, ограничения простых типов
и подписи из `xs:documentation` уже учтены. `GET /api/formats/{id}/tree?path=…` отдаёт элемент и один уровень содержимого для построения формы.

## Проекты и записка

Проект (`/api/workspaces`) - одна пояснительная записка выбранной версии формата. Видят его владелец, администратор,
а открытые проекты и шаблоны - все. Менять может владелец или администратор, пока проект в работе и не в корзине;
вернуть завершённый проект в работу может только администратор. Права проверяются в одном месте - `Features/Workspaces/WorkspaceAccess.cs`.

Записка редактируется по разделам (`/api/workspaces/{id}/content?path=`): чтение отдаёт значения полей, атрибуты
и вложенные разделы с краткими названиями; сохранение принимает новый состав раздела и расставляет элементы в порядке схемы.
Конфликт определяется по отпечатку раздела (`fingerprint`): правка разных разделов одной записки разными людьми не мешает друг другу,
а сохранение поверх чужой правки того же раздела вернёт 409.

## Проверка записки

`POST /api/workspaces/{id}/checks` проверяет записку по XSD и сохраняет результат; после каждого сохранения раздела
записка перепроверяется автоматически, поэтому ошибки всегда соответствуют текущему содержимому.

Проверка своя, по модели схемы (`Features/Checks/NoteChecker.cs`): каждый раздел и поле проверяются независимо, поэтому
ошибки во вложенных разделах видны сразу, даже если у родителя ещё не всё заполнено. Тексты строятся по подписям из схемы:
«Не заполнено «Дата документа»», «Нужно заполнить одно из: …», «Код типа документа: значение «X» не из списка допустимых».
Стандартная проверка .NET остаётся страховкой (уникальность, ссылки, порядок элементов).
У каждой ошибки есть точное место (`path`) и раздел для исправления (`section`, `sectionLabel`);
чтение раздела записки отдаёт его ошибки и число ошибок во вложенных разделах.

## Файлы, архив и просмотр

Файлы хранятся в SeaweedFS (S3, бакет создаётся при запуске). Загрузка - частями по 8 МБ, до 50 ГБ:
`POST /api/workspaces/{id}/files` → `PUT .../files/{fileId}/parts/{n}` → `POST .../files/{fileId}/complete`.
Прерванную загрузку можно продолжить с `nextPart`; CRC32, который требует схема, считается по ходу загрузки без перечитывания файла.
Открепленные подписи - `POST .../files/{fileId}/signatures`.

`PUT /api/workspaces/{id}/content/file?path=` привязывает загруженный файл к файловому разделу записки: имя, формат, папка,
CRC32 и подписи заполняются по самому файлу. Файл из записки удалить нельзя; проверка сообщает о ссылках на незагруженные
файлы и разошедшихся контрольных суммах.

`GET /api/workspaces/{id}/package` - итоговый ZIP (XML записки, файлы по папкам, подписи рядом), пишется прямо в ответ.
`GET /api/workspaces/{id}/preview` - записка по XSL-шаблону формата; страница изолирована CSP (без скриптов и внешних загрузок).

## Запуск

```bash
cp .env.example .env        # задать AUTH_SIGNING_KEY и ADMIN_PASSWORD
docker compose up -d --build
```

Интерфейс - http://localhost:8090. Порт API на сервере не открывается (интерфейс ходит в него по внутренней сети);
для отладки и документации (http://localhost:5080/scalar) - запуск с `deploy/api-port.yml`:
`docker compose -f docker-compose.yml -f deploy/api-port.yml up -d`.
Если система открывается по http не с localhost - `AUTH_SECURE_COOKIES=false`, иначе браузер не сохранит cookie входа.

Локально без Docker для API: `dotnet run --project src/Itpz.Api` (нужен PostgreSQL из `appsettings.json`).
Интерфейс в режиме разработки: `cd web && npm ci && npm start` - http://localhost:4200, запросы `/api` уходят на http://localhost:5080.

## Установка на сервер

Нужен Linux-сервер с Docker (Compose v2), 2 ядра, 4 ГБ памяти; место - под файлы проектов и резервные копии.

1. Скопировать проект и подготовить настройки:
   ```bash
   git clone https://github.com/13cyberpunk02/ITPZ.git itpz && cd itpz
   cp .env.example .env
   ```
   В `.env` обязательно: `AUTH_SIGNING_KEY` (`openssl rand -base64 48`), `ADMIN_PASSWORD`, `POSTGRES_PASSWORD`,
   `STORAGE_SECRET_KEY` (то же значение - в `deploy/seaweedfs/s3.json`).
2. Выбрать, как пользователи открывают систему:
   - **HTTPS (рекомендуется):** `ITPZ_DOMAIN` - имя или IP сервера, `ITPZ_TLS` - e-mail для сертификата Let's Encrypt
     (сервер виден из интернета по портам 80 и 443) или `internal` - собственный сертификат для внутренней сети
     (браузер один раз попросит подтвердить). `AUTH_SECURE_COOKIES=true`. Запуск: `docker compose --profile https up -d --build`.
   - **Только http во внутренней сети:** `AUTH_SECURE_COOKIES=false`, адрес - `http://сервер:WEB_PORT`.
     Запуск: `docker compose up -d --build`.
3. Войти администратором, добавить участников и при необходимости новые версии формата записки.

**Обновление:** `git pull && docker compose up -d --build` (с HTTPS - с `--profile https`). Миграции базы применяются сами.

### Без интернета на сервере

Комплект собирается на машине с интернетом и Docker: `sh deploy/offline/build.sh` (версия - дата и коммит,
или своя: `sh deploy/offline/build.sh 1.0`). Получается папка `dist/itpz-<версия>`: все образы в одном архиве
`itpz-images.tar.gz`, `docker-compose.yml` без сборки, скрипты установки и инструкция `УСТАНОВКА.txt`.

Папку переносят на сервер и запускают `sh install.sh` (Linux) или
`powershell -ExecutionPolicy Bypass -File install.ps1` (Windows, Docker Desktop). Первый запуск загружает образы
в Docker, создаёт `.env` со случайными паролями и ключами, показывает пароль администратора и запускает систему.
Обновление - новый комплект поверх папки и снова `install`: `.env`, данные и резервные копии сохраняются.

**Резервные копии** делает сервис `backup`: ежедневно в `BACKUP_TIME` (часовой пояс `TZ`) - дамп базы и архив
файлов в папку `BACKUP_DIR`, хранятся `BACKUP_KEEP_DAYS` дней. Копию сразу: `docker compose run --rm backup now`.
Папку с копиями стоит регулярно уносить с сервера (другой диск, сетевое хранилище).
Восстановление (система останавливается, данные заменяются копией):
```bash
sh deploy/backup/restore.sh backups/2026-12-04_0230
```

**Журнал действий** хранится `JOURNAL_RETENTION_DAYS` дней (по умолчанию год, 0 - без очистки).

**Адреса клиентов.** Попытки входа ограничены по адресу клиента (`AUTH_LOGIN_ATTEMPTS_PER_MINUTE`). Настоящий адрес
API берёт из заголовка X-Forwarded-For только от прокси из сети проекта: по умолчанию доверяет подсетям своего
контейнера, какой бы диапазон ни выдал Docker (список - в журнале API при запуске; задать вручную - `Proxy__TrustedNetworks`).
Порт API на сервере не открывается, поэтому он не конфликтует с другими программами сервера.

## Интерфейс

Angular 22 + Taiga UI 5 (`web/`), в Docker - nginx, который раздаёт сборку и проксирует `/api` на API (один адрес - куки входа без CORS).

- **Проекты, шаблоны, корзина** - поиск, фильтры, статус проверки; новый проект - пустая записка по актуальному формату,
  копия шаблона или готовая записка из XML (из этой или другой программы, в том числе в windows-1251; формат - по самому файлу).
  Владелец может передать проект коллеге, администратор - любой проект.
- **Записка** - оглавление разделов с числом ошибок и форма раздела, построенная по схеме: вид поля по типу значения
  (списки с поиском, даты, числа, повторяющиеся значения), вложенные разделы, выбор варианта. Ошибки видны у самого поля,
  подсказки по формату - ещё до сохранения. Ctrl+S - сохранить; несохранённое не теряется при переходе между разделами.
- **Файлы** - загрузка перетаскиванием, частями в фоне с продолжением после обрыва, подписи; в файловом разделе записки
  файл выбирается из загруженных (или загружается прямо в окне выбора), остальные поля раздела заполняются сами.
- **Проверка** - ошибки по разделам, переход к месту ошибки; просмотр по XSL и скачивание архива для сдачи.
- **Администрирование** - участники (роли, отключение, сброс пароля), версии формата записки и журнал действий:
  входы и неудачные попытки, изменения проектов и записок, файлы, проверки, скачивания; фильтры по участнику,
  виду действия и периоду, выгрузка в CSV для Excel. Частые сохранения одного раздела в течение 15 минут - одна запись.

## Сквозные тесты интерфейса

Playwright (`web/e2e`) проходит главные сценарии в настоящем браузере: вход, правка записки, выбор даты,
загрузка и привязка файла, проверка, импорт XML, передача проекта, участники и журнал. Любая ошибка в консоли
браузера (в том числе бесконечный цикл обновления Angular) - падение теста. Нужна запущенная система:

```bash
docker compose up -d --build          # в .env для тестов: AUTH_LOGIN_ATTEMPTS_PER_MINUTE=1000
cd web && npx playwright install chromium && npm run e2e
```

Адрес и вход - `E2E_BASE_URL` (по умолчанию http://localhost:8090), `E2E_ADMIN_LOGIN`, `E2E_ADMIN_PASSWORD`;
`E2E_CHANNEL=msedge` - запуск в установленном Edge. В CI тесты идут на каждый push.

## Логи

Serilog: консоль (`docker compose logs api`), `logs/itpz-ГГГГММДД.log` (30 дней), отдельно ошибки - `logs/errors-ГГГГММДД.log` (90 дней).
Подробности внутренних ошибок клиенту не отдаются - искать в логе по `traceId` из ответа.

## Миграции

```bash
dotnet ef migrations add <Имя> -p src/Itpz.Infrastructure -s src/Itpz.Api -o Persistence/Migrations
```
Применяются при запуске API (`Database:MigrateOnStartup`).

## Тесты

```bash
dotnet test --project tests/Itpz.Tests     # нужен запущенный Docker
```

## Фоновые задачи

Hangfire не используется: задачи периодические и без повторов - `BackgroundService` + `PeriodicTimer`
(`Infrastructure/Background/CleanupService.cs`). Если появятся тяжёлые задачи с очередью и повторами - подключить Hangfire с хранилищем в PostgreSQL.

## Лицензия

[MIT](LICENSE) © 2026 13cyberpunk02
