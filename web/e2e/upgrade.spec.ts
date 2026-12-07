import { expect, signIn, test, unique } from './fixtures';

test.beforeEach(async ({ page }) => signIn(page.request));

test('перевод проекта на новую версию формата: просмотр, перевод и возврат', async ({ page }) => {
  const formats: { id: number; version: string }[] = await (await page.request.get('/api/formats?active=true')).json();
  const old = formats.find((format) => format.version === '01.06');
  test.skip(!old, 'Версия 01.06 выключена');

  const created = await page.request.post('/api/workspaces', { data: { name: `Старая ${unique()}`, code: 'UP-1', type: 'IndustrialObject', formatId: old!.id } });
  const project = await created.json();
  const root = await (await page.request.get(`/api/workspaces/${project.id}/content`)).json();
  await page.request.put(`/api/workspaces/${project.id}/content`, {
    data: { fingerprint: root.fingerprint, items: [{ name: 'ExplanatoryNoteNumber', value: 'ПЗ-СТАРАЯ' }] },
  });

  await page.goto(`/projects/${project.id}`);
  await expect(page.locator('.meta')).toContainText('формат 01.06');
  await page.locator('button.newer').click();

  const dialog = page.getByRole('dialog');
  await expect(dialog).toContainText('Перенесётся 1 заполненное значение');
  await expect(dialog).toContainText('Прежняя записка сохранится');
  await dialog.getByRole('button', { name: /^Перевести на/ }).click();

  await expect(page.locator('.meta')).not.toContainText('формат 01.06');
  const banner = page.getByRole('region', { name: 'Перевод на новую версию формата' });
  await expect(banner).toContainText('Проект переведён с формата 01.06');
  await expect(page.getByLabel('Шифр пояснительной записки')).toHaveValue('ПЗ-СТАРАЯ');

  await banner.getByRole('button', { name: 'Вернуть 01.06' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Вернуть 01.06' }).click();
  await expect(page.locator('.meta')).toContainText('формат 01.06');
  await expect(banner).toBeHidden();
  await expect(page.getByLabel('Шифр пояснительной записки')).toHaveValue('ПЗ-СТАРАЯ');
});
