import { ProjectFile } from '../../../core/api/models';

/** Расширения открепленных подписей. */
export const SIGNATURE_EXTENSIONS = new Set(['sig', 'sgn', 'p7s', 'sign']);

/** Служебные файлы Windows, macOS и Office - не загружаются. */
const JUNK = /^(thumbs\.db|desktop\.ini|\.ds_store|~\$.*|\..*)$/i;

/** Ограничения сервера: подпись до 1 МБ, имя без запрещённых символов и пробелов по краям. */
const MAX_SIGNATURE_SIZE = 1024 * 1024;
const FORBIDDEN = /[\\/:*?"<>|]/;

export interface PlanSignature {
  readonly blob: File;
  readonly name: string;
  /** Путь в выбранной папке - чтобы человек видел, откуда подпись. */
  readonly path: string;
}

export interface PlanItem {
  readonly key: string;
  readonly blob: File;
  readonly name: string;
  /** Папка в архиве проекта. */
  readonly folder: string;
  readonly signatures: readonly PlanSignature[];
  /** Такой файл уже есть в проекте: загружать заново не нужно, только недостающие подписи. */
  readonly existing: ProjectFile | null;
  /** Подписи, которые у существующего файла уже есть (по имени), - не добавляются повторно. */
  readonly present: readonly string[];
}

export interface PlanSkip {
  readonly path: string;
  readonly reason: string;
}

export interface FolderPlan {
  /** Имя выбранной папки. */
  readonly root: string;
  readonly items: readonly PlanItem[];
  /** Подписи, для которых не нашлось файла (или нашлось несколько подходящих). */
  readonly orphans: readonly (PlanSignature & { readonly candidates: readonly string[] })[];
  readonly skipped: readonly PlanSkip[];
}

export function extensionOf(name: string): string {
  const dot = name.lastIndexOf('.');
  return dot > 0 ? name.slice(dot + 1).toLowerCase() : '';
}

function stem(name: string): string {
  const dot = name.lastIndexOf('.');
  return dot > 0 ? name.slice(0, dot) : name;
}

function joinFolder(...parts: readonly string[]): string {
  return parts
    .flatMap((part) => part.replace(/\\/g, '/').split('/'))
    .map((part) => part.trim())
    .filter(Boolean)
    .join('/');
}

/** Путь файла внутри выбранной папки: «Корень/Раздел 3/файл.pdf» → корень, папка «Раздел 3», имя. */
function split(file: File): { root: string; dir: string; name: string; path: string } {
  const relative = (file.webkitRelativePath || file.name).replace(/\\/g, '/');
  const parts = relative.split('/');
  const name = parts.pop() ?? file.name;
  const root = parts.length > 0 ? parts.shift()! : '';
  return { root, dir: parts.join('/'), name, path: parts.length > 0 ? `${parts.join('/')}/${name}` : name };
}

/** text начинается с part, и дальше идёт разделитель (точка, «_», пробел, «-», скобка). */
function startsWithPart(text: string, part: string): boolean {
  return text.startsWith(part) && /^[._\s(-]/.test(text.slice(part.length));
}

/** text заканчивается на part, и перед ним разделитель: «0198C583…_Раздел 9.gge» заканчивается на «Раздел 9.gge». */
function endsWithPart(text: string, part: string): boolean {
  return text.endsWith(part) && /[._\s)-]$/.test(text.slice(0, text.length - part.length));
}

/** Без регистра, лишних пробелов и пробела перед точкой: «Письмо от 28.10.2024 .pdf» = «письмо от 28.10.2024.pdf». */
function normalize(name: string): string {
  return name.toLowerCase().replace(/\s+/g, ' ').replace(/ \./g, '.').trim();
}

/**
 * Насколько подпись подходит файлу: полное имя («файл.pdf.sig», «файл.pdf.1.sig», «<номер сертификата>_файл.pdf.sig») -
 * лучше всего, имя без расширения («файл.sig», «файл.p7s», «файл_подпись ГИП.sig») - хуже. 0 - не подходит.
 */
function score(signature: string, file: string): number {
  const full = normalize(file);
  const base = normalize(stem(file));
  // «файл.xls (1).sig» - браузер дописывает номер копии при повторном скачивании.
  const signatureBase = normalize(stem(signature).replace(/(\s*\(\d+\))+$/, ''));
  if (signatureBase === full) return 4;
  if (startsWithPart(signatureBase, full) || endsWithPart(signatureBase, full)) return 3;
  if (signatureBase === base) return 2;
  if (startsWithPart(signatureBase, base) || endsWithPart(signatureBase, base)) return 1;
  return 0;
}

/**
 * Файлы, которым подпись подходит лучше всего. Несколько - если не различить: «Отчёт.sig» при «Отчёт.pdf»
 * и «Отчёт.docx». При частичном совпадении («Отчёт.pdf.1.sig») выигрывает самое длинное имя файла.
 */
function best<T extends { name: string }>(signature: string, files: readonly T[]): T[] {
  let top = 0;
  let found: T[] = [];
  for (const file of files) {
    const value = score(signature, file.name);
    if (value === 0 || value < top) continue;
    if (value > top) {
      top = value;
      found = [];
    }
    found.push(file);
  }
  if (found.length > 1 && (top === 3 || top === 1)) {
    // Длина совпавшей части: полное имя при оценке 3, имя без расширения при оценке 1.
    const matched = (file: T): number => (top === 3 ? file.name : stem(file.name)).length;
    const longest = Math.max(...found.map(matched));
    const longer = found.filter((file) => matched(file) === longest);
    if (longer.length === 1) return longer;
  }
  return found;
}

/**
 * План загрузки папки: какие файлы загрузить, с какими подписями, что пропустить.
 * Подпись ищется сначала среди файлов той же папки, затем - во всей выбранной папке (подписи бывают сложены отдельно).
 * Подпагки сохраняются как папки архива, перед ними - папка из поля «Папка в архиве».
 */
export function planFolder(files: readonly File[], existing: readonly ProjectFile[], base: string): FolderPlan {
  const skipped: PlanSkip[] = [];
  const data: { blob: File; dir: string; name: string; path: string }[] = [];
  const signatures: { blob: File; dir: string; name: string; path: string }[] = [];
  let root = '';

  for (const original of files) {
    const info = split(original);
    root ||= info.root;
    if (JUNK.test(info.name)) continue;
    // Пробелы по краям имени сервер не принимает - убираем их (« 01 Письмо.pdf.sig» → «01 Письмо.pdf.sig»).
    const name = info.name.trim();
    const blob = name === info.name ? original : new File([original], name, { type: original.type, lastModified: original.lastModified });
    info.name = name;
    if (FORBIDDEN.test(name) || name.length === 0 || name.length > 255) {
      skipped.push({ path: info.path, reason: 'недопустимое имя файла' });
      continue;
    }
    if (blob.size === 0) {
      skipped.push({ path: info.path, reason: 'пустой файл' });
      continue;
    }
    if (SIGNATURE_EXTENSIONS.has(extensionOf(info.name))) {
      if (blob.size > MAX_SIGNATURE_SIZE) skipped.push({ path: info.path, reason: 'подпись больше 1 МБ' });
      else signatures.push({ blob, ...info });
      continue;
    }
    data.push({ blob, ...info });
  }

  const attached = new Map<(typeof data)[number], PlanSignature[]>(data.map((file) => [file, []]));
  const orphans: (PlanSignature & { candidates: readonly string[] })[] = [];

  for (const signature of signatures) {
    const plan: PlanSignature = { blob: signature.blob, name: signature.name, path: signature.path };
    const near = best(signature.name, data.filter((file) => file.dir === signature.dir));
    const found = near.length > 0 ? near : best(signature.name, data);
    if (found.length === 1) attached.get(found[0])!.push(plan);
    else orphans.push({ ...plan, candidates: found.map((file) => file.path) });
  }

  const known = new Map(existing.filter((file) => file.status !== 'Uploading').map((file) => [`${file.folder}/${file.name}`.toLowerCase(), file]));
  const items: PlanItem[] = data
    .map((file) => {
      const folder = joinFolder(base, file.dir);
      const found = known.get(`${folder}/${file.name}`.toLowerCase()) ?? null;
      const own = attached.get(file)!.sort((a, b) => a.name.localeCompare(b.name, 'ru'));
      const present = found ? own.filter((signature) => found.signatures.some((candidate) => candidate.name.toLowerCase() === signature.name.toLowerCase())).map((signature) => signature.name) : [];
      return { key: file.path, blob: file.blob, name: file.name, folder, signatures: own, existing: found, present };
    })
    .sort((a, b) => a.folder.localeCompare(b.folder, 'ru') || a.name.localeCompare(b.name, 'ru'));

  // Две подписи с одним именем у одного файла сервер не примет: вторая - в «не сопоставлены».
  for (const item of items) {
    const seen = new Set<string>();
    for (const signature of [...item.signatures]) {
      const key = signature.name.toLowerCase();
      if (seen.has(key)) {
        (item.signatures as PlanSignature[]).splice(item.signatures.indexOf(signature), 1);
        orphans.push({ ...signature, candidates: [] });
      }
      seen.add(key);
    }
  }

  return { root, items, orphans: orphans.sort((a, b) => a.path.localeCompare(b.path, 'ru')), skipped };
}
