import { Routes } from '@angular/router';
import { AreaComponent, AreaData } from '../../shared/area';
import { AddressesPage } from './addresses';
import { LabPage } from './lab';
import { LabLoadTests } from './load-tests';
import { MainControlPage } from './main-control';
import { LabSale } from './sale';
import { LabSyncAndPayments } from './sync-and-payments';

export default [
  {
    path: '',
    component: LabPage,
    children: [
      { path: 'main-control', component: MainControlPage },
      {
        path: 'sync-and-payments',
        component: AreaComponent,
        data: { area: 'labAdmin', title: 'Sync and payments', content: LabSyncAndPayments } satisfies AreaData,
      },
      {
        path: 'load-tests',
        component: AreaComponent,
        data: { area: 'labAdmin', title: 'Load tests', content: LabLoadTests } satisfies AreaData,
      },
      {
        path: 'sale',
        component: AreaComponent,
        data: { area: 'labAgency', title: 'Sale across services', content: LabSale } satisfies AreaData,
      },
      { path: 'addresses', component: AddressesPage },
      { path: '**', redirectTo: 'main-control' },
    ],
  },
] satisfies Routes;
