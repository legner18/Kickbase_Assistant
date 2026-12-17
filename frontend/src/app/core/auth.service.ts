import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from './api-config';
import { LeagueContextService } from './league-context.service';

export type AuthState = 'unknown' | 'loggedOut' | 'loggedIn';

export interface AuthUser {
  id: string;
  name: string;
  email: string;
  isAdmin: boolean;
}

export interface AuthSessionInfo {
  id: number;
  deviceName: string;
  client: 'Web' | 'App';
  createdAt: string;
  lastUsedAt: string;
  current: boolean;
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
 * Anmeldung mit dem Kickbase-Konto. Der Server prüft E-Mail und Passwort bei Kickbase und setzt ein
 * HttpOnly-Cookie; die Web-App merkt sich nur, wer angemeldet ist. Das Passwort selbst speichert
 * auf Wunsch der Passwort-Manager des Browsers.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly leagueContext = inject(LeagueContextService);

  readonly state = signal<AuthState>('unknown');
  readonly user = signal<AuthUser | null>(null);
  readonly isAdmin = computed(() => this.user()?.isAdmin === true);

  async check(): Promise<void> {
    try {
      const status = await firstValueFrom(
        this.http.get<{ authenticated: boolean; user: AuthUser | null }>(`${API_BASE_URL}/api/auth/status`),
      );
      this.user.set(status.user);
      this.state.set(status.authenticated ? 'loggedIn' : 'loggedOut');
    } catch {
      // Server nicht erreichbar: Login-Seite zeigen, dort kommt dann die Fehlermeldung.
      this.state.set('loggedOut');
    }
  }

  async login(email: string, password: string): Promise<void> {
    const response = await firstValueFrom(
      this.http.post<{ user: AuthUser }>(`${API_BASE_URL}/api/auth/login`, { email, password, client: 'Web' }),
    );
    if (this.user()?.id !== response.user.id) {
      this.leagueContext.reset();
    }
    this.user.set(response.user);
    this.state.set('loggedIn');
  }

  async logout(): Promise<void> {
    try {
      await firstValueFrom(this.http.post(`${API_BASE_URL}/api/auth/logout`, {}));
    } finally {
      // Neu laden, damit nichts vom bisherigen Benutzer im Speicher bleibt.
      window.location.reload();
    }
  }

  /** Vom Interceptor bei einer 401: die Anmeldung ist abgelaufen oder wurde woanders beendet. */
  sessionLost(): void {
    if (this.state() === 'loggedIn') {
      this.state.set('loggedOut');
    }
  }

  getSessions(): Promise<AuthSessionInfo[]> {
    return firstValueFrom(this.http.get<AuthSessionInfo[]>(`${API_BASE_URL}/api/auth/sessions`));
  }

  revokeSession(id: number): Promise<unknown> {
    return firstValueFrom(this.http.delete(`${API_BASE_URL}/api/auth/sessions/${id}`));
  }

  getUsers(): Promise<AdminUserInfo[]> {
    return firstValueFrom(this.http.get<AdminUserInfo[]>(`${API_BASE_URL}/api/admin/users`));
  }

  approveUser(id: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`${API_BASE_URL}/api/admin/users/${encodeURIComponent(id)}/approve`, {}));
  }

  blockUser(id: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`${API_BASE_URL}/api/admin/users/${encodeURIComponent(id)}/block`, {}));
  }
}
