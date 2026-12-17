import { Injectable, computed, inject, signal } from '@angular/core';
import { SwPush } from '@angular/service-worker';
import { firstValueFrom } from 'rxjs';
import { ApiService } from './api.service';
import { PushSettings, PushSubscriptionRequest } from './models';

@Injectable({ providedIn: 'root' })
export class PushNotificationService {
  private readonly swPush = inject(SwPush);
  private readonly api = inject(ApiService);

  readonly isSupported = this.swPush.isEnabled && 'Notification' in window && 'PushManager' in window;
  readonly settings = signal<PushSettings | null>(null);
  readonly isActive = computed(() => this.settings() !== null);
  readonly isBlocked = signal(this.isSupported && Notification.permission === 'denied');
  readonly messages$ = this.swPush.messages;

  // Bei jedem App-Start: meldet ein vorhandenes Abo erneut an, falls der Server es verloren oder der
  // Browser die Schlüssel erneuert hat, und holt die gespeicherten Einstellungen.
  async restore(): Promise<void> {
    if (!this.isSupported) {
      return;
    }
    const subscription = await firstValueFrom(this.swPush.subscription);
    if (subscription) {
      await this.save(subscription);
    }
  }

  async enable(): Promise<void> {
    const { publicKey } = await firstValueFrom(this.api.getPushPublicKey());
    if (!publicKey) {
      throw new Error('Auf dem Server sind noch keine Web-Push-Schlüssel hinterlegt.');
    }

    try {
      await this.save(await this.swPush.requestSubscription({ serverPublicKey: publicKey }));
    } finally {
      this.isBlocked.set(Notification.permission === 'denied');
    }
  }

  async update(changes: Partial<PushSettings>): Promise<void> {
    await this.save(await this.currentSubscription(), changes);
  }

  async disable(): Promise<void> {
    const { endpoint } = await this.currentSubscription();
    await firstValueFrom(this.api.deletePushSubscription(endpoint));
    await this.swPush.unsubscribe();
    this.settings.set(null);
  }

  async sendTest(): Promise<boolean> {
    const { endpoint } = await this.currentSubscription();
    const { delivered } = await firstValueFrom(this.api.sendPushTest(endpoint));
    return delivered;
  }

  private async currentSubscription(): Promise<PushSubscription> {
    const subscription = await firstValueFrom(this.swPush.subscription);
    if (!subscription) {
      this.settings.set(null);
      throw new Error('Das Push-Abo ist abgelaufen. Bitte neu einschalten.');
    }
    return subscription;
  }

  private async save(subscription: PushSubscription, changes: Partial<PushSettings> = {}): Promise<void> {
    const { endpoint, keys } = subscription.toJSON();
    const request: PushSubscriptionRequest = {
      endpoint: endpoint ?? '',
      p256dh: keys?.['p256dh'] ?? '',
      auth: keys?.['auth'] ?? '',
      ...changes,
    };
    this.settings.set(await firstValueFrom(this.api.savePushSubscription(request)));
  }
}
