import { Signal, effect, inject, signal, untracked } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import { LeagueService } from './league.service';
import { onMarketValues, onRefresh } from './refresh.service';

export interface LeagueResource<T> {
  readonly value: Signal<T | null>;
  readonly loading: Signal<boolean>;
  readonly error: Signal<string | null>;
  /** Neu laden, z. B. beim Herunterziehen; behält die alten Daten, bis die neuen da sind. */
  reload(): Promise<void>;
}

/**
 * Lädt Daten der gewählten Liga und lädt neu, sobald eine andere Liga gewählt wird. Kommt die App
 * zurück oder trifft eine Benachrichtigung ein (RefreshService), lädt sie still neu - außer mit
 * `autoRefresh: false`, wenn die Komponente das selbst übernimmt (onRefresh), und mit `whenVisible`
 * erst, wenn sie zu sehen ist. Mit `marketValues` lädt sie auch, während nach 22 Uhr die neuen
 * Marktwerte eintreffen (onMarketValues).
 * Muss im Konstruktor (Injection-Kontext) aufgerufen werden.
 */
export function leagueResource<T>(
  loader: (leagueId: string) => Observable<T>,
  errorText: string | ((error: unknown) => string) = 'Daten konnten nicht geladen werden.',
  { autoRefresh = true, whenVisible = false, marketValues = false } = {},
): LeagueResource<T> {
  const leagues = inject(LeagueService);
  const value = signal<T | null>(null);
  const loading = signal(true);
  const error = signal<string | null>(null);
  let request = 0;

  /** `silent`: Geht es schief, bleiben die alten Daten ohne Fehlermeldung stehen. */
  const load = async (leagueId: string | null, silent = false) => {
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
    } catch (failure) {
      if (current === request && !(silent && value() !== null)) {
        error.set(typeof errorText === 'string' ? errorText : errorText(failure));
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

  if (autoRefresh) {
    onRefresh(() => void load(leagues.selectedId(), true), { whenVisible });
  }
  if (marketValues) {
    onMarketValues(() => void load(leagues.selectedId(), true));
  }

  return {
    value,
    loading,
    error,
    reload: () => load(leagues.selectedId()),
  };
}
