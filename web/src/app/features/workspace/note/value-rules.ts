import { SimpleType } from '../../../core/api/models';
import { plural } from '../../../shared/text';

const TEXT_TYPES = new Set(['string', 'normalizedString', 'token', 'anyURI', 'anyUri', 'language', 'Name', 'NCName', 'ID', 'IDREF', 'name', 'nCName', 'id', 'idRef']);

const patterns = new Map<string, RegExp | null>();

/** Шаблон XSD всегда описывает значение целиком. Классы \c, \i и вычитание классов в JS не поддерживаются - такие шаблоны пропускаются. */
function compile(pattern: string): RegExp | null {
  if (!patterns.has(pattern)) {
    try {
      patterns.set(pattern, new RegExp(`^(?:${pattern})$`, 'u'));
    } catch {
      patterns.set(pattern, null);
    }
  }

  return patterns.get(pattern) ?? null;
}

const collapse = (value: string): string => value.trim().split(/\s+/).filter(Boolean).join(' ');

function baseTypeProblem(value: string, baseType: string): string | null {
  switch (baseType) {
    case 'date': {
      if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) return 'нужна дата в виде ГГГГ-ММ-ДД';
      const [y, m, d] = value.split('-').map(Number);
      const date = new Date(Date.UTC(y, m - 1, d));
      return date.getUTCFullYear() === y && date.getUTCMonth() === m - 1 && date.getUTCDate() === d ? null : `даты ${value} не существует`;
    }
    case 'gYear':
      return /^\d{4}$/.test(value) ? null : 'нужен год из четырёх цифр';
    case 'integer':
    case 'int':
    case 'long':
    case 'short':
      return /^[+-]?\d+$/.test(value) ? null : 'нужно целое число';
    case 'positiveInteger':
      return /^\+?\d+$/.test(value) && /[1-9]/.test(value) ? null : 'нужно целое число больше нуля';
    case 'nonNegativeInteger':
      return /^\+?\d+$/.test(value) ? null : 'нужно целое неотрицательное число';
    case 'decimal':
    case 'double':
    case 'float':
      return /^[+-]?(\d+(\.\d*)?|\.\d+)$/.test(value) ? null : 'нужно число (дробная часть - через точку)';
    case 'boolean':
      return ['true', 'false', '1', '0'].includes(value) ? null : 'нужно «да» или «нет»';
    default:
      return null;
  }
}

function compare(value: string, limit: string): number {
  const left = Number(value);
  const right = Number(limit);
  return Number.isFinite(left) && Number.isFinite(right) ? Math.sign(left - right) : value.localeCompare(limit);
}

/** Пустое значение допустимо только для необязательного поля; для обязательного - «не заполнено». */
export function isEmptyAllowed(type: SimpleType): boolean {
  return !(type.enumeration.length > 0 || (type.minLength ?? 0) > 0 || (type.length ?? 0) > 0 || !TEXT_TYPES.has(type.baseType) || type.patterns.length > 0);
}

/** Проверка значения по правилам схемы: понятная причина или null. Те же правила, что и на сервере. */
export function checkValue(raw: string, type: SimpleType): string | null {
  const value = type.baseType === 'string' ? raw : collapse(raw);

  if (value.trim() === '') {
    return isEmptyAllowed(type) ? null : 'не заполнено';
  }

  const baseProblem = baseTypeProblem(value, type.baseType);
  if (baseProblem) return baseProblem;

  if (type.enumeration.length > 0 && !type.enumeration.some((option) => option.value === value)) {
    return `значение «${value}» не из списка допустимых`;
  }

  const length = [...new Intl.Segmenter('ru', { granularity: 'grapheme' }).segment(value)].length;

  if (type.length !== null && length !== type.length) {
    return `должно быть ровно ${plural(type.length, 'символ', 'символа', 'символов')}`;
  }

  if (type.minLength !== null && length < type.minLength) {
    return `не короче ${plural(type.minLength, 'символа', 'символов', 'символов')}`;
  }

  if (type.maxLength !== null && length > type.maxLength) {
    return `не длиннее ${plural(type.maxLength, 'символа', 'символов', 'символов')} (сейчас ${length})`;
  }

  for (const pattern of type.patterns) {
    const regex = compile(pattern);
    if (regex && !regex.test(value)) {
      return `значение «${value}» не подходит под требуемый формат`;
    }
  }

  if (type.minInclusive !== null && compare(value, type.minInclusive) < 0) {
    return `не меньше ${type.minInclusive}`;
  }

  if (type.maxInclusive !== null && compare(value, type.maxInclusive) > 0) {
    return `не больше ${type.maxInclusive}`;
  }

  return null;
}

/** Подсказка о формате значения для поля ввода. */
export function hintFor(type: SimpleType): string | null {
  switch (type.baseType) {
    case 'gYear':
      return 'Год, например 2026';
    case 'integer':
    case 'int':
    case 'long':
    case 'short':
    case 'nonNegativeInteger':
    case 'positiveInteger':
      return 'Целое число';
    case 'decimal':
    case 'double':
    case 'float':
      return 'Число, дробная часть - через точку';
  }

  if (type.length !== null) return `Ровно ${plural(type.length, 'символ', 'символа', 'символов')}`;
  if (type.maxLength !== null && type.maxLength <= 100) return `До ${plural(type.maxLength, 'символа', 'символов', 'символов')}`;

  return null;
}
