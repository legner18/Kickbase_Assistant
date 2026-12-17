import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { API_BASE_URL } from './api-config';
import { AuthService } from './auth.service';

/**
 * Schickt das Login-Cookie auch an die lokal getrennt laufende Api mit (ng serve gegen dotnet run)
 * und zeigt bei einer 401 wieder die Anmeldung.
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  if (!request.url.startsWith(API_BASE_URL)) {
    return next(request);
  }

  const auth = inject(AuthService);
  const isAuthCall = request.url.includes('/api/auth/');
  return next(request.clone({ withCredentials: true })).pipe(
    catchError((error: unknown) => {
      if (!isAuthCall && error instanceof HttpErrorResponse && error.status === 401) {
        auth.sessionLost();
      }
      return throwError(() => error);
    }),
  );
};
