import { Injectable, NgZone, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Capacitor } from '@capacitor/core';
import { Preferences } from '@capacitor/preferences';
import { PushNotifications, Token } from '@capacitor/push-notifications';
import { firstValueFrom } from 'rxjs';
import { ApiService } from './api.service';
import { PushSettings, PushSubscriptionRequest } from './models';
import { PUSH_CONFIGURED } from './push-config.generated';
import { RefreshService } from './refresh.service';

const TOKEN_KEY = 'fcmToken';

/** Ziele, die der Server in Benachrichtigungen mitschickt (Seiten der Web-App), und der passende Tab. */
const ROUTE_TO_TAB: Record<string, string> = {
  news: 'news',
  live: 'live',
  aufstellung: 'kader',
  kader: 'kader',
  'verkaufs-alarm': 'kader',
  verkaufsplaner: 'kader',
  transfermarkt: 'markt',
  tabelle: 'tabelle',
  spieltag: 'spieltag',
  'liga-analyse': 'liga',
};

/** Markt-Alarme verlinken einen Spieler ("spieler/<id>"); er öffnet sich im Markt-Tab. */
const PLAYER_ROUTE = /^spieler\/([^/?#]+)$/;

/**
 * Push über Firebase Cloud Messaging. Der Token des Geräts wird beim Server registriert; der Server
 * kennt dazu die Einstellungen (welche Alarme, Ruhezeit).
 */
@Injectable({ providedIn: 'root' })
export class PushService {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  private readonly zone = inject(NgZone);
  private readonly refresh = inject(RefreshService);

  /** false, solange die App ohne google-services.json gebaut ist: dann gibt es keinen Push. */
  readonly available = PUSH_CONFIGURED && Capacitor.getPlatform() === 'android';
  readonly token = signal<string | null>(null);
  readonly settings = signal<PushSettings | null>(null);
  readonly permission = signal<'granted' | 'denied' | 'prompt'>('prompt');

  private listening = false;

  /** Beim Start: war Push schon an, Token auffrischen und Einstellungen holen. */
  async init(): Promise<void> {
    if (!this.available) {
      return;
    }
    this.listen();
    const status = await PushNotifications.checkPermissions();
    this.permission.set(status.receive === 'granted' ? 'granted' : status.receive === 'denied' ? 'denied' : 'prompt');
    const stored = await Preferences.get({ key: TOKEN_KEY });
    if (stored.value && status.receive === 'granted') {
      this.token.set(stored.value);
      await PushNotifications.register();
    }
  }

  /** Fragt die Berechtigung ab und meldet das Gerät an. */
  async enable(): Promise<boolean> {
    if (!this.available) {
      return false;
    }
    this.listen();
    let status = await PushNotifications.checkPermissions();
    if (status.receive !== 'granted') {
      status = await PushNotifications.requestPermissions();
    }
    this.permission.set(status.receive === 'granted' ? 'granted' : 'denied');
    if (status.receive !== 'granted') {
      return false;
    }
    await this.createChannels();
    const registered = new Promise<void>((resolve, reject) => {
      const done = PushNotifications.addListener('registration', () => {
        void done.then((handle) => handle.remove());
        resolve();
      });
      const failed = PushNotifications.addListener('registrationError', (error) => {
        void failed.then((handle) => handle.remove());
        reject(new Error(error.error));
      });
    });
    await PushNotifications.register();
    await registered;
    return true;
  }

  async disable(): Promise<void> {
    const token = this.token();
    if (token) {
      await firstValueFrom(this.api.deletePushSubscription(token)).catch(() => undefined);
    }
    await PushNotifications.unregister().catch(() => undefined);
    await Preferences.remove({ key: TOKEN_KEY });
    this.token.set(null);
    this.settings.set(null);
  }

  /** Speichert geänderte Einstellungen; nicht übergebene bleiben, wie sie sind. */
  async save(changes: Omit<PushSubscriptionRequest, 'endpoint' | 'channel'>): Promise<void> {
    const token = this.token();
    if (!token) {
      return;
    }
    const settings = await firstValueFrom(
      this.api.savePushSubscription({ endpoint: token, channel: 'Fcm', ...changes }),
    );
    this.settings.set(settings);
  }

  async sendTest(): Promise<boolean> {
    const token = this.token();
    if (!token) {
      return false;
    }
    const result = await firstValueFrom(this.api.sendPushTest(token));
    return result.delivered;
  }

  private listen(): void {
    if (this.listening) {
      return;
    }
    this.listening = true;

    void PushNotifications.addListener('registration', (token: Token) =>
      this.zone.run(async () => {
        this.token.set(token.value);
        await Preferences.set({ key: TOKEN_KEY, value: token.value });
        await this.save({}).catch(() => undefined);
      }),
    );

    // Bei offener App: Anzeigen übernimmt das Plugin (presentationOptions). Der Server hat die Daten vor
    // dem Senden schon nachgeführt (z. B. Kader nach einem Transfer) - die offenen Seiten holen sie.
    void PushNotifications.addListener('pushNotificationReceived', () =>
      this.zone.run(() => this.refresh.request({ catchUp: true })),
    );

    void PushNotifications.addListener('pushNotificationActionPerformed', (action) =>
      this.zone.run(() => {
        this.refresh.request();
        const target = String(action.notification.data?.url ?? '').replace(/^\/+/, '');
        const player = PLAYER_ROUTE.exec(target);
        void this.router.navigateByUrl(
          player ? `/tabs/markt/spieler/${player[1]}` : `/tabs/${ROUTE_TO_TAB[target] ?? 'news'}`,
        );
      }),
    );
  }

  /**
   * Zwei Kanäle, deren Ids der Server kennt (FcmPushService): normale Alarme mit Ton und einer für
   * die Ruhezeit ohne Ton. Lautstärke usw. kann man danach in den Android-Einstellungen ändern.
   */
  private async createChannels(): Promise<void> {
    await PushNotifications.createChannel({
      id: 'alerts',
      name: 'Alarme und News',
      description: 'Aufstellung, Verkaufs-Alarm, Live-Ereignisse, LigaInsider-News',
      importance: 4,
      visibility: 1,
      vibration: true,
    });
    await PushNotifications.createChannel({
      id: 'quiet',
      name: 'Ruhezeit',
      description: 'Benachrichtigungen während der eingestellten Ruhezeit, ohne Ton',
      importance: 2,
      visibility: 1,
      vibration: false,
    });
  }
}
