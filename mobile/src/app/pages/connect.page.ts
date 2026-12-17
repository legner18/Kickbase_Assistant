import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { IonButton, IonContent, IonInput, IonItem, IonList, IonNote, IonSpinner } from '@ionic/angular';
import { firstValueFrom } from 'rxjs';
import { ApiService } from '../core/api.service';
import { PushService } from '../core/push.service';
import { SettingsService, normalizeServerUrl } from '../core/settings.service';

/**
 * Erster Start: Adresse des eigenen Servers eingeben. Sie wird nur auf dem Handy gespeichert, damit
 * der versteckte Pfad nicht im öffentlichen Repo landet.
 */
@Component({
  selector: 'app-connect',
  template: `
    <ion-content class="ion-padding">
      <div class="wrap">
        <div class="logo">KA</div>
        <h1>Kickbase Assistant</h1>
        <p class="lead">Gib die Adresse deines Servers ein, so wie du sie im Browser öffnest.</p>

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
              (keyup.enter)="connect()"
            ></ion-input>
          </ion-item>
        </ion-list>

        @if (error()) {
          <ion-note color="danger" class="error">{{ error() }}</ion-note>
        }

        <ion-button expand="block" [disabled]="busy()" (click)="connect()">
          @if (busy()) {
            <ion-spinner name="crescent"></ion-spinner>
          } @else {
            Verbinden
          }
        </ion-button>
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
    .error {
      display: block;
      margin: 0 4px 12px;
    }
  `,
  imports: [FormsModule, IonContent, IonList, IonItem, IonInput, IonButton, IonNote, IonSpinner],
})
export class ConnectPage {
  private readonly api = inject(ApiService);
  private readonly settings = inject(SettingsService);
  private readonly push = inject(PushService);
  private readonly router = inject(Router);

  protected address = this.settings.serverUrl() ?? '';
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  async connect(): Promise<void> {
    const url = normalizeServerUrl(this.address);
    if (!url) {
      this.error.set('Bitte eine https-Adresse eingeben.');
      return;
    }

    this.busy.set(true);
    this.error.set(null);
    try {
      const leagues = await firstValueFrom(this.api.probe(url));
      if (!Array.isArray(leagues)) {
        throw new Error('Unerwartete Antwort');
      }
      await this.settings.setServerUrl(url);
      void this.push.init();
      await this.router.navigateByUrl('/tabs/news', { replaceUrl: true });
    } catch {
      this.error.set('Unter dieser Adresse antwortet kein Kickbase Assistant.');
    } finally {
      this.busy.set(false);
    }
  }
}
