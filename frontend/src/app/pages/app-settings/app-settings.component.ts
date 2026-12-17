import { Component, inject, signal } from '@angular/core';
import { AppInstallService } from '../../core/app-install.service';
import { ALL_ALERT_KINDS, NewsPushScope } from '../../core/models';
import { PushNotificationService } from '../../core/push-notification.service';

const NEWS_SCOPES: { value: NewsPushScope; label: string; description: string }[] = [
  { value: 'All', label: 'Alle News', description: 'Jede LigaInsider-Meldung, dein Kader mit ⭐' },
  { value: 'Squad', label: 'Nur mein Kader', description: 'Nur Meldungen zu deinen eigenen Spielern' },
  { value: 'Off', label: 'Aus', description: 'Keine News' },
];

@Component({
  selector: 'app-app-settings',
  templateUrl: './app-settings.component.html',
  styleUrl: './app-settings.component.css',
})
export class AppSettingsComponent {
  readonly appInstall = inject(AppInstallService);
  readonly push = inject(PushNotificationService);

  readonly newsScopes = NEWS_SCOPES;
  readonly busy = signal(false);
  readonly message = signal<string | null>(null);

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
