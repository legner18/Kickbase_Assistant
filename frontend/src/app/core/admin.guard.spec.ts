import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { routes } from '../app.routes';
import { adminGuard } from './admin.guard';
import { AuthService, AuthState } from './auth.service';

describe('adminGuard', () => {
  const state = signal<AuthState>('unknown');
  const isAdmin = signal(false);
  let router: Router;

  beforeEach(() => {
    state.set('unknown');
    isAdmin.set(false);
    TestBed.configureTestingModule({
      providers: [provideRouter(routes), { provide: AuthService, useValue: { state, isAdmin } }],
    });
    router = TestBed.inject(Router);
  });

  /** Lässt die Navigation so weit laufen, wie sie ohne neue Anmeldung kommt. */
  async function settle(): Promise<void> {
    TestBed.flushEffects();
    await new Promise((resolve) => setTimeout(resolve, 20));
  }

  it('lässt Admins hinein', async () => {
    state.set('loggedIn');
    isAdmin.set(true);

    await router.navigateByUrl('/admin/laeufe');

    expect(router.url).toBe('/admin/laeufe');
  });

  it('öffnet ohne Unterseite die Benutzer', async () => {
    state.set('loggedIn');
    isAdmin.set(true);

    await router.navigateByUrl('/admin');

    expect(router.url).toBe('/admin/benutzer');
  });

  for (const path of ['/admin', '/admin/benutzer', '/admin/daten', '/admin/laeufe', '/admin/server', '/admin/datenbank']) {
    it(`schickt Konten ohne Admin-Rechte von ${path} zur Startseite`, async () => {
      state.set('loggedIn');

      await router.navigateByUrl(path);

      expect(router.url).toBe('/');
    });
  }

  it('wartet, bis jemand angemeldet ist, und behält die Adresse', async () => {
    let finished = false;
    const navigation = router.navigateByUrl('/admin/datenbank').then(() => (finished = true));

    await settle();
    expect(finished).withContext('Anmeldung noch nicht geprüft').toBeFalse();

    state.set('loggedOut');
    await settle();
    expect(finished).withContext('abgemeldet').toBeFalse();

    isAdmin.set(true);
    state.set('loggedIn');
    await settle();
    await navigation;
    expect(router.url).toBe('/admin/datenbank');
  });

  it('entscheidet erst nach der Anmeldung, ob das Konto hinein darf', async () => {
    const navigation = router.navigateByUrl('/admin/datenbank');
    await settle();

    state.set('loggedIn');
    await settle();
    await navigation;

    expect(router.url).toBe('/');
  });

  it('hängt in app.routes.ts am Bereich admin', () => {
    const adminRoutes = routes.filter((route) => route.path?.startsWith('admin'));

    expect(adminRoutes.length).toBe(1);
    expect(adminRoutes[0].canMatch).toContain(adminGuard);
  });
});
