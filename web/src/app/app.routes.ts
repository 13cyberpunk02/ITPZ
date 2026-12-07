import { Routes } from '@angular/router';
import { adminOnly, signedIn, signedOut } from './core/auth/guards';

export const routes: Routes = [
  {
    path: 'login',
    canActivate: [signedOut],
    title: 'Вход - Пояснительная записка',
    loadComponent: () => import('./features/login/login.page').then((m) => m.LoginPage),
  },
  {
    path: '',
    canActivate: [signedIn],
    loadComponent: () => import('./layout/shell').then((m) => m.Shell),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'projects' },
      {
        path: 'projects',
        title: 'Проекты - Пояснительная записка',
        loadComponent: () => import('./features/projects/projects.page').then((m) => m.ProjectsPage),
        data: { view: 'projects' },
      },
      {
        path: 'templates',
        title: 'Шаблоны - Пояснительная записка',
        loadComponent: () => import('./features/projects/projects.page').then((m) => m.ProjectsPage),
        data: { view: 'templates' },
      },
      {
        path: 'trash',
        title: 'Корзина - Пояснительная записка',
        loadComponent: () => import('./features/projects/projects.page').then((m) => m.ProjectsPage),
        data: { view: 'trash' },
      },
      {
        path: 'members',
        canActivate: [adminOnly],
        title: 'Участники - Пояснительная записка',
        loadComponent: () => import('./features/admin/members.page').then((m) => m.MembersPage),
      },
      {
        path: 'formats',
        canActivate: [adminOnly],
        title: 'Форматы записки - Пояснительная записка',
        loadComponent: () => import('./features/admin/formats.page').then((m) => m.FormatsPage),
      },
      {
        path: 'journal',
        canActivate: [adminOnly],
        title: 'Журнал действий - Пояснительная записка',
        loadComponent: () => import('./features/admin/journal.page').then((m) => m.JournalPage),
      },
      {
        path: 'projects/:id',
        loadChildren: () => import('./features/workspace/workspace.routes').then((m) => m.workspaceRoutes),
      },
      {
        path: 'settings',
        title: 'Настройки - Пояснительная записка',
        loadComponent: () => import('./features/settings/settings.page').then((m) => m.SettingsPage),
      },
      {
        path: '**',
        title: 'Страница не найдена - Пояснительная записка',
        loadComponent: () => import('./features/not-found/not-found.page').then((m) => m.NotFoundPage),
      },
    ],
  },
];
