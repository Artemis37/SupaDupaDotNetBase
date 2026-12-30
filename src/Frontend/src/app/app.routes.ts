import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: 'dashboard', title: 'Dashboard · SupaDupa', loadComponent: () => import('./pages/dashboard/dashboard').then((m) => m.DashboardPage) },
  { path: 'manufacturer', title: 'Manufacturer · SupaDupa', loadChildren: () => import('./pages/manufacturer/routes') },
  { path: 'agency', title: 'Agency · SupaDupa', loadChildren: () => import('./pages/agency/routes') },
  { path: 'lab', title: 'Lab · SupaDupa', loadChildren: () => import('./pages/lab/routes') },
  // @BR-dashboard-002
  { path: '**', redirectTo: 'dashboard' },
];
