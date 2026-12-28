import { Injectable, signal } from '@angular/core';
import { ServiceName } from './models';
import { readJson, writeJson } from './storage';

export type BaseUrls = Record<ServiceName, string>;

/**
 * Defaults go through the dev-server proxy (proxy.conf.json), which forwards to the services'
 * http ports 5101 to 5107 — the same ports for `dotnet run --launch-profile http` and docker compose.
 */
export const DEFAULT_BASE_URLS: BaseUrls = {
  identity: '/svc/identity',
  manufacturer: '/svc/manufacturer',
  agency: '/svc/agency',
  sync: '/svc/sync',
  sales: '/svc/sales',
  payment: '/svc/payment',
  loadtest: '/svc/loadtest',
};

const STORAGE_KEY = 'supadupa.baseUrls';

@Injectable({ providedIn: 'root' })
export class ConfigService {
  readonly baseUrls = signal<BaseUrls>({ ...DEFAULT_BASE_URLS, ...readJson<Partial<BaseUrls>>(STORAGE_KEY, {}) });

  url(service: ServiceName, path: string): string {
    return this.baseUrls()[service].replace(/\/+$/, '') + path;
  }

  /** Which service a request URL belongs to, or null if it's not one of ours. */
  serviceOf(url: string): ServiceName | null {
    const urls = this.baseUrls();
    const match = (Object.keys(urls) as ServiceName[]).find((s) => url.startsWith(urls[s].replace(/\/+$/, '') + '/'));
    return match ?? null;
  }

  save(urls: BaseUrls): void {
    this.baseUrls.set({ ...urls });
    writeJson(STORAGE_KEY, urls);
  }

  reset(): void {
    this.save(DEFAULT_BASE_URLS);
  }
}
