import { HttpErrorResponse, HttpEventType, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { tap } from 'rxjs';
import { RequestLogService, SKIP_REQUEST_LOG } from './request-log.service';

/** Records each request and its response (or error) in the request log. */
export const requestLogInterceptor: HttpInterceptorFn = (req, next) => {
  if (req.context.get(SKIP_REQUEST_LOG)) return next(req);

  const log = inject(RequestLogService);
  const started = performance.now();
  const url = req.urlWithParams;

  return next(req).pipe(
    tap({
      next: (event) => {
        if (event.type === HttpEventType.Response) {
          log.add({
            time: new Date(),
            method: req.method,
            url,
            status: event.status,
            durationMs: Math.round(performance.now() - started),
            requestBody: req.body,
            responseBody: event.body,
          });
        }
      },
      error: (error: unknown) => {
        const httpError = error instanceof HttpErrorResponse ? error : null;
        log.add({
          time: new Date(),
          method: req.method,
          url,
          status: httpError?.status ?? 0,
          durationMs: Math.round(performance.now() - started),
          requestBody: req.body,
          responseBody: httpError?.error ?? String(error),
        });
      },
    }),
  );
};
