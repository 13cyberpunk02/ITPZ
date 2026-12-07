import { createProject, expect, saveSection, signIn, signInFresh, test } from './fixtures';

// Администратор - всегда с настройками по умолчанию: вид «Документ», автосохранение.
test.beforeEach(async ({ page }) => {
  await signIn(page.request);
  await page.request.put('/api/profile/settings', { data: { noteView: 'Document', autoSave: true } });
});

test('новый проект через окно, правка раздела сохраняется', async ({ page }) => {
  await page.goto('/projects');
  await page.getByRole('button', { name: 'Новый проект' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.locator('#name').fill('Котельная из теста');
  await dialog.locator('#code').fill('Т-01');
  await dialog.getByRole('button', { name: 'Создать' }).click();
  await expect(page).toHaveURL(/\/projects\/[0-9a-f-]{36}$/);
  await expect(page.getByRole('heading', { name: 'Котельная из теста' })).toBeVisible();

  // Вид по умолчанию - «Документ» с автосохранением: кнопка не нужна, через секунду - «Сохранено».
  const number = page.getByLabel('Шифр пояснительной записки');
  await number.fill('ПЗ-777');
  await expect(page.getByRole('region', { name: 'Несохранённые изменения' })).toBeHidden();
  await expect(page.locator('app-note-page .status')).toContainText('Сохранено в');

  await page.reload();
  await expect(page.getByLabel('Шифр пояснительной записки')).toHaveValue('ПЗ-777');
});

test('дата: выбор в календаре и ввод с клавиатуры без зависания, значение сохраняется', async ({ page }) => {
  const project = await createProject(page.request);
  await page.goto(`/projects/${project.id}`);

  // Раздел «Сведения о внесении изменений» и в нём одна запись - в виде «Документ» обе раскрываются на месте.
  await page.locator('[data-group]', { hasText: 'Сведения о внесении изменений в проектную документацию' }).getByRole('button', { name: 'Добавить' }).click();
  await page.locator('[data-group]', { hasText: 'Сведения о внесении изменения' }).last().getByRole('button', { name: 'Добавить' }).click();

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
  // Запись подписана датой прямо в заголовке своей карточки.
  await expect(page.locator('article.card .card__title', { hasText: '15.03.2026' }).first()).toBeVisible();
});

test('проверка: переход от ошибки к полю', async ({ page }) => {
  const project = await createProject(page.request);
  await page.goto(`/projects/${project.id}`);
  await page.getByRole('button', { name: 'Проверить' }).click();
  await expect(page).toHaveURL(/\/checks$/);

  await page.locator('a.problem', { hasText: 'Шифр' }).first().click();
  await expect(page).toHaveURL(new RegExp(`/projects/${project.id}`));
  await expect(page.getByLabel('Шифр пояснительной записки')).toBeFocused();
});

test('документы подписаны наименованием, номером и датой, а не «Документ №…»', async ({ page }) => {
  await signInFresh(page, 'Sections');
  const project = await createProject(page.request);
  const content = `/api/workspaces/${project.id}/content`;
  const put = async (path: string, items: object[]): Promise<void> => {
    const node = await (await page.request.get(content, { params: { path } })).json();
    const response = await page.request.put(content, { params: { path }, data: { fingerprint: node.fingerprint, items } });
    expect(response.ok()).toBeTruthy();
  };
  const list = '/ExplanatoryNote[1]/ProjectDecisionDocuments[1]';
  await put('/ExplanatoryNote[1]', [{ name: 'ProjectDecisionDocuments' }]);
  await put(list, [{ name: 'Document' }]);
  await put(`${list}/Document[1]`, [
    { name: 'DocName', value: 'Задание на проектирование' },
    { name: 'DocNumber', value: 'ЗП-15' },
    { name: 'DocDate', value: '2026-03-10' },
  ]);

  await page.goto(`/projects/${project.id}?section=${encodeURIComponent(list)}`);
  const entry = page.locator('[data-group="Document"] .entry__open').first();
  await expect(entry.locator('.entry__label')).toHaveText('Задание на проектирование № ЗП-15 от 10.03.2026');
  await expect(entry.locator('.entry__title')).toHaveText('Документ №1');

  await entry.click();
  await expect(page.getByRole('heading', { name: 'Задание на проектирование № ЗП-15 от 10.03.2026' })).toBeVisible();
  await expect(page.locator('.crumbs [aria-current="page"]')).toHaveText('Задание на проектирование № ЗП-15 от 10.03.2026');
  // Сам перечень подписан своим названием, а не именем вложенного документа.
  await expect(page.locator('.crumbs .crumb').nth(1)).toHaveText(/^Перечень документов/);
  await expect(page.locator('app-section-editor tui-loader').first()).not.toHaveAttribute('aria-busy', 'true');
  await expect(page.locator('.node__label', { hasText: 'Задание на проектирование' })).toBeVisible();
  if (process.env['E2E_SHOTS']) await page.screenshot({ path: `${process.env['E2E_SHOTS']}/documents.png` });
});
