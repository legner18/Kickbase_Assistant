import { Injectable, NgZone, effect, inject, signal, untracked } from '@angular/core';
import { App } from '@capacitor/app';

/** So lange muss die App im Hintergrund gewesen sein, damit sie beim Zurückkommen neu lädt. */
export const MIN_BACKGROUND_MS = 30_000;

/** Kurz hintereinander (z. B. Benachrichtigung antippen und App kommt zurück) reicht ein Neuladen. */
export const MIN_REQUEST_GAP_MS = 2_000;

/** Beim Zurückkommen neu laden? Nur, wenn die App lange genug im Hintergrund war. */
export function shouldReloadOnReturn(hiddenAt: number | null, now: number): boolean {
  return hiddenAt !== null && now - hiddenAt >= MIN_BACKGROUND_MS;
}

/**
 * Sagt den offenen Seiten, wann sie ihre Daten still neu laden sollen: wenn die App nach einer
 * Weile im Hintergrund zurückkommt, wenn bei offener App eine Benachrichtigung eintrifft und wenn
 * man eine antippt. Ionic hält Tab-Seiten am Leben - ohne das zeigten Markt, Kader und Manager bis
 * zum Herunterziehen den Stand vom ersten Öffnen, auch nach einer Meldung über einen Transfer.
 */
@Injectable({ providedIn: 'root' })
export class RefreshService {
  private readonly zone = inject(NgZone);
  private hiddenAt: number | null = null;
  private lastRequest = Number.NEGATIVE_INFINITY;
  private started = false;

  /** Zählt bei jedem Anlass hoch; siehe {@link onRefresh}. */
  readonly tick = signal(0);

  /** Einmal beim Start der App: Vorder- und Hintergrund beobachten. */
  start(): void {
    if (this.started) {
      return;
    }
    this.started = true;
    void App.addListener('appStateChange', ({ isActive }) => this.zone.run(() => this.onAppState(isActive)));
  }

  /** Alle offenen Seiten neu laden lassen. */
  request(now = Date.now()): void {
    if (now - this.lastRequest < MIN_REQUEST_GAP_MS) {
      return;
    }
    this.lastRequest = now;
    this.tick.update((tick) => tick + 1);
  }

  private onAppState(isActive: boolean): void {
    const now = Date.now();
    if (!isActive) {
      this.hiddenAt = now;
      return;
    }
    const reload = shouldReloadOnReturn(this.hiddenAt, now);
    this.hiddenAt = null;
    if (reload) {
      this.request(now);
    }
  }
}

/**
 * Ruft `reload` auf, sobald {@link RefreshService} neu laden lässt. Im Konstruktor einer Seite
 * (Injection-Kontext) aufrufen; endet mit der Seite.
 */
export function onRefresh(reload: () => void): void {
  const refresh = inject(RefreshService);
  let seen = untracked(refresh.tick);
  effect(() => {
    const tick = refresh.tick();
    if (tick !== seen) {
      seen = tick;
      untracked(reload);
    }
  });
}
