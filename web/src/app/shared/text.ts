import { Pipe, PipeTransform } from '@angular/core';

/** Склонение по числу: plural(3, 'ошибка', 'ошибки', 'ошибок') → «3 ошибки». */
export function plural(count: number, one: string, few: string, many: string): string {
  const n = Math.abs(count) % 100;
  const last = n % 10;
  const word = n > 10 && n < 20 ? many : last === 1 ? one : last >= 2 && last <= 4 ? few : many;

  return `${count} ${word}`;
}

const relative = new Intl.RelativeTimeFormat('ru', { numeric: 'auto' });
const dateTime = new Intl.DateTimeFormat('ru', { day: 'numeric', month: 'long', year: 'numeric', hour: '2-digit', minute: '2-digit' });
const shortDate = new Intl.DateTimeFormat('ru', { day: 'numeric', month: 'short', year: 'numeric' });

/** «5 минут назад», «вчера», а для давних - дата. */
export function ago(value: string | Date, now = Date.now()): string {
  const seconds = Math.round((new Date(value).getTime() - now) / 1000);
  const abs = Math.abs(seconds);

  if (abs < 45) return 'только что';
  if (abs < 3600) return relative.format(Math.round(seconds / 60), 'minute');
  if (abs < 86_400) return relative.format(Math.round(seconds / 3600), 'hour');
  if (abs < 7 * 86_400) return relative.format(Math.round(seconds / 86_400), 'day');

  return shortDate.format(new Date(value));
}

@Pipe({ name: 'ago' })
export class AgoPipe implements PipeTransform {
  transform(value: string | Date | null | undefined): string {
    return value ? ago(value) : '';
  }
}

@Pipe({ name: 'fullDate' })
export class FullDatePipe implements PipeTransform {
  transform(value: string | Date | null | undefined): string {
    return value ? dateTime.format(new Date(value)) : '';
  }
}

@Pipe({ name: 'plural' })
export class PluralPipe implements PipeTransform {
  transform(count: number, one: string, few: string, many: string): string {
    return plural(count, one, few, many);
  }
}

/** Размер файла: «12,4 МБ». */
export function fileSize(bytes: number): string {
  const units = ['Б', 'КБ', 'МБ', 'ГБ', 'ТБ'];
  let value = bytes;
  let unit = 0;

  while (value >= 1024 && unit < units.length - 1) {
    value /= 1024;
    unit++;
  }

  return `${value.toLocaleString('ru', { maximumFractionDigits: unit === 0 ? 0 : 1 })} ${units[unit]}`;
}

@Pipe({ name: 'fileSize' })
export class FileSizePipe implements PipeTransform {
  transform(bytes: number | null | undefined): string {
    return bytes === null || bytes === undefined ? '' : fileSize(bytes);
  }
}
