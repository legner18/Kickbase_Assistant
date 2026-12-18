import { provideHttpClient } from '@angular/common/http';
import type { TestRequest } from '@angular/common/http/testing';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import type { Type } from '@angular/core';
import type { ComponentFixture } from '@angular/core/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideIonicAngular } from '@ionic/angular';

import { LeagueService } from '../core/league.service';
import { ActionDialogs } from '../core/market-actions';
import { RefreshService } from '../core/refresh.service';
import { SettingsService } from '../core/settings.service';

/** Im jsdom gibt es keinen IntersectionObserver; hier ist jede Komponente gleich zu sehen. */
class VisibleObserver {
  private stopped = false;
  constructor(private readonly callback: (entries: { isIntersecting: boolean }[]) => void) {}
  observe(): void {
    queueMicrotask(() => !this.stopped && this.callback([{ isIntersecting: true }]));
  }
  disconnect(): void {
    this.stopped = true;
  }
}

export interface PageTest {
  open<T>(page: Type<T>, inputs?: Record<string, unknown>): Promise<ComponentFixture<T>>;
  /** Anlass zum Neuladen, z. B. eine Benachrichtigung bei offener App. */
  notify(fixture: ComponentFixture<unknown>): Promise<void>;
  /** Alle Anfragen seit dem letzten Aufruf. */
  requests(): TestRequest[];
  /** Andere Liga wählen: "t1" (am Anfang) oder "t2". */
  selectLeague(id: string): void;
}

/**
 * Umgebung für Tests ganzer Seiten: Die Liga "t1" ist gewählt, Nachfragen gelten als bestätigt, und der
 * Server antwortet erst, wenn der Test eine der Anfragen aus `requests()` beantwortet.
 */
export function pageTest(): PageTest {
  vi.stubGlobal('IntersectionObserver', VisibleObserver);
  const dialogs: Pick<ActionDialogs, 'confirm' | 'toast' | 'error'> = {
    confirm: () => Promise.resolve(true),
    toast: () => Promise.resolve(),
    error: () => Promise.resolve(),
  };
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideRouter([]),
      provideIonicAngular({ mode: 'md' }),
      { provide: ActionDialogs, useValue: dialogs },
    ],
  });
  const settings = TestBed.inject(SettingsService);
  settings.serverUrl.set('https://server.test');
  settings.playerPhotos.set(false);
  TestBed.inject(LeagueService).leagues.set([
    { id: 't1', name: 'Testliga', competitionId: '1', ownUserId: 'u1', isActive: true },
    { id: 't2', name: 'Zweite Liga', competitionId: '1', ownUserId: 'u1', isActive: true },
  ]);
  const http = TestBed.inject(HttpTestingController);
  const refresh = TestBed.inject(RefreshService);

  return {
    async open<T>(page: Type<T>, inputs: Record<string, unknown> = {}): Promise<ComponentFixture<T>> {
      const fixture = TestBed.createComponent(page);
      for (const [name, value] of Object.entries(inputs)) {
        fixture.componentRef.setInput(name, value);
      }
      await settle(fixture);
      return fixture;
    },
    async notify(fixture: ComponentFixture<unknown>): Promise<void> {
      refresh.tick.update((tick) => tick + 1);
      await settle(fixture);
    },
    requests: (): TestRequest[] => http.match(() => true),
    selectLeague: (id: string): void => settings.leagueId.set(id),
  };
}

/** Wartet, bis angestoßene Promises durch sind, ohne etwas zu zeichnen. */
export async function pause(): Promise<void> {
  for (let i = 0; i < 5; i++) {
    await new Promise((resolve) => setTimeout(resolve));
  }
}

/** Wartet, bis angestoßene Promises und Effekte durch sind und alles gezeichnet ist. */
export async function settle(fixture: ComponentFixture<unknown>): Promise<void> {
  for (let i = 0; i < 5; i++) {
    fixture.detectChanges();
    await new Promise((resolve) => setTimeout(resolve));
  }
  fixture.detectChanges();
}

/** Antwort geben und abwarten, was die Seite daraus macht. */
export async function answer(
  fixture: ComponentFixture<unknown>,
  request: TestRequest,
  body: object | null,
  status = 200,
): Promise<void> {
  request.flush(body, { status, statusText: String(status) });
  await settle(fixture);
}

/** Sichtbarer Text mit einfachen Leerzeichen. */
export function textOf(fixture: ComponentFixture<unknown>, selector?: string): string {
  const root = fixture.nativeElement as HTMLElement;
  const element = selector ? root.querySelector(selector) : root;
  return (element?.textContent ?? '').replace(/\s+/g, ' ').trim();
}

export async function clickButton(fixture: ComponentFixture<unknown>, label: string): Promise<void> {
  const buttons = (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLElement>('ion-button');
  const button = [...buttons].find((candidate) => candidate.textContent?.trim() === label);
  if (!button) {
    throw new Error(`Kein Knopf "${label}"`);
  }
  button.click();
  await settle(fixture);
}
