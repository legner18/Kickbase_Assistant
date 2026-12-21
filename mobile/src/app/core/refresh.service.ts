import { DestroyRef, ElementRef, Injectable, NgZone, Signal, effect, inject, signal, untracked } from '@angular/core';
import { App } from '@capacitor/app';

/**
 * So lange muss die App im Hintergrund gewesen sein, damit sie beim Zurückkommen neu lädt. Eher kurz:
 * Von einer Benachrichtigung, die in dieser Zeit eintrifft, erfährt sie sonst nichts.
 */
export const MIN_BACKGROUND_MS = 10_000;

/** Kurz hintereinander (z. B. Benachrichtigung antippen und App kommt zurück) reicht ein Neuladen. */
export const MIN_REQUEST_GAP_MS = 2_000;

/** So oft laden die Listen mit Marktwerten neu, während das 22-Uhr-Update eintrifft. */
export const MARKET_VALUE_INTERVAL_MS = 60_000;

const germanTime = new Intl.DateTimeFormat('de-DE', {
  timeZone: 'Europe/Berlin',
  hour: '2-digit',
  minute: '2-digit',
  hourCycle: 'h23',
});

/**
 * Treffen gerade neue Marktwerte ein? Kickbase rechnet sie um 22 Uhr deutscher Zeit neu, der Server trägt
 * sie in den Minuten danach ein, die letzten mit dem Lauf um 23:05 Uhr.
 */
export function marketValuesArriving(now: Date): boolean {
  const [hour, minute] = germanTime.format(now).split(':').map(Number);
  return (hour === 22 && minute > 0) || (hour === 23 && minute <= 10);
}

/** Beim Zurückkommen neu laden? Nur, wenn die App lange genug im Hintergrund war. */
export function shouldReloadOnReturn(hiddenAt: number | null, now: number): boolean {
  return hiddenAt !== null && now - hiddenAt >= MIN_BACKGROUND_MS;
}

/**
 * Sagt den offenen Seiten, wann sie ihre Daten still neu laden sollen: wenn die App nach einer
 * Weile im Hintergrund zurückkommt, wenn bei offener App eine Benachrichtigung eintrifft und wenn
 * man eine antippt. Ionic hält Tab-Seiten am Leben - ohne das zeigten Markt, Kader und Manager bis
 * zum Herunterziehen den Stand vom ersten Öffnen, auch nach einer Meldung über einen Transfer.
 * Nach 22 Uhr meldet er dazu jede Minute neue Marktwerte, siehe {@link onMarketValues}.
 */
@Injectable({ providedIn: 'root' })
export class RefreshService {
  private readonly zone = inject(NgZone);
  private hiddenAt: number | null = null;
  private lastRequest = Number.NEGATIVE_INFINITY;
  private pending?: ReturnType<typeof setTimeout>;
  private started = false;

  /** Zählt bei jedem Anlass hoch; siehe {@link onRefresh}. */
  readonly tick = signal(0);
  /** Zählt hoch, solange neue Marktwerte eintreffen; siehe {@link onMarketValues}. */
  readonly marketValueTick = signal(0);

  /** Einmal beim Start der App: Vorder- und Hintergrund und das Marktwert-Update beobachten. */
  start(): void {
    if (this.started) {
      return;
    }
    this.started = true;
    void App.addListener('appStateChange', ({ isActive }) => this.zone.run(() => this.onAppState(isActive)));
    setInterval(() => {
      if (this.hiddenAt === null && marketValuesArriving(new Date())) {
        this.marketValueTick.update((tick) => tick + 1);
      }
    }, MARKET_VALUE_INTERVAL_MS);
  }

  /**
   * Alle offenen Seiten neu laden lassen. War das letzte Mal eben erst, passiert nichts - mit
   * `catchUp` wird es gleich danach nachgeholt: Was eben geladen wurde, kennt den neuen Anlass
   * vielleicht noch nicht.
   */
  request({ catchUp = false } = {}): void {
    const wait = this.lastRequest + MIN_REQUEST_GAP_MS - Date.now();
    if (wait <= 0) {
      clearTimeout(this.pending);
      this.pending = undefined;
      this.lastRequest = Date.now();
      this.tick.update((tick) => tick + 1);
    } else if (catchUp) {
      this.pending ??= setTimeout(() => {
        this.pending = undefined;
        this.request({ catchUp });
      }, wait);
    }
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
      this.request();
    }
  }
}

/**
 * Ruft `reload` auf, sobald {@link RefreshService} neu laden lässt. Im Konstruktor einer Seite oder
 * Komponente (Injection-Kontext) aufrufen; endet mit ihr.
 *
 * Mit `whenVisible` erst, wenn die Komponente zu sehen ist: in einem anderen Tab, unter einer
 * anderen Seite oder in einem anderen Abschnitt lädt sie einmal beim nächsten Erscheinen. Für alles,
 * wofür der Server live bei Kickbase nachfragt - verdeckte Seiten sollen dort keine Abrufe auslösen.
 *
 * @returns Nach einer eigenen Aktion aufrufen (z. B. geboten): Alle anderen Seiten laden neu, diese hier
 * kennt den neuen Stand schon.
 */
export function onRefresh(reload: () => void, { whenVisible = false } = {}): () => void {
  const refresh = inject(RefreshService);
  const skip = onTick(refresh.tick, whenVisible ? onceVisible(reload) : reload);
  return () => {
    refresh.request({ catchUp: true });
    skip();
  };
}

/**
 * Ruft `reload` nach 22 Uhr jede Minute auf, bis alle neuen Marktwerte da sind - für Listen aus der Datenbank
 * des Servers, nicht für Seiten, die live bei Kickbase nachfragen. Verdeckt lädt die Komponente nur einmal,
 * beim nächsten Erscheinen: Kommt man von der Spielerseite zurück, stimmt auch die Liste.
 */
export function onMarketValues(reload: () => void): void {
  onTick(inject(RefreshService).marketValueTick, onceVisible(reload));
}

/** @returns Aufrufen, um den aktuellen Stand als erledigt zu merken. */
function onTick(source: Signal<number>, run: () => void): () => void {
  let seen = untracked(source);
  effect(() => {
    const tick = source();
    if (tick !== seen) {
      seen = tick;
      untracked(run);
    }
  });
  return () => {
    seen = untracked(source);
  };
}

/** Führt `action` einmal aus, sobald die Komponente zu sehen ist - gleich, wenn sie es schon ist. */
function onceVisible(action: () => void): () => void {
  const host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  let observer: IntersectionObserver | undefined;
  inject(DestroyRef).onDestroy(() => observer?.disconnect());
  return () => {
    observer?.disconnect();
    observer = new IntersectionObserver((entries) => {
      if (entries.some((entry) => entry.isIntersecting)) {
        observer?.disconnect();
        action();
      }
    });
    observer.observe(host);
  };
}
