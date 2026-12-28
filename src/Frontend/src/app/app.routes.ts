import { Routes } from '@angular/router';
import { AccountPage } from './pages/account/account';
import { AgencyPage } from './pages/agency/agency';
import { LabPage } from './pages/lab/lab';
import { ManufacturerPage } from './pages/manufacturer/manufacturer';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'account' },
  { path: 'account', component: AccountPage, title: 'Account · SupaDupa' },
  { path: 'manufacturer', component: ManufacturerPage, title: 'Manufacturer · SupaDupa' },
  { path: 'agency', component: AgencyPage, title: 'Agency · SupaDupa' },
  { path: 'lab', component: LabPage, title: 'Lab · SupaDupa' },
  { path: '**', redirectTo: 'account' },
];
