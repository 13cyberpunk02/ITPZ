import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { createProject, expect, signInFresh, test } from './fixtures';

// Сценарий вида «По разделам»: вложенные разделы открываются переходом.
test.beforeEach(async ({ page }) => signInFresh(page, 'Sections'));

test('загрузка файла в папку и привязка к разделу записки', async ({ page }) => {
  const project = await createProject(page.request);
  await page.goto(`/projects/${project.id}/files`);

  await page.getByLabel('Папка в архиве для новых файлов').fill('ИРД');
  await page.locator('label.pick:not(.pick_folder) input[type=file]').setInputFiles({ name: 'Задание.pdf', mimeType: 'application/pdf', buffer: Buffer.alloc(300_000, 7) });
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

test('загрузка папки: подписи сопоставляются с файлами, предпросмотр, лишнюю подпись можно назначить вручную', async ({ page }) => {
  const project = await createProject(page.request);
  await page.goto(`/projects/${project.id}/files`);

  // Папка: файл с подписью рядом, файл в подпапке с подписью в отдельной папке, подпись без пары.
  const root = mkdtempSync(join(tmpdir(), 'itpz-folder-'));
  const folder = join(root, 'ПД');
  const write = (path: string, size: number): void => {
    mkdirSync(dirname(join(folder, path)), { recursive: true });
    writeFileSync(join(folder, path), Buffer.alloc(size, 3));
  };
  write('Задание.pdf', 2000);
  write('Задание.pdf.sig', 100);
  write('Раздел 3/ТС.docx', 3000);
  write('Подписи/ТС.p7s', 100);
  write('Смета.xlsx', 1500);
  write('Подпись ГИП.sgn', 100);

  try {
    await page.locator('label.pick_folder input[type=file]').setInputFiles(folder);
    const dialog = page.getByRole('dialog');
    await expect(dialog.getByText('Папка «ПД»: 3 файла, 3 подписи.')).toBeVisible();
    await expect(dialog.getByRole('listitem').filter({ hasText: 'Задание.pdf' }).filter({ hasText: 'Задание.pdf.sig' })).toBeVisible();
    await expect(dialog.getByRole('listitem').filter({ hasText: 'ТС.docx' }).filter({ hasText: 'ТС.p7s' })).toBeVisible();
    await expect(dialog.getByRole('listitem').filter({ hasText: 'Смета.xlsx' })).toContainText('без подписи');

    // «Подпись ГИП.sgn» ни с чем не совпала по имени - назначить вручную.
    await dialog.getByLabel('Файл для подписи Подпись ГИП.sgn').selectOption('Смета.xlsx');
    await expect(dialog.getByRole('listitem').filter({ hasText: 'Смета.xlsx' })).toContainText('Подпись ГИП.sgn');
    await dialog.getByRole('button', { name: 'Загрузить 3 файла и 3 подписи' }).click();

    const row = (name: string) => page.locator('.file', { has: page.locator('a.file__name', { hasText: name }) });
    await expect(row('ТС.docx')).toContainText('ТС.p7s');
    await expect(row('Задание.pdf')).toContainText('Задание.pdf.sig');
    await expect(row('Смета.xlsx')).toContainText('Подпись ГИП.sgn');
    await expect(page.locator('.folder-group__name', { hasText: 'Раздел 3' })).toBeVisible();

    // Повторно та же папка: файлы уже в проекте, подписи на месте - загружать нечего.
    await page.locator('label.pick_folder input[type=file]').setInputFiles(folder);
    await expect(dialog.getByRole('button', { name: 'Нечего загружать' })).toBeDisabled();
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
});
