import { Routes } from '@angular/router';
import { AreaComponent, AreaData } from '../../shared/area';
import { ManufacturerPage } from './manufacturer';
import { ManufacturerWorkspace } from './workspace';

export default [
  {
    path: '',
    component: AreaComponent,
    data: { area: 'manufacturer', title: 'Manufacturer', content: ManufacturerWorkspace } satisfies AreaData,
    children: [
      { path: 'overview', component: ManufacturerPage },
      { path: '**', redirectTo: 'overview' },
    ],
  },
] satisfies Routes;
