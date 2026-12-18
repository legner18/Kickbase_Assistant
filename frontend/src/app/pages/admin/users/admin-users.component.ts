import { Component, OnInit, computed, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { AdminApiService } from '../admin-api.service';
import { StateBadge, WhenPipe, describeError, formatCount } from '../admin-format';
import { AdminLoadErrorComponent } from '../admin-load-error.component';
import { AccountStatus, AdminPushDevice, AdminUser, KickbaseLoginState } from '../admin-models';

const STATUS_BADGES: Record<AccountStatus, StateBadge> = {
  Pending: { text: 'wartet', css: 'badge-warning' },
  Approved: { text: 'freigegeben', css: 'badge-good' },
  Blocked: { text: 'gesperrt', css: 'badge-serious' },
};

const LOGIN_BADGES: Record<KickbaseLoginState, StateBadge & { hint: string | null }> = {
  Ok: { text: 'ok', css: 'badge-good', hint: null },
  Failed: { text: 'fehlgeschlagen', css: 'badge-critical', hint: null },
  PasswordRejected: {
    text: 'Passwort abgelehnt',
    css: 'badge-critical',
    hint: 'Hier hilft nur, sich mit dem aktuellen Kickbase-Passwort neu anzumelden.',
  },
  Outdated: { text: 'lange nicht geprüft', css: 'badge-warning', hint: 'Läuft der Worker noch? Das steht unter „Läufe“.' },
  NotChecked: { text: 'noch nicht geprüft', css: 'badge-neutral', hint: null },
  Paused: { text: 'pausiert', css: 'badge-neutral', hint: 'Geladen wird nur für freigegebene Konten.' },
};

const NEWS_SCOPES: Record<AdminPushDevice['newsScope'], string> = { All: 'alle News', Squad: 'News zum Kader', Off: 'keine News' };

@Component({
  selector: 'app-admin-users',
  imports: [AdminLoadErrorComponent, WhenPipe],
  templateUrl: './admin-users.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['../admin-shared.css', './admin-users.component.css'],
})
export class AdminUsersComponent implements OnInit {
  private readonly api = inject(AdminApiService);

  protected readonly statusBadges = STATUS_BADGES;
  protected readonly loginBadges = LOGIN_BADGES;
  protected readonly newsScopes = NEWS_SCOPES;

  protected readonly users = signal<AdminUser[] | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly message = signal<{ text: string; failed: boolean } | null>(null);

  protected readonly summary = computed(() => {
    const users = this.users() ?? [];
    const pending = users.filter((user) => user.status === 'Pending').length;
    const blocked = users.filter((user) => user.status === 'Blocked').length;
    return [
      formatCount(users.length, 'Konto', 'Konten'),
      pending > 0 ? formatCount(pending, 'wartet auf Freigabe', 'warten auf Freigabe') : null,
      blocked > 0 ? `${blocked} gesperrt` : null,
    ]
      .filter((part) => part !== null)
      .join(' · ');
  });

  ngOnInit(): void {
    void this.load();
  }

  protected async load(): Promise<void> {
    this.loadError.set(null);
    try {
      this.users.set(await this.api.getUsers());
    } catch (error) {
      console.error('Konten konnten nicht geladen werden.', error);
      this.loadError.set(describeError(error));
    }
  }

  protected onApproveClick(user: AdminUser): void {
    void this.run(() => this.api.approveUser(user.id), `${user.name} ist freigegeben. Die Ligen werden jetzt geladen.`);
  }

  protected onBlockClick(user: AdminUser): void {
    if (!confirm(`${user.name} sperren? Das Konto wird überall abgemeldet und nicht mehr geladen.`)) {
      return;
    }
    void this.run(() => this.api.blockUser(user.id), `${user.name} ist gesperrt und überall abgemeldet.`);
  }

  protected devicesLabel(user: AdminUser): string {
    return (
      `${formatCount(user.sessions.length, 'angemeldetes Gerät', 'angemeldete Geräte')} · ` +
      formatCount(user.pushDevices.length, 'Gerät mit Push', 'Geräte mit Push')
    );
  }

  private async run(action: () => Promise<unknown>, success: string): Promise<void> {
    this.busy.set(true);
    this.message.set(null);
    try {
      await action();
      this.message.set({ text: success, failed: false });
      await this.load();
    } catch (error) {
      console.error(error);
      this.message.set({ text: describeError(error), failed: true });
    } finally {
      this.busy.set(false);
    }
  }
}
