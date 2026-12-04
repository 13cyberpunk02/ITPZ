import { AttributeDef, ChildElement, ContentItem, ContentItemInput, ContentNode, Particle, SchemaElement, SimpleType } from '../../../core/api/models';

/** Поле формы: простой элемент, атрибут или текст раздела. */
export interface FieldDef {
  /** name - для элемента, @name - для атрибута, #text - для текста раздела. */
  readonly key: string;
  readonly name: string;
  readonly label: string;
  readonly annotation: string | null;
  readonly type: SimpleType;
  readonly required: boolean;
  readonly fixed: string | null;
  /** Сколько значений можно ввести (null - без ограничения). 1 - обычное поле. */
  readonly max: number | null;
}

export type Block =
  | { readonly kind: 'field'; readonly field: FieldDef }
  | { readonly kind: 'sections'; readonly element: ChildElement }
  | { readonly kind: 'choice'; readonly key: string; readonly required: boolean; readonly options: readonly ChoiceOption[] };

export interface ChoiceOption {
  readonly label: string;
  readonly blocks: readonly Block[];
  /** Имена элементов варианта - по ним определяется выбранный вариант. */
  readonly names: readonly string[];
}

/** Вложенный раздел в форме: существующий (keep) или добавленный, но ещё не сохранённый. */
export interface SectionEntry {
  readonly name: string;
  readonly keep: string | null;
  readonly title: string | null;
  readonly problemCount: number;
}

export interface SectionState {
  readonly values: Readonly<Record<string, readonly string[]>>;
  readonly choices: Readonly<Record<string, number>>;
  readonly sections: Readonly<Record<string, readonly SectionEntry[]>>;
}

const fieldOf = (element: ChildElement): FieldDef => ({
  key: element.name,
  name: element.name,
  label: element.label,
  annotation: element.annotation !== element.label ? element.annotation : null,
  type: element.value!,
  required: element.minOccurs > 0,
  fixed: element.fixedValue,
  max: element.maxOccurs,
});

const attributeOf = (attribute: AttributeDef): FieldDef => ({
  key: `@${attribute.name}`,
  name: attribute.name,
  label: attribute.annotation ?? attribute.name,
  annotation: null,
  type: attribute.type,
  required: attribute.isRequired,
  fixed: attribute.fixedValue,
  max: 1,
});

function namesOf(particle: Particle): string[] {
  return particle.kind === 'element' ? [particle.element.name] : particle.items.flatMap(namesOf);
}

function labelOf(particle: Particle): string {
  if (particle.kind === 'element') return particle.element.label;
  const labels = particle.items.slice(0, 2).map(labelOf);
  return particle.items.length > 2 ? `${labels.join(', ')} и др.` : labels.join(', ');
}

function blocksOf(particle: Particle, prefix: string, optional = false): Block[] {
  switch (particle.kind) {
    case 'element': {
      const element = optional && particle.element.minOccurs > 0 ? { ...particle.element, minOccurs: 0 } : particle.element;
      return [element.isComplex || !element.value ? { kind: 'sections', element } : { kind: 'field', field: fieldOf(element) }];
    }
    case 'sequence':
      return particle.items.flatMap((item, index) => blocksOf(item, `${prefix}.${index}`, optional || particle.minOccurs === 0));
    case 'choice':
      return [
        {
          kind: 'choice',
          key: prefix,
          required: !optional && particle.minOccurs > 0,
          options: particle.items.map((item, index) => ({
            label: labelOf(item),
            names: namesOf(item),
            blocks: blocksOf(item, `${prefix}.${index}`),
          })),
        },
      ];
  }
}

/** Форма раздела: атрибуты и текст, затем содержимое в порядке схемы. */
export function buildBlocks(schema: SchemaElement): Block[] {
  const complex = schema.complex;
  if (!complex) return [];

  const blocks: Block[] = complex.attributes.filter((attribute) => attribute.name !== 'SchemaVersion').map((attribute) => ({ kind: 'field', field: attributeOf(attribute) }));

  if (complex.text) {
    blocks.push({
      kind: 'field',
      field: { key: '#text', name: '#text', label: 'Значение', annotation: null, type: complex.text, required: true, fixed: null, max: 1 },
    });
  }

  if (complex.content) {
    blocks.push(...blocksOf(complex.content, 'c'));
  }

  return blocks;
}

/** Все поля и группы разделов с учётом вложенности вариантов выбора. */
function* walk(blocks: readonly Block[]): Generator<Block> {
  for (const block of blocks) {
    yield block;
    if (block.kind === 'choice') {
      for (const option of block.options) yield* walk(option.blocks);
    }
  }
}

