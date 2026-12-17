import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { createProject, expect, signInFresh, test } from './fixtures';

test.beforeEach(async ({ page }) => signInFresh(page, 'Document'));

test('резервная копия: скачивается в проекте и восстанавливается новым проектом со всеми файлами и подписями', async ({ page }) => {
  const project = await createProject(page.request);

  // Файл в папке и подпись к нему - через API, как их загружает страница «Файлы».
  const data = Buffer.alloc(20_000, 9);
  const started = await (await page.request.post(`/api/workspaces/${project.id}/files`, { data: { name: 'Смета.xlsx', folder: 'Раздел 9', size: data.length } })).json();
  const fileId = started.file.id as string;
  expect((await page.request.put(`/api/workspaces/${project.id}/files/${fileId}/parts/1`, { data, headers: { 'Content-Type': 'application/octet-stream' } })).ok()).toBeTruthy();
  expect((await page.request.post(`/api/workspaces/${project.id}/files/${fileId}/complete`)).ok()).toBeTruthy();
  expect(
    (await page.request.post(`/api/workspaces/${project.id}/files/${fileId}/signatures`, { multipart: { signature: { name: 'Смета.xlsx.sig', mimeType: 'application/octet-stream', buffer: Buffer.from('подпись') } } })).ok(),
  ).toBeTruthy();

  // Пункт меню «Скачать» ведёт на копию.
  await page.goto(`/projects/${project.id}`);
  await page.getByRole('button', { name: 'Скачать' }).click();
  const link = page.getByRole('menuitem', { name: /Резервная копия проекта/ });
  await expect(link).toHaveAttribute('href', `/api/workspaces/${project.id}/backup`);
  await page.keyboard.press('Escape');

  const backup = await page.request.get(`/api/workspaces/${project.id}/backup`);
  expect(backup.ok()).toBeTruthy();
  const folder = mkdtempSync(join(tmpdir(), 'itpz-backup-'));
  const path = join(folder, `${project.code}.itpz`);
  writeFileSync(path, await backup.body());

  try {
    await page.goto('/projects');
    await page.getByRole('button', { name: 'Восстановить из копии' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.locator('input[type=file]').setInputFiles(path);
    await expect(dialog).toContainText(`Проект «${project.name}»`);
    await dialog.getByRole('button', { name: 'Восстановить' }).click();

    await expect(page).toHaveURL(/\/projects\/[0-9a-f-]{36}/);
    expect(page.url()).not.toContain(project.id);
    await expect(page.getByRole('heading', { name: project.name })).toBeVisible();

    await page.locator('a[tuiTab]', { hasText: 'Файлы' }).click();
    const row = page.locator('.file', { has: page.locator('a.file__name', { hasText: 'Смета.xlsx' }) });
    await expect(row).toContainText('Смета.xlsx.sig');
    await expect(page.locator('.folder-group__name', { hasText: 'Раздел 9' })).toBeVisible();
  } finally {
    rmSync(folder, { recursive: true, force: true });
  }
});

test('восстановление: чужой файл отклоняется сразу, без загрузки', async ({ page }) => {
  const folder = mkdtempSync(join(tmpdir(), 'itpz-backup-'));
  const path = join(folder, 'не копия.itpz');
  writeFileSync(path, 'просто текст');
  try {
    await page.goto('/projects');
    await page.getByRole('button', { name: 'Восстановить из копии' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.locator('input[type=file]').setInputFiles(path);
    await expect(dialog).toContainText('Это не резервная копия проекта ITPZ');
    await expect(dialog.getByRole('button', { name: 'Восстановить' })).toBeDisabled();
  } finally {
    rmSync(folder, { recursive: true, force: true });
  }
});
