import { Routes } from '@angular/router';
import { AreaComponent, AreaData } from '../../shared/area';
import { LabAdminComponent } from './admin';
import { AddressesPage } from './addresses';
import { DemoDataPage } from './demo-data';
import { LabPage } from './lab';
import { LoadTestsComponent } from './load-tests';
import { LabSaleComponent } from './sale';

export default [
  {
    path: '',
    component: LabPage,
    children: [
      { path: 'demo-data', component: DemoDataPage },
      {
        path: 'sync-and-payments',
        component: AreaComponent,
        data: { area: 'labAdmin', title: 'Sync and payments', content: LabAdminComponent } satisfies AreaData,
      },
      {
        path: 'load-tests',
        component: AreaComponent,
        data: { area: 'labAdmin', title: 'Load tests', content: LoadTestsComponent } satisfies AreaData,
      },
      {
        path: 'sale',
        component: AreaComponent,
        data: { area: 'labAgency', title: 'Sale across services', content: LabSaleComponent } satisfies AreaData,
      },
      { path: 'addresses', component: AddressesPage },
      { path: '**', redirectTo: 'demo-data' },
    ],
  },
] satisfies Routes;
