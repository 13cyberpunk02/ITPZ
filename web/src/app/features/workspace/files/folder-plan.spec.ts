import { describe, expect, it } from 'vitest';
import { ProjectFile } from '../../../core/api/models';
import { planFolder } from './folder-plan';

/** Файл, как его отдаёт выбор папки: с путём относительно выбранной папки. */
function file(path: string, size = 10): File {
  const blob = new File([new Uint8Array(size)], path.split('/').pop()!);
  Object.defineProperty(blob, 'webkitRelativePath', { value: path });
  return blob;
}

function stored(folder: string, name: string, signatures: string[] = []): ProjectFile {
  return {
    id: `${folder}/${name}`,
    name,
    folder,
    extension: name.split('.').pop()!,
    size: 10,
    checksum: '00000000',
    status: 'Unlinked',
    createdAt: '',
    received: 10,
    signatures: signatures.map((signature, index) => ({ id: String(index), name: signature, size: 1, checksum: '00000000' })),
  } as ProjectFile;
}

const signaturesOf = (plan: ReturnType<typeof planFolder>, name: string): string[] =>
  plan.items.find((item) => item.name === name)!.signatures.map((signature) => signature.name);

describe('planFolder', () => {
  it('сопоставляет подписи по полному имени и по имени без расширения', () => {
    const plan = planFolder(
      [
        file('ПД/Письмо КГИОП.pdf'),
        file('ПД/Письмо КГИОП.p7s'),
        file('ПД/Письмо КГИОП(vis).pdf'),
        file('ПД/Смета.xlsx'),
        file('ПД/Смета.xlsx.sig'),
        file('ПД/Смета.xlsx.1.sig'),
        file('ПД/Задание.docx'),
        file('ПД/Задание_ГИП.sig'),
      ],
      [],
      '',
    );

    expect(plan.root).toBe('ПД');
    expect(plan.items.map((item) => item.name)).toEqual(['Задание.docx', 'Письмо КГИОП.pdf', 'Письмо КГИОП(vis).pdf', 'Смета.xlsx']);
    expect(signaturesOf(plan, 'Письмо КГИОП.pdf')).toEqual(['Письмо КГИОП.p7s']);
    expect(signaturesOf(plan, 'Письмо КГИОП(vis).pdf')).toEqual([]);
    expect(signaturesOf(plan, 'Смета.xlsx')).toEqual(['Смета.xlsx.1.sig', 'Смета.xlsx.sig']);
    expect(signaturesOf(plan, 'Задание.docx')).toEqual(['Задание_ГИП.sig']);
    expect(plan.orphans).toEqual([]);
  });

  it('подпись с номером сертификата перед именем файла: «<номер>_файл.gge.sig»', () => {
    const plan = planFolder(
      [
        file('ПД/Раздел ПД №9_СМ_ОСР №07-01.gge'),
        file('ПД/0198C5830093B3DCAE409F2A691822A596_Раздел ПД №9_СМ_ОСР №07-01.gge.sig'),
        file('ПД/02A1B2C3D4E5F6_Раздел ПД №9_СМ_ОСР №07-01.gge.sig'),
        file('ПД/07-01.gge'),
      ],
      [],
      '',
    );

    expect(signaturesOf(plan, 'Раздел ПД №9_СМ_ОСР №07-01.gge')).toEqual([
      '0198C5830093B3DCAE409F2A691822A596_Раздел ПД №9_СМ_ОСР №07-01.gge.sig',
      '02A1B2C3D4E5F6_Раздел ПД №9_СМ_ОСР №07-01.gge.sig',
    ]);
    expect(signaturesOf(plan, '07-01.gge')).toEqual([]);
    expect(plan.orphans).toEqual([]);
  });

  it('подпись из отдельной папки находит файл во всей выбранной папке, подпапки становятся папками архива', () => {
    const plan = planFolder([file('ПД/Раздел 3/ТС.pdf'), file('ПД/Подписи/ТС.pdf.sig')], [], 'Документация');

    expect(plan.items).toHaveLength(1);
    expect(plan.items[0].folder).toBe('Документация/Раздел 3');
    expect(signaturesOf(plan, 'ТС.pdf')).toEqual(['ТС.pdf.sig']);
  });

  it('неоднозначную или лишнюю подпись не прикрепляет, а показывает отдельно', () => {
    const plan = planFolder([file('ПД/Отчёт.pdf'), file('ПД/Отчёт.docx'), file('ПД/Отчёт.sig'), file('ПД/Чужая.sig')], [], '');

    expect(signaturesOf(plan, 'Отчёт.pdf')).toEqual([]);
    expect(signaturesOf(plan, 'Отчёт.docx')).toEqual([]);
    expect(plan.orphans.map((orphan) => [orphan.name, orphan.candidates])).toEqual([
      ['Отчёт.sig', ['Отчёт.pdf', 'Отчёт.docx']],
      ['Чужая.sig', []],
    ]);
  });

  it('уже загруженный файл не загружается заново, отмечаются подписи, которые у него уже есть', () => {
    const plan = planFolder([file('ПД/А.pdf'), file('ПД/А.pdf.sig'), file('ПД/А.pdf.2.sig')], [stored('', 'А.pdf', ['А.pdf.sig'])], '');

    expect(plan.items[0].existing?.id).toBe('/А.pdf');
    expect(plan.items[0].present).toEqual(['А.pdf.sig']);
  });

  it('служебные, пустые и слишком большие подписи пропускает', () => {
    const plan = planFolder([file('ПД/Thumbs.db'), file('ПД/~$Смета.xlsx'), file('ПД/Пусто.pdf', 0), file('ПД/Большая.sig', 2 * 1024 * 1024)], [], '');

    expect(plan.items).toEqual([]);
    expect(plan.skipped.map((skip) => skip.reason)).toEqual(['пустой файл', 'подпись больше 1 МБ']);
  });
  it('копия браузера «(1)», пробел перед расширением и пробелы по краям имени не мешают сопоставлению', () => {
    const plan = planFolder(
      [
        file('ПД/Раздел ПД №9_ПИР_Смета №2 Ордж.xls'),
        file('ПД/0198C5830093B3DCAE409F2A691822A596_Раздел ПД №9_ПИР_Смета №2 Ордж.xls (1).sig'),
        file('ПД/Раздел ПД №9_СМ_ЛС №09-01-02.xlsx'),
        file('ПД/0198C5830093B3DCAE409F2A691822A596_Раздел ПД №9_СМ_ЛС №09-01-02.xlsx (1).sig'),
        file('ПД/Водоканал_отсут.Охр.Зон_Исх-1119_42 от 28.10.2024.pdf'),
        file('ПД/ 01 Водоканал_отсут.Охр.Зон_Исх-1119_42 от 28.10.2024 .pdf.sig'),
      ],
      [],
      '',
    );
    expect(plan.orphans).toEqual([]);
    expect(plan.skipped).toEqual([]);
    expect(signaturesOf(plan, 'Раздел ПД №9_ПИР_Смета №2 Ордж.xls')).toHaveLength(1);
    expect(signaturesOf(plan, 'Раздел ПД №9_СМ_ЛС №09-01-02.xlsx')).toHaveLength(1);
    // Пробел в начале имени убран - иначе сервер не примет подпись.
    expect(signaturesOf(plan, 'Водоканал_отсут.Охр.Зон_Исх-1119_42 от 28.10.2024.pdf')).toEqual(['01 Водоканал_отсут.Охр.Зон_Исх-1119_42 от 28.10.2024 .pdf.sig']);
  });
});
