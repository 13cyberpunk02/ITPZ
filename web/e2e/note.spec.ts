import { createProject, expect, saveSection, signIn, test } from './fixtures';

test.beforeEach(async ({ page }) => signIn(page.request));

test('новый проект через окно, правка раздела сохраняется', async ({ page }) => {
  await page.goto('/projects');
  await page.getByRole('button', { name: 'Новый проект' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.locator('#name').fill('Котельная из теста');
  await dialog.locator('#code').fill('Т-01');
  await dialog.getByRole('button', { name: 'Создать' }).click();
  await expect(page).toHaveURL(/\/projects\/[0-9a-f-]{36}$/);
  await expect(page.getByRole('heading', { name: 'Котельная из теста' })).toBeVisible();

  const number = page.getByLabel('Шифр пояснительной записки');
  await number.fill('ПЗ-777');
  await expect(page.getByRole('region', { name: 'Несохранённые изменения' })).toBeVisible();
  await saveSection(page);

  await page.reload();
  await expect(page.getByLabel('Шифр пояснительной записки')).toHaveValue('ПЗ-777');
});

test('дата: выбор в календаре и ввод с клавиатуры без зависания, значение сохраняется', async ({ page }) => {
  const project = await createProject(page.request);
  await page.goto(`/projects/${project.id}`);

  // Раздел «Сведения о внесении изменений» и в нём одна запись - каждое добавление сразу открывает новый раздел.
  await page.locator('[data-group]', { hasText: 'Сведения о внесении изменений в проектную документацию' }).getByRole('button', { name: 'Добавить' }).click();
  await page.locator('[data-group]', { hasText: 'Сведения о внесении изменения' }).getByRole('button', { name: 'Добавить' }).click();

  const date = page.getByLabel('Дата изменения');
  await date.click();
  await page.locator('tui-calendar [automation-id="tui-calendar-sheet__cell"]', { hasText: /^\s*10\s*$/ }).first().click();
  await expect(date).toHaveValue(/^10\.\d{2}\.\d{4}$/);

  await date.fill('');
  await date.pressSequentially('15.03.2026');
  await page.keyboard.press('Tab');
  await saveSection(page);

  await page.reload();
  await expect(page.getByLabel('Дата изменения')).toHaveValue('15.03.2026');
  await expect(page.locator('app-note-outline')).toContainText('15.03.2026');
});

test('проверка: переход от ошибки к полю', async ({ page }) => {
  const project = await createProject(page.request);
  await page.goto(`/projects/${project.id}`);
  await page.getByRole('button', { name: 'Проверить' }).click();
  await expect(page).toHaveURL(/\/checks$/);

  await page.locator('a.problem', { hasText: 'Шифр' }).first().click();
  await expect(page).toHaveURL(new RegExp(`/projects/${project.id}\\?`));
  await expect(page.getByLabel('Шифр пояснительной записки')).toBeFocused();
});
