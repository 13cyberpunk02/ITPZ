/** Что удалось узнать о XML-записке до загрузки - чтобы сразу показать формат и подставить шифр. */
export interface NoteFileInfo {
  readonly version: string | null;
  readonly number: string | null;
  readonly problem: string | null;
}

/** Читает XML в браузере: учитывает кодировку из объявления (записки бывают в windows-1251). */
export async function inspectNoteFile(file: File): Promise<NoteFileInfo> {
  const bytes = new Uint8Array(await file.arrayBuffer());
  const head = new TextDecoder('latin1').decode(bytes.subarray(0, 200));
  const declared = /encoding\s*=\s*["']([\w-]+)["']/i.exec(head)?.[1] ?? 'utf-8';

  let text: string;
  try {
    text = new TextDecoder(declared).decode(bytes);
  } catch {
    text = new TextDecoder('utf-8').decode(bytes);
  }

  const document = new DOMParser().parseFromString(text, 'application/xml');
  if (document.getElementsByTagName('parsererror').length > 0 || !document.documentElement) {
    return { version: null, number: null, problem: 'Файл не читается как XML' };
  }

  const root = document.documentElement;
  if (root.localName !== 'ExplanatoryNote') {
    return { version: null, number: null, problem: `Это не пояснительная записка: корневой элемент «${root.localName}»` };
  }

  const version = root.getAttribute('SchemaVersion')?.trim() || null;
  const number = root.getElementsByTagName('ExplanatoryNoteNumber')[0]?.textContent?.trim() || null;

  return { version, number, problem: version ? null : 'В записке не указана версия формата' };
}
