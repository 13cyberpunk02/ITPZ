import { ADMIN_LOGIN, ADMIN_PASSWORD, expect, signIn, test } from './fixtures';

test('неверный пароль - понятное сообщение, верный - список проектов', async ({ page }) => {
  await page.goto('/login');
  await page.locator('#login').fill(ADMIN_LOGIN);
  await page.locator('#password').fill('wrong-password');
  await page.getByRole('button', { name: 'Войти' }).click();
  await expect(page.getByRole('alert')).toContainText('Неверный логин или пароль');

  await page.locator('#password').fill(ADMIN_PASSWORD);
  await page.getByRole('button', { name: 'Войти' }).click();
  await expect(page).toHaveURL(/\/projects$/);
  await expect(page.getByRole('heading', { name: 'Проекты' })).toBeVisible();
});

test('закрытая страница открывается после входа, выход возвращает на вход', async ({ page }) => {
  await page.goto('/formats');
  await expect(page).toHaveURL(/\/login\?back=/);

  await page.locator('#login').fill(ADMIN_LOGIN);
  await page.locator('#password').fill(ADMIN_PASSWORD);
  await page.getByRole('button', { name: 'Войти' }).click();
  await expect(page).toHaveURL(/\/formats$/);

  await page.getByRole('button', { name: /Меню пользователя/ }).click();
  await page.getByRole('menuitem', { name: 'Выйти' }).click();
  await expect(page).toHaveURL(/\/login/);
  await page.goto('/projects');
  await expect(page).toHaveURL(/\/login/);
});

test('неизвестный адрес - страница «не найдено» с переходом к проектам', async ({ page }) => {
  await signIn(page.request);
  await page.goto('/no-such-page');
  await expect(page.getByRole('heading', { name: 'Такой страницы нет' })).toBeVisible();
  await page.getByRole('link', { name: 'К проектам' }).click();
  await expect(page).toHaveURL(/\/projects$/);
});
