import { Component, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { readJson, writeJson } from './core/storage';
import { RequestLogComponent } from './shared/request-log';

const SHOW_LOG_KEY = 'supadupa.showRequestLog';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, RequestLogComponent],
  templateUrl: './app.html',
  styleUrl: './app.css',
})
export class App {
  protected readonly areas = [
    // @BR-dashboard-002
    { path: 'dashboard', label: 'Dashboard' },
    { path: 'manufacturer', label: 'Manufacturer' },
    { path: 'agency', label: 'Agency' },
    { path: 'lab', label: 'Lab' },
  ];
  protected readonly showLog = signal(readJson<unknown>(SHOW_LOG_KEY, false) === true);

  toggleLog(): void {
    this.showLog.update((show) => !show);
    writeJson(SHOW_LOG_KEY, this.showLog());
  }
}