export function initialState(blocks: readonly Block[], node: ContentNode): SectionState {
  const values: Record<string, string[]> = {};
  const choices: Record<string, number> = {};
  const sections: Record<string, SectionEntry[]> = {};
  const present = new Set(node.items.map((item) => item.name));

  for (const block of walk(blocks)) {
    switch (block.kind) {
      case 'field': {
        const { key, name, fixed } = block.field;
        if (key.startsWith('@')) values[key] = [node.attributes[name] ?? fixed ?? ''];
        else if (key === '#text') values[key] = [node.text ?? ''];
        else {
          const found = node.items.filter((item) => item.name === name && !item.isSection).map((item) => item.value ?? '');
          values[key] = found.length > 0 ? found : [fixed ?? ''];
        }
        break;
      }
      case 'sections':
        sections[block.element.name] = node.items.filter((item: ContentItem) => item.name === block.element.name).map(toEntry);
        break;
      case 'choice':
        choices[block.key] = block.options.findIndex((option) => option.names.some((name) => present.has(name)));
        break;
    }
  }

  return { values, choices, sections };
}

const toEntry = (item: ContentItem): SectionEntry => ({ name: item.name, keep: item.path, title: item.title, problemCount: item.problemCount });

/** Видимые сейчас блоки: в вариантах выбора - только выбранный. */
export function* visible(blocks: readonly Block[], choices: Readonly<Record<string, number>>): Generator<Block> {
  for (const block of blocks) {
    yield block;
    if (block.kind === 'choice') {
      const option = block.options[choices[block.key] ?? -1];
      if (option) yield* visible(option.blocks, choices);
    }
  }
}

/** Тело запроса на сохранение раздела. */
export function toChanges(blocks: readonly Block[], state: SectionState, fingerprint: string) {
  const attributes: Record<string, string | null> = {};
  const items: ContentItemInput[] = [];
  let text: string | null | undefined;
  let hasContent = false;

  for (const block of visible(blocks, state.choices)) {
    if (block.kind === 'field') {
      const { key, name, fixed } = block.field;
      const values = state.values[key] ?? [];

      if (key.startsWith('@')) {
        if (!fixed) attributes[name] = values[0]?.trim() || null;
      } else if (key === '#text') {
        text = values[0] ?? '';
      } else {
        hasContent = true;
        for (const value of values) {
          if (value.trim() !== '') items.push({ name, value });
        }
      }
    } else if (block.kind === 'sections') {
      hasContent = true;
      for (const entry of state.sections[block.element.name] ?? []) {
        items.push({ name: entry.name, keep: entry.keep });
      }
    } else {
      hasContent = true;
    }
  }

  return {
    fingerprint,
    attributes: Object.keys(attributes).length > 0 ? attributes : undefined,
    text,
    items: hasContent ? items : undefined,
  };
}

/** Ключ поля для ошибки проверки: значение (/A[1]/Name[2]) или атрибут (/A[1]/@id). */
export function problemTarget(sectionPath: string, problemPath: string): { key: string; index: number } | null {
  if (!problemPath.startsWith(`${sectionPath}/`)) return null;
  const rest = problemPath.slice(sectionPath.length + 1);

  if (rest.startsWith('@')) return { key: rest, index: 0 };

  const match = /^([^/[\]]+)\[(\d+)\]$/.exec(rest);
  return match ? { key: match[1], index: Number(match[2]) - 1 } : null;
}

export const sameState = (a: SectionState, b: SectionState): boolean => JSON.stringify(a) === JSON.stringify(b);

/** Описание дочернего элемента по имени (в любой глубине последовательностей и вариантов). */
export function findChild(schema: SchemaElement, name: string): ChildElement | null {
  const search = (particle: Particle | null | undefined): ChildElement | null => {
    if (!particle) return null;
    if (particle.kind === 'element') return particle.element.name === name ? particle.element : null;
    for (const item of particle.items) {
      const found = search(item);
      if (found) return found;
    }
    return null;
  };

  return search(schema.complex?.content);
}

/** Номер экземпляра из последнего шага адреса: /A[1]/B[3] → 3. */
export function indexOf(path: string): number {
  const match = /\[(\d+)\]$/.exec(path);
  return match ? Number(match[1]) : 1;
}

/** Подпись вложенного раздела: «Документ №2 · Задание на проектирование». */
export function sectionCaption(element: ChildElement | null, item: { name: string; path: string; title: string | null }): { label: string; title: string | null } {
  const base = element?.label ?? item.name;
  const repeated = element ? element.maxOccurs !== 1 : true;
  return { label: repeated ? `${base} №${indexOf(item.path)}` : base, title: readableTitle(item.title) };
}

/** Подпись раздела по его значению: дата из записки (ГГГГ-ММ-ДД) показывается привычно - ДД.ММ.ГГГГ. */
export function readableTitle(title: string | null): string | null {
  const date = title ? /^(\d{4})-(\d{2})-(\d{2})$/.exec(title.trim()) : null;
  return date ? `${date[3]}.${date[2]}.${date[1]}` : title;
}

export const ROOT_LABEL = 'Общие сведения';
