import { Routes } from '@angular/router';
import { signedIn, signedOut } from './core/auth/guards';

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
        path: 'projects/:id',
        loadChildren: () => import('./features/workspace/workspace.routes').then((m) => m.workspaceRoutes),
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
