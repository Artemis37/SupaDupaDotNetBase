import { Routes } from '@angular/router';
import { AreaComponent, AreaData } from '../../shared/area';
import { AgencyBuyVehicles } from './buy';
import { AgencyCompany } from './company';
import { AgencyCustomers } from './customers';
import { AgencyInventory } from './inventory';
import { AgencyOrders } from './orders';
import { AgencyTransactions } from './transactions';
import { AgencyWorkspace } from './workspace';

export default [
  {
    path: '',
    component: AreaComponent,
    data: { area: 'agency', title: 'Agency', content: AgencyWorkspace } satisfies AreaData,
    children: [
      { path: 'inventory', component: AgencyInventory },
      { path: 'buy-vehicles', component: AgencyBuyVehicles },
      { path: 'customers', component: AgencyCustomers },
      { path: 'orders', component: AgencyOrders },
      { path: 'transactions', component: AgencyTransactions },
      { path: 'company', component: AgencyCompany },
      { path: '**', redirectTo: 'inventory' },
    ],
  },
] satisfies Routes;
