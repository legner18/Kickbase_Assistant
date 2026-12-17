import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { IonButton, IonCheckbox, IonContent, IonInput, IonInputPasswordToggle, IonItem, IonList, IonNote, IonSpinner } from '@ionic/angular';
import { AuthService } from '../core/auth.service';
import { LeagueService } from '../core/league.service';
import { PushService } from '../core/push.service';
import { SettingsService, normalizeServerUrl } from '../core/settings.service';

/**
 * Erster Start: Adresse des eigenen Servers und das Kickbase-Konto. Die Adresse wird nur auf dem
 * Handy gespeichert, damit der versteckte Pfad nicht im öffentlichen Repo landet; E-Mail und Passwort
 * auf Wunsch verschlüsselt im Android-Keystore.
 */
@Component({
  selector: 'app-connect',
  template: `
    <ion-content class="ion-padding">
      <div class="wrap">
        <div class="logo">KA</div>
        <h1>Kickbase Assistant</h1>
        <p class="lead">Gib die Adresse des Servers ein, so wie du sie im Browser öffnest, und melde dich mit deinem Kickbase-Konto an.</p>

        <ion-list lines="none">
          <ion-item>
            <ion-input
              label="Serveradresse"
              labelPlacement="stacked"
              type="url"
              inputmode="url"
              autocomplete="url"
              placeholder="https://example.de/pfad"
              [(ngModel)]="address"
            ></ion-input>
          </ion-item>
          <ion-item>
            <ion-input
              label="Kickbase-E-Mail"
              labelPlacement="stacked"
              type="email"
              inputmode="email"
              autocomplete="username"
              [(ngModel)]="email"
            ></ion-input>
          </ion-item>
          <ion-item>
            <ion-input
              label="Kickbase-Passwort"
              labelPlacement="stacked"
              type="password"
              autocomplete="current-password"
              [(ngModel)]="password"
              (keyup.enter)="connect()"
            >
              <ion-input-password-toggle slot="end"></ion-input-password-toggle>
            </ion-input>
          </ion-item>
          <ion-item>
            <ion-checkbox labelPlacement="end" justify="start" [(ngModel)]="remember">
              Passwort auf dem Handy merken
            </ion-checkbox>
          </ion-item>
        </ion-list>

        @if (error()) {
          <ion-note [color]="waiting() ? 'medium' : 'danger'" class="error">{{ error() }}</ion-note>
        }

        <ion-button expand="block" [disabled]="busy()" (click)="connect()">
          @if (busy()) {
            <ion-spinner name="crescent"></ion-spinner>
          } @else {
            Anmelden
          }
        </ion-button>
        <p class="hint">
          E-Mail und Passwort liegen verschlüsselt im Android-Keystore; läuft die Anmeldung ab, meldet sich die
          App damit selbst wieder an. Der Server speichert das Passwort ebenfalls verschlüsselt, um für dich bei
          Kickbase zu laden. Neue Konten muss der Admin erst freigeben.
        </p>
      </div>
    </ion-content>
  `,
  styles: `
    .wrap {
      max-width: 420px;
      margin: 12vh auto 0;
    }
    .logo {
      display: grid;
      place-items: center;
      width: 64px;
      height: 64px;
      margin-bottom: 16px;
      border-radius: 18px;
      background: var(--ion-color-primary);
      color: #fff;
      font-size: 24px;
      font-weight: 800;
    }
    h1 {
      margin: 0 0 6px;
      font-weight: 800;
    }
    .lead {
      margin: 0 0 24px;
      color: var(--ion-color-medium);
    }
    ion-list {
      margin-bottom: 12px;
      border-radius: 12px;
      overflow: hidden;
    }
    .hint {
      margin: 16px 4px 0;
      font-size: 13px;
      color: var(--ion-color-medium);
    }
    .error {
      display: block;
      margin: 0 4px 12px;
    }
  `,
  imports: [
    FormsModule,
    IonContent,
    IonList,
    IonItem,
    IonInput,
    IonInputPasswordToggle,
    IonCheckbox,
    IonButton,
    IonNote,
    IonSpinner,
  ],
})
export class ConnectPage {
  private readonly auth = inject(AuthService);
  private readonly settings = inject(SettingsService);
  private readonly push = inject(PushService);
  private readonly leagues = inject(LeagueService);
  private readonly router = inject(Router);

  protected address = this.settings.serverUrl() ?? '';
  protected email = this.auth.savedEmail() ?? '';
  protected password = '';
  protected remember = true;
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  /** Konto wartet auf Freigabe: Hinweis statt Fehler. */
  protected readonly waiting = signal(false);

  constructor() {
    void this.auth.load().then(() => (this.email ||= this.auth.savedEmail() ?? ''));
  }

  async connect(): Promise<void> {
    const url = normalizeServerUrl(this.address);
    if (!url) {
      this.error.set('Bitte eine https-Adresse eingeben.');
      return;
    }
    if (!this.email.trim() || !this.password) {
      this.error.set('Bitte E-Mail und Passwort deines Kickbase-Kontos eingeben.');
      return;
    }

    this.busy.set(true);
    this.error.set(null);
    this.waiting.set(false);
    try {
      const status = await this.auth.status(url).catch(() => null);
      if (!status || typeof status.authenticated !== 'boolean') {
        this.error.set('Unter dieser Adresse antwortet kein Kickbase Assistant.');
        return;
      }
      await this.auth.login(url, this.email.trim(), this.password, this.remember);
      await this.settings.setServerUrl(url);
      void this.leagues.refresh();
      this.password = '';
      void this.push.init();
      await this.router.navigateByUrl('/tabs/news', { replaceUrl: true });
    } catch (error) {
      this.waiting.set(error instanceof HttpErrorResponse && error.status === 403 && error.error?.title === 'Pending');
      this.error.set(describe(error));
    } finally {
      this.busy.set(false);
    }
  }
}

function describe(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    switch (error.status) {
      case 401:
        return 'E-Mail oder Passwort stimmt nicht (so wie bei Kickbase).';
      case 403:
        return typeof error.error?.detail === 'string' ? error.error.detail : 'Dein Konto ist noch nicht freigegeben.';
      case 502:
        return 'Kickbase ist gerade nicht erreichbar. Versuch es gleich noch einmal.';
      case 503:
        return 'Auf dem Server fehlt noch der Schlüssel für die Kickbase-Passwörter.';
      case 429:
        return 'Zu viele Versuche. Warte eine Minute.';
      case 0:
        return 'Der Server ist gerade nicht erreichbar.';
    }
  }
  return 'Die Anmeldung hat nicht geklappt.';
}
