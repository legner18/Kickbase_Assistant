import { Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import {
  AlertController,
  IonButton,
  IonContent,
  IonItem,
  IonLabel,
  IonList,
  IonNote,
  IonSelect,
  IonSelectOption,
  IonSpinner,
  IonToggle,
  ToastController,
} from '@ionic/angular';
import { AlertKind, NewsPushScope } from '../core/models';
import { PushService } from '../core/push.service';
import { SettingsService } from '../core/settings.service';

interface AlertOption {
  kind: AlertKind;
  label: string;
  hint: string;
}

/** "Mehr": Benachrichtigungen, Ruhezeit und Server. */
@Component({
  selector: 'app-settings',
  template: `
    <ion-content>
      <div class="section-title">Benachrichtigungen</div>

      @if (!push.available) {
        <ion-list>
          <ion-item>
            <ion-label class="ion-text-wrap">
              <p>
                Push ist in dieser Version noch nicht eingerichtet: Die App wurde ohne Firebase-Konfiguration
                (google-services.json) gebaut.
              </p>
            </ion-label>
          </ion-item>
        </ion-list>
      } @else if (!push.token()) {
        <ion-list>
          <ion-item>
            <ion-label class="ion-text-wrap">
              <h3>Push ist aus</h3>
              <p>News, Aufstellungs- und Verkaufs-Alarme direkt aufs Handy.</p>
            </ion-label>
          </ion-item>
        </ion-list>
        @if (push.permission() === 'denied') {
          <ion-note class="hint" color="warning">
            Benachrichtigungen sind für die App in den Android-Einstellungen blockiert.
          </ion-note>
        }
        <div class="actions">
          <ion-button expand="block" [disabled]="busy()" (click)="enable()">
            @if (busy()) {
              <ion-spinner name="crescent"></ion-spinner>
            } @else {
              Benachrichtigungen aktivieren
            }
          </ion-button>
        </div>
      } @else {
        @if (push.settings(); as settings) {
          <ion-list>
            <ion-item>
              <ion-select
                label="LigaInsider-News"
                interface="popover"
                [value]="settings.newsScope"
                (ionChange)="setNewsScope($event.detail.value)"
              >
                <ion-select-option value="All">Alle</ion-select-option>
                <ion-select-option value="Squad">Nur mein Kader</ion-select-option>
                <ion-select-option value="Off">Aus</ion-select-option>
              </ion-select>
            </ion-item>
          </ion-list>

          <div class="section-title">Alarme</div>
          <ion-list>
            @for (option of alertOptions; track option.kind) {
              <ion-item>
                <ion-toggle [checked]="enabled().has(option.kind)" (ionChange)="toggleAlert(option.kind, $event.detail.checked)">
                  <ion-label class="ion-text-wrap">
                    {{ option.label }}
                    <p>{{ option.hint }}</p>
                  </ion-label>
                </ion-toggle>
              </ion-item>
            }
          </ion-list>

          <div class="section-title">Ruhezeit</div>
          <ion-list>
            <ion-item>
              <ion-toggle [checked]="settings.quietHours.enabled" (ionChange)="setQuiet({ enabled: $event.detail.checked })">
                <ion-label class="ion-text-wrap">
                  Nachts lautlos
                  <p>Benachrichtigungen kommen in dieser Zeit ohne Ton.</p>
                </ion-label>
              </ion-toggle>
            </ion-item>
            @if (settings.quietHours.enabled) {
              <ion-item>
                <ion-select label="Von" interface="popover" [value]="settings.quietHours.from" (ionChange)="setQuiet({ from: $event.detail.value })">
                  @for (h of hours; track h) {
                    <ion-select-option [value]="h">{{ hourLabel(h) }}</ion-select-option>
                  }
                </ion-select>
              </ion-item>
              <ion-item>
                <ion-select label="Bis" interface="popover" [value]="settings.quietHours.to" (ionChange)="setQuiet({ to: $event.detail.value })">
                  @for (h of hours; track h) {
                    <ion-select-option [value]="h">{{ hourLabel(h) }}</ion-select-option>
                  }
                </ion-select>
              </ion-item>
            }
          </ion-list>
        } @else {
          <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
        }

        <div class="actions">
          <ion-button expand="block" fill="outline" (click)="test()">Test-Benachrichtigung senden</ion-button>
          <ion-button expand="block" fill="clear" color="medium" (click)="disable()">Push ausschalten</ion-button>
        </div>
      }

      <div class="section-title">Server</div>
      <ion-list>
        <ion-item>
          <ion-label class="ion-text-wrap">
            <p>{{ settings.serverUrl() }}</p>
          </ion-label>
        </ion-item>
      </ion-list>
      <div class="actions">
        <ion-button expand="block" fill="clear" color="danger" (click)="disconnect()">Server ändern</ion-button>
      </div>
    </ion-content>
  `,
  styles: `
    .actions {
      padding: 8px 16px;
    }
    .hint {
      display: block;
      padding: 8px 16px 0;
    }
  `,
  imports: [
    IonContent,
    IonList,
    IonItem,
    IonLabel,
    IonToggle,
    IonSelect,
    IonSelectOption,
    IonButton,
    IonNote,
    IonSpinner,
  ],
})
export class SettingsPage {
  protected readonly push = inject(PushService);
  protected readonly settings = inject(SettingsService);
  private readonly router = inject(Router);
  private readonly toasts = inject(ToastController);
  private readonly alerts = inject(AlertController);

  protected readonly busy = signal(false);
  protected readonly enabled = computed(() => new Set(this.push.settings()?.alerts ?? []));
  protected readonly hours = Array.from({ length: 24 }, (_, h) => h);

  protected readonly alertOptions: AlertOption[] = [
    { kind: 'Lineup', label: 'Aufstellungs-Wächter', hint: 'Spieler aus deiner Elf steht nicht in der Startelf' },
    { kind: 'SellAlert', label: 'Verkaufs-Alarm', hint: 'Marktwert eines Kaderspielers kippt' },
    { kind: 'Balance', label: 'Kontostand', hint: 'Minus vor dem Spieltag und Verkaufsplan' },
    { kind: 'LiveEvent', label: 'Live-Ereignisse', hint: 'Tore, Karten, Auswechslungen deiner Spieler' },
    { kind: 'LiveLead', label: 'Führungswechsel', hint: 'Wenn sich die Spitze am Spieltag ändert' },
    { kind: 'DailySummary', label: 'Tageszusammenfassung', hint: 'Marktwerte und Kader am Morgen' },
  ];

  protected hourLabel(hour: number): string {
    return `${String(hour).padStart(2, '0')}:00`;
  }

  protected async enable(): Promise<void> {
    this.busy.set(true);
    try {
      const ok = await this.push.enable();
      if (!ok) {
        await this.toast('Ohne Berechtigung kann die App keine Benachrichtigungen zeigen.');
      }
    } catch {
      await this.toast('Anmeldung bei Firebase fehlgeschlagen.');
    } finally {
      this.busy.set(false);
    }
  }

  protected async disable(): Promise<void> {
    await this.push.disable();
  }

  protected async setNewsScope(scope: NewsPushScope): Promise<void> {
    await this.save({ newsScope: scope });
  }

  protected async toggleAlert(kind: AlertKind, on: boolean): Promise<void> {
    const alerts = new Set(this.enabled());
    if (on) {
      alerts.add(kind);
    } else {
      alerts.delete(kind);
    }
    await this.save({ alerts: [...alerts] });
  }

  protected async setQuiet(change: Partial<{ enabled: boolean; from: number; to: number }>): Promise<void> {
    const current = this.push.settings()?.quietHours ?? { enabled: false, from: 23, to: 7 };
    await this.save({ quietHours: { ...current, ...change } });
  }

  protected async test(): Promise<void> {
    try {
      const delivered = await this.push.sendTest();
      await this.toast(delivered ? 'Gesendet, gleich sollte sie ankommen.' : 'Der Server konnte nichts zustellen.');
    } catch {
      await this.toast('Server nicht erreichbar.');
    }
  }

  protected async disconnect(): Promise<void> {
    const alert = await this.alerts.create({
      header: 'Server ändern?',
      message: 'Die App vergisst die Adresse und meldet Push ab.',
      buttons: [
        { text: 'Abbrechen', role: 'cancel' },
        {
          text: 'Ändern',
          role: 'destructive',
          handler: async () => {
            await this.push.disable();
            await this.settings.setServerUrl(null);
            await this.router.navigateByUrl('/verbinden', { replaceUrl: true });
          },
        },
      ],
    });
    await alert.present();
  }

  private async save(change: Parameters<PushService['save']>[0]): Promise<void> {
    try {
      await this.push.save(change);
    } catch {
      await this.toast('Speichern fehlgeschlagen.');
    }
  }

  private async toast(message: string): Promise<void> {
    const toast = await this.toasts.create({ message, duration: 2500, position: 'bottom' });
    await toast.present();
  }
}
