import { Routes } from '@angular/router';
import { anonymousOnlyGuard, authGuard } from '@infrastructure/guards/auth.guard';

/**
 * Feature components are lazily loaded so the login screen — the only thing an
 * unauthenticated visitor can reach — does not pull the companies bundle with it.
 */
export const routes: Routes = [
  {
    path: 'login',
    canActivate: [anonymousOnlyGuard],
    loadComponent: () =>
      import('@ui/auth/login.component').then((m) => m.LoginComponent),
  },
  {
    path: 'companies',
    canActivate: [authGuard],
    loadComponent: () =>
      import('@ui/companies/companies-page.component').then((m) => m.CompaniesPageComponent),
  },
  { path: '', pathMatch: 'full', redirectTo: 'companies' },
  { path: '**', redirectTo: 'companies' },
];
