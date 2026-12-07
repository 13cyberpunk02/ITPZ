import { createProject, expect, signInFresh, test } from './fixtures';

// Сценарий вида «По разделам»: вложенные разделы открываются переходом.
test.beforeEach(async ({ page }) => signInFresh(page, 'Sections'));

test('загрузка файла в папку и привязка к разделу записки', async ({ page }) => {
  const project = await createProject(page.request);
  await page.goto(`/projects/${project.id}/files`);

  await page.getByLabel('Папка в архиве для новых файлов').fill('ИРД');
  await page.locator('label.pick input[type=file]').setInputFiles({ name: 'Задание.pdf', mimeType: 'application/pdf', buffer: Buffer.alloc(300_000, 7) });
  await expect(page.locator('a.file__name', { hasText: 'Задание.pdf' })).toBeVisible();
  await expect(page.getByText('Не указан в записке')).toBeVisible();

  // Документ с файлом: Перечень документов → Документ → вариант «Файл» → раздел файла.
  await page.locator('a[tuiTab]', { hasText: 'Записка' }).click();
  await page.locator('[data-group="ProjectDecisionDocuments"]').getByRole('button', { name: 'Добавить' }).click();
  await page.locator('[data-group="Document"]').getByRole('button', { name: 'Добавить' }).click();
  await page.locator('.choice__option', { hasText: 'Файл документа' }).click();
  await page.locator('[data-group="File"] .entry__open').first().click();

  await page.getByRole('button', { name: 'Выбрать файл' }).click();
  await page.getByRole('dialog').getByText('Задание.pdf').click();
  await expect(page.locator('.file-card')).toContainText('Задание.pdf');
  await expect(page.locator('.file-card')).toContainText('CRC32');

  await page.locator('a[tuiTab]', { hasText: 'Файлы' }).click();
  await expect(page.getByText('В записке', { exact: true })).toBeVisible();
});
