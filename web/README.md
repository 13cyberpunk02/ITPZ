# ITPZ web

Интерфейс «Пояснительной записки»: Angular 22 + Taiga UI 5.

```bash
npm ci
npm start            # http://localhost:4200, запросы /api уходят на API (http://localhost:5080, см. proxy.conf.json)
npx ng build         # сборка в dist/web
```

API должен быть запущен (`docker compose up -d` в корне репозитория).
