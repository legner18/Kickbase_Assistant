import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { AuthService } from './auth.service';
import { SettingsService } from './settings.service';

// status bekommt das Token mit, damit der Server sagen kann, wer angemeldet ist.
const ANONYMOUS = ['/api/auth/login'];

/**
 * Hängt das Sitzungs-Token an jede Anfrage an den eigenen Server. Bei einer 401 meldet sich die
 * App mit den gemerkten Kickbase-Zugangsdaten neu an und wiederholt die Anfrage einmal.
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const settings = inject(SettingsService);
  const auth = inject(AuthService);
  const router = inject(Router);

  const base = settings.serverUrl();
  if (!base || !request.url.startsWith(`${base}/`) || ANONYMOUS.some((path) => request.url.includes(path))) {
    return next(request);
  }

  const withToken = (req: HttpRequest<unknown>) => {
    const token = auth.token();
    return token ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req;
  };

  return next(withToken(request)).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse) || error.status !== 401 || request.url.includes('/api/auth/')) {
        return throwError(() => error);
      }
      return from(auth.relogin()).pipe(
        switchMap((ok) => {
          if (ok) {
            return next(withToken(request));
          }
          void auth.forget().then(() => router.navigateByUrl('/verbinden', { replaceUrl: true }));
          return throwError(() => error);
        }),
      );
    }),
  );
};
