import { createProject, expect, signIn, test } from './fixtures';

test.beforeEach(async ({ page }) => {
  await signIn(page.request);
  await page.request.put('/api/profile/settings', { data: { noteView: 'Document', autoSave: true } });
});

test('застройщик и технический заказчик: можно добавить оба, выбор варианта не сбрасывается', async ({ page }) => {
  const project = await createProject(page.request);
  await page.goto(`/projects/${project.id}`);

  // Повторяемый выбор - список с кнопкой для каждого варианта, а не «выберите один».
  const list = page.locator('section.group_list', { has: page.getByRole('button', { name: 'Сведения о застройщике' }) }).first();
  await list.getByRole('button', { name: 'Сведения о застройщике', exact: true }).click();
  await expect(list.locator('.entry-item')).toHaveCount(1);
  await list.getByRole('button', { name: 'Сведения о техническом заказчике', exact: true }).click();
  await expect(list.locator('.entry-item')).toHaveCount(2);
  await expect(list.locator('.entry-item__label')).toHaveText(['Сведения о застройщике', 'Сведения о техническом заказчике']);

  // Внутри застройщика - выбор варианта: после автосохранения он остаётся выбранным.
  const developer = list.locator('.entry-item').first();
  const option = developer.locator('.choice__option').first();
  await option.click();
  await expect(option.locator('input[type=radio]')).toBeChecked();
  await expect(page.locator('app-note-page .status')).toContainText('Сохранено в');
  await page.waitForTimeout(1500);
  await expect(option.locator('input[type=radio]')).toBeChecked();

  await page.reload();
  const reloaded = page.locator('section.group_list', { has: page.getByRole('button', { name: 'Сведения о застройщике' }) }).first();
  await expect(reloaded.locator('.entry-item__label')).toHaveText(['Сведения о застройщике', 'Сведения о техническом заказчике']);
});
