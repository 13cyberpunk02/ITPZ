import { Routes } from '@angular/router';

export const workspaceRoutes: Routes = [
  {
    path: '',
    loadComponent: () => import('./workspace.page').then((m) => m.WorkspacePage),
    children: [
      { path: '', loadComponent: () => import('./note/note.page').then((m) => m.NotePage) },
      { path: 'files', loadComponent: () => import('./files/files.page').then((m) => m.FilesPage) },
      { path: 'checks', loadComponent: () => import('./checks/checks.page').then((m) => m.ChecksPage) },
    ],
  },
];
