import { Routes } from '@angular/router';
import { AreaComponent, AreaData } from '../../shared/area';
import { AgencyPage } from './agency';
import { AgencyWorkspace } from './workspace';

export default [
  {
    path: '',
    component: AreaComponent,
    data: { area: 'agency', title: 'Agency', content: AgencyWorkspace } satisfies AreaData,
    children: [
      { path: 'overview', component: AgencyPage },
      { path: '**', redirectTo: 'overview' },
    ],
  },
] satisfies Routes;
