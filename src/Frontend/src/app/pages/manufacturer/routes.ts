import { Routes } from '@angular/router';
import { AreaComponent, AreaData } from '../../shared/area';
import { ManufacturerBuyRequests } from './buy-requests';
import { ManufacturerCompany } from './company';
import { ManufacturerModels } from './models';
import { ManufacturerVehicles } from './vehicles';
import { ManufacturerWorkspace } from './workspace';

export default [
  {
    path: '',
    component: AreaComponent,
    data: { area: 'manufacturer', title: 'Manufacturer', content: ManufacturerWorkspace } satisfies AreaData,
    children: [
      { path: 'vehicles', component: ManufacturerVehicles },
      { path: 'models', component: ManufacturerModels },
      { path: 'buy-requests', component: ManufacturerBuyRequests },
      { path: 'company', component: ManufacturerCompany },
      { path: '**', redirectTo: 'vehicles' },
    ],
  },
] satisfies Routes;
