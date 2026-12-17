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

/** Открепленная подпись OpenSSL (SHA-256) 1000 байт вида (i * 31 + 7) & 0xff, подписант «Тестов Тест Тестович», «ООО Тест». */
const SIGNATURE = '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';

test('загрузка папки: подпись с непохожим именем находится по содержимому файла', async ({ page }) => {
  const project = await createProject(page.request);
  await page.goto(`/projects/${project.id}/files`);

  const root = mkdtempSync(join(tmpdir(), 'itpz-folder-'));
  const folder = join(root, 'Смета');
  mkdirSync(join(folder, 'ЭЦП'), { recursive: true });
  writeFileSync(join(folder, 'Раздел 9_ЛС 09-01-02.xlsx'), Buffer.from(Array.from({ length: 1000 }, (_, i) => (i * 31 + 7) & 0xff)));
  writeFileSync(join(folder, 'Пояснения.pdf'), Buffer.alloc(800, 5));
  writeFileSync(join(folder, 'ЭЦП', 'подпись 1.sig'), Buffer.from(SIGNATURE, 'base64'));

  try {
    await page.locator('label.pick_folder input[type=file]').setInputFiles(folder);
    const dialog = page.getByRole('dialog');
    const orphan = dialog.locator('.orphan', { hasText: 'подпись 1.sig' });
    await expect(orphan).toContainText('Найден по содержимому: Раздел 9_ЛС 09-01-02.xlsx');
    await expect(orphan).toContainText('Подписал: Тестов Тест Тестович (ООО Тест)');
    await expect(dialog.getByLabel('Файл для подписи подпись 1.sig')).toHaveValue('Раздел 9_ЛС 09-01-02.xlsx');
    await expect(dialog.getByRole('listitem').filter({ hasText: 'Раздел 9_ЛС 09-01-02.xlsx' })).toContainText('подпись 1.sig');
    await dialog.getByRole('button', { name: 'Загрузить 2 файла и 1 подпись' }).click();

    const row = (name: string) => page.locator('.file', { has: page.locator('a.file__name', { hasText: name }) });
    await expect(row('Раздел 9_ЛС 09-01-02.xlsx')).toContainText('подпись 1.sig');
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
});
