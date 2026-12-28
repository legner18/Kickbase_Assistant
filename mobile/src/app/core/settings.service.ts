import { Injectable, signal } from '@angular/core';
import { Preferences } from '@capacitor/preferences';

const SERVER_KEY = 'serverUrl';
const LEAGUE_KEY = 'leagueId';
const PHOTOS_KEY = 'playerPhotos';
const MARKET_SORT_KEY = 'marketSort';

export type MarketSort = 'expires' | 'score' | 'points' | 'price' | 'trend';

/**
 * Auf dem Gerät gespeicherte Einstellungen. Die Serveradresse steht bewusst nicht im Code: das Repo
 * ist öffentlich und die Api liegt unter einem versteckten Pfad.
 */
@Injectable({ providedIn: 'root' })
export class SettingsService {
  readonly serverUrl = signal<string | null>(null);
  readonly leagueId = signal<string | null>(null);
  /** Spielerfotos in Listen (je Foto rund 120 kB, danach im Speicher des Handys). */
  readonly playerPhotos = signal(true);
  /** Zuletzt gewählte Sortierung des Transfermarkts. */
  readonly marketSort = signal<MarketSort>('expires');

  private loaded?: Promise<void>;

  /** Einmal beim Start; danach sind die Signale gefüllt. */
  load(): Promise<void> {
    this.loaded ??= (async () => {
      const [server, league, photos, marketSort] = await Promise.all([
        Preferences.get({ key: SERVER_KEY }),
        Preferences.get({ key: LEAGUE_KEY }),
        Preferences.get({ key: PHOTOS_KEY }),
        Preferences.get({ key: MARKET_SORT_KEY }),
      ]);
      this.serverUrl.set(server.value);
      this.leagueId.set(league.value);
      this.playerPhotos.set(photos.value !== 'false');
      this.marketSort.set((marketSort.value as MarketSort | null) ?? 'expires');
    })();
    return this.loaded;
  }

  async setServerUrl(url: string | null): Promise<void> {
    this.serverUrl.set(url);
    if (url) {
      await Preferences.set({ key: SERVER_KEY, value: url });
    } else {
      await Preferences.remove({ key: SERVER_KEY });
    }
  }

  async setLeagueId(id: string): Promise<void> {
    this.leagueId.set(id);
    await Preferences.set({ key: LEAGUE_KEY, value: id });
  }

  async setPlayerPhotos(on: boolean): Promise<void> {
    this.playerPhotos.set(on);
    await Preferences.set({ key: PHOTOS_KEY, value: String(on) });
  }

  async setMarketSort(sort: MarketSort): Promise<void> {
    this.marketSort.set(sort);
    await Preferences.set({ key: MARKET_SORT_KEY, value: sort });
  }
}

/**
 * Macht aus der Eingabe eine saubere Basisadresse ohne Schrägstrich am Ende. Nur https: im Netz
 * soll nichts unverschlüsselt laufen.
 * @returns null, wenn die Eingabe keine https-Adresse ist.
 */
export function normalizeServerUrl(input: string): string | null {
  let text = input.trim();
  if (!text) {
    return null;
  }
  if (!/^[a-z]+:\/\//i.test(text)) {
    text = `https://${text}`;
  }
  try {
    const url = new URL(text);
    // http nur für die eigene Api beim Entwickeln im Browser (ng serve gegen dotnet run).
    const local = url.protocol === 'http:' && ['localhost', '127.0.0.1'].includes(url.hostname);
    if ((url.protocol !== 'https:' && !local) || !url.hostname) {
      return null;
    }
    return `${url.origin}${url.pathname}`.replace(/\/+$/, '');
  } catch {
    return null;
  }
}
