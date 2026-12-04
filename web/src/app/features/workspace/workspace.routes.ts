import { Routes } from '@angular/router';

export const workspaceRoutes: Routes = [
  {
    path: '',
    loadComponent: () => import('./workspace.page').then((m) => m.WorkspacePage),
  },
];
