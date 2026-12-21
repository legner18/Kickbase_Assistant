import { Component, ElementRef, inject, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import {
  MARKET_VALUE_INTERVAL_MS,
  MIN_BACKGROUND_MS,
  MIN_REQUEST_GAP_MS,
  RefreshService,
  marketValuesArriving,
  onMarketValues,
  onRefresh,
  shouldReloadOnReturn,
} from './refresh.service';

describe('shouldReloadOnReturn', () => {
  const now = 1_000_000;

  it('lädt nach längerer Zeit im Hintergrund neu', () => {
    expect(shouldReloadOnReturn(now - MIN_BACKGROUND_MS, now)).toBe(true);
    expect(shouldReloadOnReturn(now - 10 * 60_000, now)).toBe(true);
  });

  it('lädt nach kurzem Wechsel in eine andere App nicht neu', () => {
    expect(shouldReloadOnReturn(now - MIN_BACKGROUND_MS + 1, now)).toBe(false);
    expect(shouldReloadOnReturn(now - 5_000, now)).toBe(false);
  });

  it('lädt nicht neu, wenn die App nie im Hintergrund war', () => {
    expect(shouldReloadOnReturn(null, now)).toBe(false);
  });
});

describe('marketValuesArriving', () => {
  it.each([
    ['2026-12-21T21:00:30Z', false], // 22:00 Uhr: der Server hat noch nichts Neues
    ['2026-12-21T21:01:00Z', true],
    ['2026-12-21T22:10:00Z', true],
    ['2026-12-21T22:11:00Z', false],
    ['2026-12-21T20:30:00Z', false],
    ['2026-07-01T20:30:00Z', true], // Sommerzeit
  ])('%s → %s', (time, expected) => {
    expect(marketValuesArriving(new Date(time))).toBe(expected);
  });
});

describe('RefreshService.start', () => {
  afterEach(() => vi.useRealTimers());

  it('meldet nur nach 22 Uhr jede Minute neue Marktwerte', () => {
    vi.useFakeTimers({ now: new Date('2026-12-21T20:59:30Z') });
    const refresh = TestBed.inject(RefreshService);
    refresh.start();

    vi.advanceTimersByTime(MARKET_VALUE_INTERVAL_MS); // 22:00:30
    expect(refresh.marketValueTick()).toBe(0);
    vi.advanceTimersByTime(3 * MARKET_VALUE_INTERVAL_MS);
    expect(refresh.marketValueTick()).toBe(3);
    vi.advanceTimersByTime(3 * 60 * MARKET_VALUE_INTERVAL_MS);
    expect(refresh.marketValueTick()).toBe(70); // 22:01 bis 23:10
    expect(refresh.tick()).toBe(0);
  });
});

describe('RefreshService.request', () => {
  let refresh: RefreshService;

  beforeEach(() => {
    vi.useFakeTimers();
    refresh = TestBed.inject(RefreshService);
  });

  afterEach(() => vi.useRealTimers());

  it('fasst Anlässe kurz hintereinander zusammen', () => {
    refresh.request();
    vi.advanceTimersByTime(MIN_REQUEST_GAP_MS - 1);
    refresh.request();
    vi.advanceTimersByTime(60_000);
    expect(refresh.tick()).toBe(1);

    refresh.request();
    expect(refresh.tick()).toBe(2);
  });

  it('holt eine Meldung kurz nach dem letzten Laden einmal nach', () => {
    refresh.request();
    vi.advanceTimersByTime(500);
    refresh.request({ catchUp: true });
    refresh.request({ catchUp: true });
    expect(refresh.tick()).toBe(1);

    vi.advanceTimersByTime(MIN_REQUEST_GAP_MS - 500);
    expect(refresh.tick()).toBe(2);
    vi.advanceTimersByTime(60_000);
    expect(refresh.tick()).toBe(2);
  });
});

describe('onRefresh', () => {
  /** Im jsdom gibt es keinen IntersectionObserver; hier meldet der Test selbst, was zu sehen ist. */
  class FakeObserver {
    static readonly active = new Set<FakeObserver>();
    constructor(private readonly callback: (entries: { isIntersecting: boolean }[]) => void) {}
    observe(): void {
      FakeObserver.active.add(this);
    }
    disconnect(): void {
      FakeObserver.active.delete(this);
    }
    static report(isIntersecting: boolean): void {
      [...FakeObserver.active].forEach((observer) => observer.callback([{ isIntersecting }]));
    }
  }

  const reloads = signal<string[]>([]);

  @Component({ selector: 'app-refresh-test', template: '' })
  class RefreshTestComponent {
    readonly host = inject(ElementRef);

    constructor() {
      onRefresh(() => reloads.update((list) => [...list, 'immer']));
      onRefresh(() => reloads.update((list) => [...list, 'sichtbar']), { whenVisible: true });
      onMarketValues(() => reloads.update((list) => [...list, 'Marktwerte']));
    }
  }

  beforeEach(() => {
    FakeObserver.active.clear();
    vi.stubGlobal('IntersectionObserver', FakeObserver);
    reloads.set([]);
  });

  afterEach(() => vi.unstubAllGlobals());

  it('lädt verdeckte Komponenten mit whenVisible erst beim Erscheinen, und nur einmal', () => {
    const fixture = TestBed.createComponent(RefreshTestComponent);
    fixture.detectChanges();
    const refresh = TestBed.inject(RefreshService);
    expect(reloads()).toEqual([]);

    refresh.tick.set(1);
    fixture.detectChanges();
    FakeObserver.report(false);
    expect(reloads()).toEqual(['immer']);

    refresh.tick.set(2);
    fixture.detectChanges();
    FakeObserver.report(true);
    FakeObserver.report(true);
    expect(reloads()).toEqual(['immer', 'immer', 'sichtbar']);
  });

  it('lädt bei neuen Marktwerten nur sichtbare Listen, verdeckte einmal beim Erscheinen', () => {
    const fixture = TestBed.createComponent(RefreshTestComponent);
    fixture.detectChanges();
    const refresh = TestBed.inject(RefreshService);

    refresh.marketValueTick.set(1);
    fixture.detectChanges();
    FakeObserver.report(false);
    refresh.marketValueTick.set(2);
    fixture.detectChanges();
    expect(reloads()).toEqual([]);

    FakeObserver.report(true);
    FakeObserver.report(true);
    expect(reloads()).toEqual(['Marktwerte']);
  });

  it('lädt nach einer eigenen Aktion alle neu, nur nicht, wer sie ausgelöst hat', () => {
    const refreshOthers = TestBed.runInInjectionContext(() =>
      onRefresh(() => reloads.update((list) => [...list, 'selbst'])),
    );
    const fixture = TestBed.createComponent(RefreshTestComponent);
    fixture.detectChanges();

    refreshOthers();
    TestBed.tick();
    expect(reloads()).toEqual(['immer']);

    TestBed.inject(RefreshService).tick.update((tick) => tick + 1);
    TestBed.tick();
    expect(reloads()).toContain('selbst');
  });

  it('beobachtet nichts mehr, wenn die Komponente weg ist', () => {
    const fixture = TestBed.createComponent(RefreshTestComponent);
    fixture.detectChanges();
    TestBed.inject(RefreshService).tick.set(1);
    fixture.detectChanges();
    expect(FakeObserver.active.size).toBe(1);

    fixture.destroy();
    expect(FakeObserver.active.size).toBe(0);
  });
});
