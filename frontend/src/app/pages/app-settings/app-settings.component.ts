import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { AppInstallService } from '../../core/app-install.service';
import { AdminUserInfo, AuthService, AuthSessionInfo } from '../../core/auth.service';
import { ALL_ALERT_KINDS, NewsPushScope } from '../../core/models';
import { PushNotificationService } from '../../core/push-notification.service';

const NEWS_SCOPES: { value: NewsPushScope; label: string; description: string }[] = [
  { value: 'All', label: 'Alle News', description: 'Jede LigaInsider-Meldung, dein Kader mit ⭐' },
  { value: 'Squad', label: 'Nur mein Kader', description: 'Nur Meldungen zu deinen eigenen Spielern' },
  { value: 'Off', label: 'Aus', description: 'Keine News' },
];

@Component({
  selector: 'app-app-settings',
  imports: [DatePipe],
  templateUrl: './app-settings.component.html',
  styleUrl: './app-settings.component.css',
})
export class AppSettingsComponent implements OnInit {
  readonly appInstall = inject(AppInstallService);
  readonly push = inject(PushNotificationService);
  readonly auth = inject(AuthService);

  readonly newsScopes = NEWS_SCOPES;
  readonly busy = signal(false);
  readonly message = signal<string | null>(null);
  readonly sessions = signal<AuthSessionInfo[] | null>(null);
  readonly users = signal<AdminUserInfo[] | null>(null);

  ngOnInit(): void {
    void this.loadSessions();
    void this.loadUsers();
  }

  onApproveClick(id: string): void {
    this.run(async () => {
      await this.auth.approveUser(id);
      await this.loadUsers();
      return 'Freigegeben. Die Ligen werden jetzt geladen.';
    });
  }

  onBlockClick(id: string, name: string): void {
    if (!confirm(`${name} sperren? Das Konto wird überall abgemeldet und nicht mehr geladen.`)) {
      return;
    }
    this.run(async () => {
      await this.auth.blockUser(id);
      await this.loadUsers();
    });
  }

  private async loadUsers(): Promise<void> {
    if (!this.auth.isAdmin()) {
      return;
    }
    try {
      this.users.set(await this.auth.getUsers());
    } catch (error) {
      console.error('Konten konnten nicht geladen werden.', error);
    }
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
