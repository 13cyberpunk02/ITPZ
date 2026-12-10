import { createProject, expect, saveSection, signInFresh, test, unique } from './fixtures';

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

test('«Документ»: раздел, который бывает один раз, показывается полями на месте - без карточки и перехода', async ({ page }) => {
  await signInFresh(page, 'Document');
  const project = await createProject(page.request);
  await page.goto(`/projects/${project.id}`);

  const signers = page.locator('[data-group="Signers"]').first();
  await signers.getByRole('button', { name: 'Добавить', exact: true }).click();
  const engineer = signers.locator('[data-group="ChiefProjectEngineer"]');
  await engineer.getByRole('button', { name: 'Добавить', exact: true }).click();

  // Поля главного инженера - сразу в разделе, без «Развернуть раздел».
  const surname = engineer.getByLabel('Фамилия');
  await expect(surname).toBeVisible();
  await expect(signers.locator('article.card')).toHaveCount(0);
  await surname.fill('Сипаткин');
  await saveSection(page);

  // В оглавлении раздел подписан по главному инженеру, а не «не заполнен».
  await page.reload();
  await expect(page.locator('.node__label', { hasText: 'Сипаткин' })).toBeVisible();
});

test('«Документ»: строка «Вы здесь» показывает раздел под ней, кнопка ведёт к незаполненным полям по очереди', async ({ page }) => {
  await signInFresh(page, 'Document');
  const project = await createProject(page.request);
  await page.goto(`/projects/${project.id}`);

  const signers = page.locator('[data-group="Signers"]').first();
  await signers.getByRole('button', { name: 'Добавить', exact: true }).click();
  const engineer = signers.locator('[data-group="ChiefProjectEngineer"]');
  await engineer.getByRole('button', { name: 'Добавить', exact: true }).click();
  const surname = engineer.getByLabel('Фамилия');
  await surname.evaluate((element) => element.scrollIntoView({ block: 'start' }));
  await expect(page.locator('app-here-bar')).toContainText('Главный инженер проекта');
  await expect(page.locator('app-here-bar')).toContainText('Сведения о лицах, подписавших документацию');

  // Пустой обязательный шифр записки - первое незаполненное: курсор встаёт в него, после заполнения - к следующему.
  const next = page.getByRole('button', { name: /К следующему незаполненному/ });
  await next.click();
  const code = page.getByLabel('Шифр пояснительной записки');
  await expect(code).toBeFocused();
  await code.fill('ПЗ-1');
  await saveSection(page);
  await next.click();
  await expect(code).not.toBeFocused();
  await expect(page.locator(':focus')).toHaveCount(1);
});

test('сводка записки: что заполнено и что нет, нажатие на раздел ведёт к нему', async ({ page }) => {
  await signInFresh(page, 'Document');
  const project = await createProject(page.request);
  await page.goto(`/projects/${project.id}`);

  await page.getByRole('button', { name: 'Сводка' }).click();
  const dialog = page.getByRole('dialog');
  await expect(dialog.getByText(/Заполнено 0 из \d+ обязательных разделов/)).toBeVisible();
  const signers = dialog.getByRole('button', { name: /Сведения о лицах, подписавших документацию/ });
  await expect(signers).toContainText('Не добавлено');
  await expect(signers).toContainText('обязательно');

  await signers.click();
  await expect(dialog).toBeHidden();
  await expect(page.locator('[data-group="Signers"]').first()).toBeInViewport();
});

test('«По разделам»: первое лицо в составе участников открывается сразу после добавления', async ({ page }) => {
  await signInFresh(page, 'Sections');
  // Документ раздела без участников: «Сведения о лицах…» показаны на странице документа, лица - отдельными страницами.
  const xml =
    '<?xml version="1.0" encoding="utf-8"?><ExplanatoryNote SchemaVersion="01.07"><LinearObject><ProjectDocumentation><Section4><SectionContent>' +
    '<Document><DocName>Тест</DocName><ProjectDocParticipants/></Document></SectionContent></Section4></ProjectDocumentation></LinearObject></ExplanatoryNote>';
  const response = await page.request.post('/api/workspaces/import', {
    multipart: { Note: { name: 'note.xml', mimeType: 'application/xml', buffer: Buffer.from(xml) }, Name: `Участники ${unique()}`, Code: `E2E-${unique()}`, Type: 'LinearObject', IsPublic: 'false' },
  });
  expect(response.ok(), await response.text()).toBeTruthy();
  const { id } = await response.json();

  const document = '/ExplanatoryNote[1]/LinearObject[1]/ProjectDocumentation[1]/Section4[1]/SectionContent[1]/Document[1]';
  await page.goto(`/projects/${id}?section=${encodeURIComponent(document)}`);
  await page.locator('[data-group="DocParticipant"]').getByRole('button', { name: 'Добавить', exact: true }).click();

  await expect(page).toHaveURL(/DocParticipant%5B1%5D|DocParticipant\[1\]/);
  await expect(page.getByLabel('Фамилия').first()).toBeVisible();
});
