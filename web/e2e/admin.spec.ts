import { expect, signIn, test, unique } from './fixtures';

test.beforeEach(async ({ page }) => signIn(page.request));

test('новый участник появляется в списке и в журнале действий', async ({ page }) => {
  const login = `e2e-${unique()}`;
  await page.goto('/members');
  await page.getByRole('button', { name: 'Добавить участника' }).click();

  const dialog = page.getByRole('dialog');
  await dialog.locator('#m-login').fill(login);
  await dialog.locator('#m-password').fill('Pass12345');
  await dialog.locator('#m-last').fill('Тестова');
  await dialog.locator('#m-first').fill('Анна');
  await dialog.getByRole('button', { name: 'Добавить', exact: true }).click();
  await expect(dialog).toBeHidden();

  await page.getByLabel('Поиск участников').fill(login);
  await expect(page.locator('.row')).toHaveCount(1);
  await expect(page.locator('.row')).toContainText('Тестова Анна');

  await page.goto('/journal');
  await page.getByLabel('Поиск по журналу').fill(login);
  await expect(page.locator('.entry').first()).toContainText('Создан пользователь');
  await expect(page.locator('.entry').first()).toContainText(login);
});

test('обычному пользователю разделы администратора недоступны', async ({ page }) => {
  const login = `plain-${unique()}`;
  await page.request.post('/api/members', { data: { login, password: 'Pass12345', lastName: 'Обычный', firstName: 'Пользователь' } });
  await page.request.delete('/api/session');
  await signIn(page.request, login, 'Pass12345');

  await page.goto('/projects');
  await expect(page.getByRole('link', { name: 'Журнал действий' })).toHaveCount(0);
  await page.goto('/journal');
  await expect(page).toHaveURL(/\/projects$/);
});
