import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiService } from './api.service';
import { League } from './models';
import { SettingsService } from './settings.service';

/** Die Ligen vom Server und die gerade gewählte; alle Seiten zeigen Daten dieser Liga. */
@Injectable({ providedIn: 'root' })
export class LeagueService {
  private readonly api = inject(ApiService);
  private readonly settings = inject(SettingsService);

  readonly leagues = signal<League[]>([]);
  readonly error = signal<string | null>(null);

  readonly selected = computed(() => {
    const leagues = this.leagues();
    return leagues.find((league) => league.id === this.settings.leagueId()) ?? leagues[0] ?? null;
  });

  readonly selectedId = computed(() => this.selected()?.id ?? null);

  async refresh(): Promise<void> {
    try {
      const leagues = await firstValueFrom(this.api.getLeagues());
      this.leagues.set(leagues.filter((league) => league.isActive));
      this.error.set(null);
    } catch {
      this.error.set('Server nicht erreichbar.');
    }
  }

  select(id: string): Promise<void> {
    return this.settings.setLeagueId(id);
  }
}
