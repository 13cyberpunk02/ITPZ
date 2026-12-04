import { HttpClient, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, finalize, Observable, share, switchMap, throwError } from 'rxjs';
import { SessionStore } from './session.store';

let renewing: Observable<unknown> | null = null;

/** Запросы, для которых продление сессии не имеет смысла. */
const SKIP = ['/api/session/renew'];

/**
 * Короткоживущий токен доступа продлевается автоматически: при 401 один общий запрос на продление,
 * затем исходный запрос повторяется. Если продлить нельзя - переход на страницу входа.
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const http = inject(HttpClient);
  const session = inject(SessionStore);
  const router = inject(Router);

  const isLogin = request.url === '/api/session' && request.method === 'POST';

  return next(request).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse) || error.status !== 401 || isLogin || SKIP.includes(request.url)) {
        return throwError(() => error);
      }

      renewing ??= http.post('/api/session/renew', null).pipe(
        finalize(() => (renewing = null)),
        share(),
      );

      return renewing.pipe(
        catchError(() => {
          const wasSignedIn = session.user() !== null;
          session.clear();

          if (wasSignedIn || !(request.url === '/api/session' && request.method === 'GET')) {
            void router.navigate(['/login'], { queryParams: { back: router.url !== '/login' ? router.url : null } });
          }

          return throwError(() => error);
        }),
        switchMap(() => next(request)),
      );
    }),
  );
};
