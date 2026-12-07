import { createProject, expect, saveSection, signInFresh, test } from './fixtures';

test('«Документ»: добавленный документ раскрывается на месте, наименование сохраняется само и попадает в заголовок карточки', async ({ page }) => {
  await signInFresh(page, 'Document');
  const project = await createProject(page.request);
  await page.goto(`/projects/${project.id}`);

  // Перечень документов - добавить раздел, затем в нём документ: всё на той же странице.
  const list = page.locator('[data-group="ProjectDecisionDocuments"]');
  await list.getByRole('button', { name: 'Добавить' }).click();
  await page.locator('[data-group="Document"]').getByRole('button', { name: 'Добавить' }).click();

  const card = page.locator('[data-group="Document"] article.card').first();
  await expect(card).toBeVisible();
  await expect(page).toHaveURL(new RegExp(`/projects/${project.id}$`));

  await card.getByLabel('Наименование документа').fill('Задание на проектирование');
  await expect(page.locator('app-note-page .status')).toContainText('Сохранено в');
  await expect(card.locator('.card__title').first()).toHaveText('Задание на проектирование');

  await page.reload();
  await expect(page.locator('[data-group="Document"] article.card .card__title').first()).toHaveText('Задание на проектирование');
});

test('«Пошагово»: шаги с переходом «Далее», вид переключается и запоминается', async ({ page }) => {
  await signInFresh(page, 'Document');
  const project = await createProject(page.request);
  await page.goto(`/projects/${project.id}`);

  await page.getByRole('button', { name: 'Пошагово' }).click();
  await expect(page.getByText(/^Шаг 1 из \d+$/)).toBeVisible();
  await page.getByRole('button', { name: 'Далее', exact: true }).click();
  await expect(page.getByText(/^Шаг 2 из \d+$/)).toBeVisible();
  await expect(page).toHaveURL(/step=1/);

  await page.reload();
  await expect(page.getByText(/^Шаг 2 из \d+$/)).toBeVisible();

  await page.goto('/settings');
  await expect(page.getByRole('radio', { name: 'Пошагово' })).toBeChecked();
});

test('без автосохранения - панель «Есть несохранённые изменения», Ctrl+S сохраняет', async ({ page }) => {
  await signInFresh(page, 'Document', false);
  const project = await createProject(page.request);
  await page.goto(`/projects/${project.id}`);

  await page.getByLabel('Шифр пояснительной записки').fill('ПЗ-555');
  await expect(page.getByRole('region', { name: 'Несохранённые изменения' })).toBeVisible();
  await saveSection(page);

  await page.reload();
  await expect(page.getByLabel('Шифр пояснительной записки')).toHaveValue('ПЗ-555');
});
