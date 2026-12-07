import { defineConfig, devices } from '@playwright/test';

/**
 * Сквозные тесты интерфейса. Нужна запущенная система (docker compose up) с администратором из .env.
 * Адрес и учётная запись - переменные E2E_BASE_URL, E2E_ADMIN_LOGIN, E2E_ADMIN_PASSWORD.
 * E2E_CHANNEL=msedge - запуск в установленном Edge вместо скачанного Chromium.
 */
export default defineConfig({
  testDir: './e2e',
  timeout: 60_000,
  expect: { timeout: 10_000 },
  fullyParallel: true,
  workers: process.env['CI'] ? 2 : 4,
  retries: process.env['CI'] ? 1 : 0,
  forbidOnly: !!process.env['CI'],
  // На CI ошибки тестов попадают и в аннотации запуска (github) - их видно прямо на странице проверки.
  reporter: process.env['CI'] ? [['list'], ['github'], ['html', { open: 'never' }]] : 'list',
  use: {
    baseURL: process.env['E2E_BASE_URL'] ?? 'http://localhost:8090',
    locale: 'ru-RU',
    timezoneId: 'Asia/Yekaterinburg',
    viewport: { width: 1400, height: 900 },
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'], viewport: { width: 1400, height: 900 }, channel: process.env['E2E_CHANNEL'] } }],
});
