import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { routes } from './app.routes';
import { requestLogInterceptor } from './core/interceptors';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // The `data` of a route fills the inputs of its component, see AreaData.
    provideRouter(routes, withComponentInputBinding()),
    provideHttpClient(withInterceptors([requestLogInterceptor])),
  ],
};
