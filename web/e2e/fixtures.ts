import { APIRequestContext, expect, Page, request, test as base } from '@playwright/test';

export const ADMIN_LOGIN = process.env['E2E_ADMIN_LOGIN'] ?? 'admin';
export const ADMIN_PASSWORD = process.env['E2E_ADMIN_PASSWORD'] ?? 'Admin12345';
export const USER_PASSWORD = 'Pass12345';

/** Уникальный суффикс: тесты идут параллельно и повторно на одной базе. */
export const unique = (): string => `${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`;

export interface Project {
  readonly id: string;
  readonly name: string;
  readonly code: string;
}

/** Вход через API: cookie попадают в контекст браузера, страница открывается уже авторизованной. */
export async function signIn(request: APIRequestContext, login = ADMIN_LOGIN, password = ADMIN_PASSWORD): Promise<void> {
  const response = await request.post('/api/session', { data: { login, password } });
  expect(response.ok(), `вход ${login}`).toBeTruthy();
}

export async function createUser(admin: APIRequestContext, login: string, lastName: string, firstName: string): Promise<string> {
  const response = await admin.post('/api/members', { data: { login, password: USER_PASSWORD, lastName, firstName } });
  expect(response.ok(), await response.text()).toBeTruthy();
  return (await response.json()).id;
}

export async function createProject(request: APIRequestContext, name = `Котельная ${unique()}`, isPublic = false): Promise<Project> {
  const formats: { id: number; major: number; minor: number }[] = await (await request.get('/api/formats?active=true')).json();
  const latest = formats.sort((a, b) => b.major - a.major || b.minor - a.minor)[0];
  const code = `E2E-${unique()}`;
  const response = await request.post('/api/workspaces', { data: { name, code, type: 'IndustrialObject', formatId: latest.id, isPublic } });
  expect(response.ok(), await response.text()).toBeTruthy();
  return { id: (await response.json()).id, name, code };
}

export type NoteView = 'Document' | 'Steps' | 'Sections';

/**
 * Вход новым пользователем с нужными настройками. Настройки у каждого свои, а тесты идут параллельно:
 * вид меняем только своему пользователю, у администратора он всегда по умолчанию («Документ», автосохранение).
 */
export async function signInFresh(page: Page, noteView: NoteView, autoSave = true): Promise<void> {
  const admin = await request.newContext({ baseURL: test.info().project.use.baseURL });
  await signIn(admin);
  const login = `u-${unique()}`;
  await createUser(admin, login, 'Тестов', 'Пётр');
  await admin.dispose();

  await signIn(page.request, login, USER_PASSWORD);
  const response = await page.request.put('/api/profile/settings', { data: { noteView, autoSave } });
  expect(response.ok(), await response.text()).toBeTruthy();
}

/** Ctrl+S и ожидание отметки «Сохранено» (и что панель несохранённых изменений исчезла). */
export async function saveSection(page: Page): Promise<void> {
  await page.keyboard.press('Control+s');
  await expect(page.getByRole('region', { name: 'Несохранённые изменения' })).toBeHidden();
  await expect(page.locator('app-note-page .status')).toContainText('Сохранено в');
}

/**
 * Каждый тест падает, если в консоли браузера была ошибка: незамеченные исключения Angular,
 * бесконечные циклы обновления (NG0103) и т. п. Ответы 401/4xx API ошибками страницы не считаются.
 */
export const test = base.extend<{ consoleGuard: void }>({
  consoleGuard: [
    async ({ page }, use) => {
      const problems: string[] = [];
      page.on('pageerror', (error) => problems.push(`исключение: ${error.message}`));
      page.on('console', (message) => {
        const text = message.text();
        if (message.type() === 'error' && !/Failed to load resource|status of 4\d\d/.test(text)) problems.push(text.split('\n')[0]);
        if (/NG0103|NG0100/.test(text)) problems.push(text.split('\n')[0]);
      });
      await use();
      expect(problems, 'ошибки в консоли браузера').toEqual([]);
    },
    { auto: true },
  ],
});

export { expect };
