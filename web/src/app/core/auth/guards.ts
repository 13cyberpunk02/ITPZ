import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { SessionStore } from './session.store';

export const signedIn: CanActivateFn = async (_, state) => {
  const session = inject(SessionStore);
  const router = inject(Router);

  return (await session.restore().catch(() => null)) ? true : router.createUrlTree(['/login'], { queryParams: { back: state.url } });
};

export const signedOut: CanActivateFn = async () => {
  const session = inject(SessionStore);

  return (await session.restore().catch(() => null)) ? inject(Router).createUrlTree(['/']) : true;
};

export const adminOnly: CanActivateFn = () => (inject(SessionStore).isAdmin() ? true : inject(Router).createUrlTree(['/']));
