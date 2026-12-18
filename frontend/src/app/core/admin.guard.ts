import { inject } from '@angular/core';
import { toObservable } from '@angular/core/rxjs-interop';
import { CanMatchFn, Router } from '@angular/router';
import { filter, map, take } from 'rxjs';
import { AuthService } from './auth.service';

/**
 * Lässt nur Admins in den Admin-Bereich. Beim Neuladen läuft die erste Navigation, bevor die
 * Anmeldung geprüft ist - der Guard wartet deshalb, bis jemand angemeldet ist. So bleibt die
 * Adresse auch nach einer Anmeldung erhalten. Wirklich abgesichert ist der Bereich in der Api.
 */
export const adminGuard: CanMatchFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const decide = () => auth.isAdmin() || router.createUrlTree(['/']);

  if (auth.state() === 'loggedIn') {
    return decide();
  }

  return toObservable(auth.state).pipe(
    filter((state) => state === 'loggedIn'),
    take(1),
    map(decide),
  );
};
