import { createProject, createUser, expect, signIn, test, unique, USER_PASSWORD } from './fixtures';

test('проект из XML-файла записки в windows-1251', async ({ page }) => {
  await signIn(page.request);
  await page.goto('/projects');
  await page.getByRole('button', { name: 'Загрузить XML' }).click();

  const xml = '<?xml version="1.0" encoding="windows-1251"?><ExplanatoryNote SchemaVersion="01.07"><ExplanatoryNoteNumber>PZ-1251</ExplanatoryNoteNumber></ExplanatoryNote>';
  const dialog = page.getByRole('dialog');
  await dialog.locator('input[type=file]').setInputFiles({ name: 'старая.xml', mimeType: 'application/xml', buffer: Buffer.from(xml, 'latin1') });
  await expect(dialog).toContainText('Формат 01.07');
  await expect(dialog.locator('#code')).toHaveValue('PZ-1251');

  await dialog.locator('#name').fill(`Импорт ${unique()}`);
  await dialog.getByRole('button', { name: 'Создать' }).click();
  await expect(page).toHaveURL(/\/projects\/[0-9a-f-]{36}$/);
  await expect(page.getByLabel('Шифр пояснительной записки')).toHaveValue('PZ-1251');
});

test('владелец передаёт закрытый проект коллеге и возвращается к списку', async ({ page, browser }) => {
  await signIn(page.request);
  const suffix = unique();
  await createUser(page.request, `own-${suffix}`, 'Сидоров', 'Олег');
  await createUser(page.request, `col-${suffix}`, 'Колесова', suffix);
  await page.request.delete('/api/session');

  await signIn(page.request, `own-${suffix}`, USER_PASSWORD);
  const project = await createProject(page.request);
  await page.goto(`/projects/${project.id}`);
  await page.getByRole('button', { name: 'Ещё' }).click();
  await page.getByRole('menuitem', { name: 'Передать другому участнику' }).click();

  const dialog = page.getByRole('dialog');
  await dialog.getByLabel('Кому передать').fill(suffix);
  // Список обновляется после паузы в наборе - ждём именно нужного коллегу.
  await dialog.getByRole('option', { name: new RegExp(`col-${suffix}`) }).click();
  await expect(dialog).toContainText('вы перестанете его видеть');
  await dialog.getByRole('button', { name: /Передать:/ }).click();
  await expect(page).toHaveURL(/\/projects$/);

  const colleague = await browser.newContext();
  const colleaguePage = await colleague.newPage();
  await signIn(colleaguePage.request, `col-${suffix}`, USER_PASSWORD);
  await colleaguePage.goto(`/projects/${project.id}`);
  await expect(colleaguePage.getByRole('heading', { name: project.name })).toBeVisible();
  await colleague.close();
});
