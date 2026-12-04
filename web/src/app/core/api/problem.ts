import { HttpErrorResponse } from '@angular/common/http';

/** Ответ сервера с ошибкой (RFC 9457) в удобном виде: общий текст и ошибки по полям. */
export interface Problem {
  readonly status: number;
  readonly message: string;
  readonly fields: Readonly<Record<string, readonly string[]>>;
}

export function toProblem(error: unknown): Problem {
  if (!(error instanceof HttpErrorResponse)) {
    return { status: 0, message: 'Непредвиденная ошибка', fields: {} };
  }

  if (error.status === 0) {
    return { status: 0, message: 'Нет связи с сервером. Проверьте подключение и повторите', fields: {} };
  }

  const body = (typeof error.error === 'object' && error.error) || {};
  const rawFields = (body as { errors?: Record<string, string[]> }).errors ?? {};
  const fields: Record<string, string[]> = {};

  for (const [key, value] of Object.entries(rawFields)) {
    fields[key.charAt(0).toLowerCase() + key.slice(1)] = value;
  }

  const detail = (body as { detail?: string }).detail;
  const title = (body as { title?: string }).title;
  const firstField = Object.values(fields)[0]?.[0];

  return {
    status: error.status,
    message: detail ?? firstField ?? title ?? (error.status >= 500 ? 'Ошибка на сервере, попробуйте позже' : 'Запрос не выполнен'),
    fields,
  };
}
