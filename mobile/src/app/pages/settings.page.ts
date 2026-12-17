import { Component, OnInit, computed, inject, signal } from '@angular/core';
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
import { AdminUserInfo, AuthService } from '../core/auth.service';
import { PushService } from '../core/push.service';
import { SettingsService } from '../core/settings.service';

interface AlertOption {
  kind: AlertKind;
  label: string;
  hint: string;
}

/** "Mehr": Benachrichtigungen, Ruhezeit, Anmeldung, Konten (Admin) und Server. */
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

      <div class="section-title">Darstellung</div>
      <ion-list>
        <ion-item>
          <ion-toggle [checked]="settings.playerPhotos()" (ionChange)="settings.setPlayerPhotos($event.detail.checked)">
            <ion-label class="ion-text-wrap">
              Spielerfotos in Listen
              <p>Fotos und Wappen kommen von Kickbases Bilder-Server, ein Foto hat rund 120 kB und bleibt danach auf dem Handy. Auf der Spielerseite ist das Foto immer zu sehen.</p>
            </ion-label>
          </ion-toggle>
        </ion-item>
      </ion-list>

      <div class="section-title">Anmeldung</div>
      <ion-list>
        <ion-item>
          <ion-label class="ion-text-wrap">
            {{ auth.user()?.name ?? 'Angemeldet' }}
            <p>{{ auth.user()?.email ?? auth.savedEmail() }}</p>
            <p>
              {{ auth.passwordSaved() ? 'Kickbase-Passwort ist im Keystore gemerkt.' : 'Passwort ist nicht gemerkt, nach Ablauf fragt die App neu.' }}
            </p>
          </ion-label>
        </ion-item>
      </ion-list>
      <div class="actions">
        <ion-button expand="block" fill="clear" color="medium" (click)="logout()">Abmelden</ion-button>
      </div>

      @if (auth.isAdmin() && users(); as list) {
        <div class="section-title">Konten</div>
        <ion-list>
          @for (user of list; track user.id) {
            <ion-item>
              <ion-label class="ion-text-wrap">
                {{ user.name }}
                @switch (user.status) {
                  @case ('Pending') {
                    <ion-note color="warning"> · wartet</ion-note>
                  }
                  @case ('Blocked') {
                    <ion-note color="danger"> · gesperrt</ion-note>
                  }
                }
                @if (user.isAdmin) {
                  <ion-note color="success"> · Admin</ion-note>
                }
                <p>{{ user.email }} · {{ user.leagueCount }} Liga(en){{ user.passwordRejected ? ' · Passwort abgelehnt' : '' }}</p>
              </ion-label>
              @if (user.status !== 'Approved') {
                <ion-button slot="end" size="small" (click)="approve(user)">Freigeben</ion-button>
              } @else if (!user.isAdmin) {
                <ion-button slot="end" size="small" fill="clear" color="danger" (click)="block(user)">Sperren</ion-button>
              }
            </ion-item>
          }
        </ion-list>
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
export class SettingsPage implements OnInit {
  protected readonly push = inject(PushService);
  protected readonly settings = inject(SettingsService);
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly toasts = inject(ToastController);
  private readonly alerts = inject(AlertController);

  protected readonly busy = signal(false);
  protected readonly users = signal<AdminUserInfo[] | null>(null);
  protected readonly enabled = computed(() => new Set(this.push.settings()?.alerts ?? []));
  protected readonly hours = Array.from({ length: 24 }, (_, h) => h);

  protected readonly alertOptions: AlertOption[] = [
    { kind: 'Lineup', label: 'Aufstellungs-Wächter', hint: 'Spieler aus deiner Elf steht nicht in der Startelf' },
    { kind: 'SellAlert', label: 'Verkaufs-Alarm', hint: 'Marktwert eines Kaderspielers kippt' },
    { kind: 'Balance', label: 'Kontostand', hint: 'Minus vor dem Spieltag und Verkaufsplan' },
    { kind: 'LiveEvent', label: 'Live-Ereignisse', hint: 'Tore, Karten, Auswechslungen deiner Spieler' },
    { kind: 'LiveLead', label: 'Führungswechsel', hint: 'Wenn sich die Spitze am Spieltag ändert' },
    { kind: 'DailySummary', label: 'Tageszusammenfassung', hint: 'Marktwerte und Kader am Morgen' },
    { kind: 'OfferReceived', label: 'Gebote auf deine Spieler', hint: 'Ein Manager bietet auf einen deiner Spieler' },
    { kind: 'TransferResult', label: 'Ergebnis deiner Gebote', hint: 'Transfer geschafft oder kein Zuschlag' },
    { kind: 'LeagueTransfer', label: 'Transfers in der Liga', hint: 'Käufe und Verkäufe der anderen Manager' },
  ];

  async ngOnInit(): Promise<void> {
    try {
      await this.auth.refreshUser();
      await this.loadUsers();
    } catch {
      // Offline: Name und Konten bleiben leer, der Rest der Seite funktioniert.
    }
  }

  protected async approve(user: AdminUserInfo): Promise<void> {
    try {
      await this.auth.approveUser(user.id);
      await this.loadUsers();
      await this.toast(`${user.name} ist freigegeben.`);
    } catch {
      await this.toast('Freigeben hat nicht geklappt.');
    }
  }

  protected async block(user: AdminUserInfo): Promise<void> {
    const alert = await this.alerts.create({
      header: `${user.name} sperren?`,
      message: 'Das Konto wird überall abgemeldet und nicht mehr geladen.',
      buttons: [
        { text: 'Abbrechen', role: 'cancel' },
        {
          text: 'Sperren',
          role: 'destructive',
          handler: async () => {
            try {
              await this.auth.blockUser(user.id);
              await this.loadUsers();
            } catch {
              await this.toast('Sperren hat nicht geklappt.');
            }
          },
        },
      ],
    });
    await alert.present();
  }

  private async loadUsers(): Promise<void> {
    if (this.auth.isAdmin()) {
      this.users.set(await this.auth.getUsers());
    }
  }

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
      message: 'Die App meldet sich ab, schaltet Push aus und vergisst die Adresse.',
      buttons: [
        { text: 'Abbrechen', role: 'cancel' },
        {
          text: 'Ändern',
          role: 'destructive',
          handler: async () => {
            await this.push.disable();
            await this.auth.logout();
            await this.settings.setServerUrl(null);
            await this.router.navigateByUrl('/verbinden', { replaceUrl: true });
          },
        },
      ],
    });
    await alert.present();
  }

  protected async logout(): Promise<void> {
    const alert = await this.alerts.create({
      header: 'Abmelden?',
      message: 'Push wird ausgeschaltet und das gemerkte Kickbase-Passwort gelöscht.',
      buttons: [
        { text: 'Abbrechen', role: 'cancel' },
        {
          text: 'Abmelden',
          role: 'destructive',
          handler: async () => {
            await this.push.disable().catch(() => undefined);
            await this.auth.logout();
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
