import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { SecureStoragePlugin } from 'capacitor-secure-storage-plugin';
import { firstValueFrom } from 'rxjs';
import { SettingsService } from './settings.service';

const TOKEN_KEY = 'sessionToken';
const EMAIL_KEY = 'kickbaseEmail';
const PASSWORD_KEY = 'kickbasePassword';
/** Aus der Zeit mit App-Passwort, wird beim Start entfernt. */
const LEGACY_PASSWORD_KEY = 'appPassword';

export interface AuthUser {
  id: string;
  name: string;
  email: string;
  isAdmin: boolean;
}

export interface AuthStatus {
  authenticated: boolean;
  user: AuthUser | null;
}

export type AccountStatus = 'Pending' | 'Approved' | 'Blocked';

export interface AdminUserInfo {
  id: string;
  name: string;
  email: string;
  status: AccountStatus;
  isAdmin: boolean;
  createdAt: string;
  lastLoginAt: string | null;
  passwordRejected: boolean;
  leagueCount: number;
}

/**
 * Anmeldung mit dem Kickbase-Konto. Sitzungs-Token und (wenn gewünscht) E-Mail und Passwort liegen
 * verschlüsselt im Android-Keystore. Läuft die Sitzung ab, meldet sich die App damit selbst wieder
 * an; ohne gemerktes Passwort geht es zurück auf "Verbinden".
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly settings = inject(SettingsService);

  readonly token = signal<string | null>(null);
  readonly passwordSaved = signal(false);
  readonly user = signal<AuthUser | null>(null);
  readonly isAdmin = computed(() => this.user()?.isAdmin === true);
  /** Zuletzt benutzte E-Mail, zum Vorbelegen auf "Verbinden". */
  readonly savedEmail = signal<string | null>(null);

  private loaded?: Promise<void>;
  private relogging?: Promise<boolean>;

  load(): Promise<void> {
    this.loaded ??= (async () => {
      await remove(LEGACY_PASSWORD_KEY);
      const [token, email, password] = await Promise.all([read(TOKEN_KEY), read(EMAIL_KEY), read(PASSWORD_KEY)]);
      this.token.set(token);
      this.savedEmail.set(email);
      this.passwordSaved.set(!!email && !!password);
    })();
    return this.loaded;
  }

  /** Ohne Anmeldung abrufbar: prüft, ob unter der Adresse ein Kickbase Assistant läuft. */
  status(base: string): Promise<AuthStatus> {
    return firstValueFrom(this.http.get<AuthStatus>(`${base}/api/auth/status`));
  }

  /** Wer angemeldet ist (Name, Admin), für "Mehr". */
  async refreshUser(): Promise<void> {
    const base = this.settings.serverUrl();
    if (!base || !this.token()) {
      return;
    }
    const status = await this.status(base);
    this.user.set(status.user);
  }

  async login(base: string, email: string, password: string, remember: boolean): Promise<void> {
    const response = await firstValueFrom(
      this.http.post<{ token: string; user: AuthUser }>(`${base}/api/auth/login`, {
        email,
        password,
        client: 'App',
        deviceName: 'Android-App',
      }),
    );
    await SecureStoragePlugin.set({ key: TOKEN_KEY, value: response.token });
    this.token.set(response.token);
    this.user.set(response.user);

    await SecureStoragePlugin.set({ key: EMAIL_KEY, value: email });
    this.savedEmail.set(email);
    if (remember) {
      await SecureStoragePlugin.set({ key: PASSWORD_KEY, value: password });
    } else {
      await remove(PASSWORD_KEY);
    }
    this.passwordSaved.set(remember);
  }

  /**
   * Neue Sitzung mit den gemerkten Zugangsdaten, wenn die alte abgelaufen ist. Mehrere gleichzeitige
   * 401-Antworten lösen nur einen Login aus.
   * @returns true, wenn die App wieder angemeldet ist.
   */
  relogin(): Promise<boolean> {
    this.relogging ??= (async () => {
      const base = this.settings.serverUrl();
      const [email, password] = await Promise.all([read(EMAIL_KEY), read(PASSWORD_KEY)]);
      if (!base || !email || !password) {
        return false;
      }
      try {
        await this.login(base, email, password, true);
        return true;
      } catch (error) {
        // Passwort bei Kickbase geändert: das gemerkte gilt nicht mehr.
        if (error instanceof HttpErrorResponse && error.status === 401) {
          await remove(PASSWORD_KEY);
          this.passwordSaved.set(false);
        }
        return false;
      }
    })().finally(() => (this.relogging = undefined));
    return this.relogging;
  }

  /** Meldet das Handy am Server ab und vergisst Token und Passwort (die E-Mail bleibt zum Vorbelegen). */
  async logout(): Promise<void> {
    const base = this.settings.serverUrl();
    if (base && this.token()) {
      await firstValueFrom(this.http.post(`${base}/api/auth/logout`, {})).catch(() => undefined);
    }
    await this.forget();
  }

  /** Vergisst Token und Passwort nur auf dem Handy. */
  async forget(): Promise<void> {
    await Promise.all([remove(TOKEN_KEY), remove(PASSWORD_KEY)]);
    this.token.set(null);
    this.user.set(null);
    this.passwordSaved.set(false);
  }

  getUsers(): Promise<AdminUserInfo[]> {
    return firstValueFrom(this.http.get<AdminUserInfo[]>(`${this.settings.serverUrl()}/api/admin/users`));
  }

  approveUser(id: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`${this.settings.serverUrl()}/api/admin/users/${encodeURIComponent(id)}/approve`, {}));
  }

  blockUser(id: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`${this.settings.serverUrl()}/api/admin/users/${encodeURIComponent(id)}/block`, {}));
  }
}

/** Der Speicher wirft, wenn ein Schlüssel fehlt; hier heißt das einfach "nichts gespeichert". */
async function read(key: string): Promise<string | null> {
  try {
    return (await SecureStoragePlugin.get({ key })).value || null;
  } catch {
    return null;
  }
}

async function remove(key: string): Promise<void> {
  await SecureStoragePlugin.remove({ key }).catch(() => undefined);
}
