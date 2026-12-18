import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AppInstallService } from '../../core/app-install.service';
import { AuthService, AuthSessionInfo } from '../../core/auth.service';
import { ALL_ALERT_KINDS, NewsPushScope } from '../../core/models';
import { PushNotificationService } from '../../core/push-notification.service';
import { AdminApiService } from '../admin/admin-api.service';

const NEWS_SCOPES: { value: NewsPushScope; label: string; description: string }[] = [
  { value: 'All', label: 'Alle News', description: 'Jede LigaInsider-Meldung, dein Kader mit ⭐' },
  { value: 'Squad', label: 'Nur mein Kader', description: 'Nur Meldungen zu deinen eigenen Spielern' },
  { value: 'Off', label: 'Aus', description: 'Keine News' },
];

@Component({
  selector: 'app-app-settings',
  imports: [DatePipe, RouterLink],
  templateUrl: './app-settings.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './app-settings.component.css',
})
export class AppSettingsComponent implements OnInit {
  readonly appInstall = inject(AppInstallService);
  readonly push = inject(PushNotificationService);
  readonly auth = inject(AuthService);
  private readonly adminApi = inject(AdminApiService);

  readonly newsScopes = NEWS_SCOPES;
  readonly busy = signal(false);
  readonly message = signal<string | null>(null);
  readonly sessions = signal<AuthSessionInfo[] | null>(null);
  readonly pendingAccounts = signal(0);

  ngOnInit(): void {
    void this.loadSessions();
    void this.loadPendingAccounts();
  }

  onLogoutClick(): void {
    this.run(() => this.auth.logout());
  }

  onRevokeClick(id: number): void {
    this.run(async () => {
      await this.auth.revokeSession(id);
      await this.loadSessions();
    });
  }

  private async loadSessions(): Promise<void> {
    try {
      this.sessions.set(await this.auth.getSessions());
    } catch (error) {
      console.error('Angemeldete Geräte konnten nicht geladen werden.', error);
    }
  }

  private async loadPendingAccounts(): Promise<void> {
    if (!this.auth.isAdmin()) {
      return;
    }
    try {
      const users = await this.adminApi.getUsers();
      this.pendingAccounts.set(users.filter((user) => user.status === 'Pending').length);
    } catch (error) {
      console.error('Wartende Konten konnten nicht gezählt werden.', error);
    }
  }

  onEnableClick(): void {
    this.run(() => this.push.enable());
  }

  onDisableClick(): void {
    this.run(() => this.push.disable());
  }

  onNewsScopeChange(newsScope: NewsPushScope): void {
    this.run(() => this.push.update({ newsScope }));
  }

  onAlertsChange(event: Event): void {
    const enabled = (event.target as HTMLInputElement).checked;
    this.run(() => this.push.update({ alerts: enabled ? ALL_ALERT_KINDS : [] }));
  }

  onTestClick(): void {
    this.run(async () => {
      const delivered = await this.push.sendTest();
      return delivered
        ? 'Test ist raus und sollte gleich ankommen.'
        : 'Der Push-Dienst hat den Test nicht angenommen. Details stehen im Log der Api.';
    });
  }

  private async run(action: () => Promise<string | void>): Promise<void> {
    this.busy.set(true);
    this.message.set(null);
    try {
      this.message.set((await action()) ?? null);
    } catch (error) {
      console.error(error);
      this.message.set(this.push.isBlocked() ? null : this.describe(error));
    } finally {
      this.busy.set(false);
    }
  }

  private describe(error: unknown): string {
    return error instanceof Error && !(error instanceof DOMException)
      ? error.message
      : 'Das hat nicht geklappt. Server erreichbar und Benachrichtigungen erlaubt?';
  }
}
