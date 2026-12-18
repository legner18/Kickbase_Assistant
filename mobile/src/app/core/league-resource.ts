import { Signal, effect, inject, signal, untracked } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import { LeagueService } from './league.service';
import { onRefresh } from './refresh.service';

export interface LeagueResource<T> {
  readonly value: Signal<T | null>;
  readonly loading: Signal<boolean>;
  readonly error: Signal<string | null>;
  /** Neu laden, z. B. beim Herunterziehen; behält die alten Daten, bis die neuen da sind. */
  reload(): Promise<void>;
}

/**
 * Lädt Daten der gewählten Liga und lädt neu, sobald eine andere Liga gewählt wird. Kommt die App
 * zurück oder trifft eine Benachrichtigung ein (RefreshService), lädt sie still neu.
 * Muss im Konstruktor (Injection-Kontext) aufgerufen werden.
 */
export function leagueResource<T>(
  loader: (leagueId: string) => Observable<T>,
  errorText = 'Daten konnten nicht geladen werden.',
): LeagueResource<T> {
  const leagues = inject(LeagueService);
  const value = signal<T | null>(null);
  const loading = signal(true);
  const error = signal<string | null>(null);
  let request = 0;

  const load = async (leagueId: string | null) => {
    if (!leagueId) {
      return;
    }
    const current = ++request;
    try {
      const result = await firstValueFrom(loader(leagueId));
      if (current === request) {
        value.set(result);
        error.set(null);
      }
    } catch {
      if (current === request) {
        error.set(errorText);
      }
    } finally {
      if (current === request) {
        loading.set(false);
      }
    }
  };

  effect(() => {
    const leagueId = leagues.selectedId();
    untracked(() => {
      loading.set(true);
      value.set(null);
      void load(leagueId);
    });
  });

  // Still: die alten Daten bleiben stehen, bis die neuen da sind.
  onRefresh(() => void load(leagues.selectedId()));

  return {
    value,
    loading,
    error,
    reload: () => load(leagues.selectedId()),
  };
}
