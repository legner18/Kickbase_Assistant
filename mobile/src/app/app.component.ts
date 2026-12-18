import { Component, inject } from '@angular/core';
import { Capacitor } from '@capacitor/core';
import { StatusBar, Style } from '@capacitor/status-bar';
import { IonApp, IonRouterOutlet } from '@ionic/angular';
import { AuthService } from './core/auth.service';
import { PushService } from './core/push.service';
import { RefreshService } from './core/refresh.service';
import { SettingsService } from './core/settings.service';

@Component({
  selector: 'app-root',
  template: `
    <ion-app>
      <ion-router-outlet></ion-router-outlet>
    </ion-app>
  `,
  imports: [IonApp, IonRouterOutlet],
})
export class AppComponent {
  private readonly settings = inject(SettingsService);
  private readonly auth = inject(AuthService);
  private readonly push = inject(PushService);
  private readonly refresh = inject(RefreshService);

  constructor() {
    if (Capacitor.isNativePlatform()) {
      void StatusBar.setStyle({ style: Style.Dark }).catch(() => undefined);
    }
    // Offene Seiten laden neu, wenn die App nach einer Weile zurückkommt.
    this.refresh.start();
    // Push meldet sich beim Server an, das geht erst mit Anmeldung.
    void Promise.all([this.settings.load(), this.auth.load()]).then(() =>
      this.settings.serverUrl() && this.auth.token() ? this.push.init() : undefined,
    );
  }
}
