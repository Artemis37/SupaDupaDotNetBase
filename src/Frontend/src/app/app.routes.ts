import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: 'manufacturer', title: 'Manufacturer · SupaDupa', loadChildren: () => import('./pages/manufacturer/routes') },
  { path: 'agency', title: 'Agency · SupaDupa', loadChildren: () => import('./pages/agency/routes') },
  { path: 'lab', title: 'Lab · SupaDupa', loadChildren: () => import('./pages/lab/routes') },
  { path: '**', redirectTo: 'manufacturer' },
];
