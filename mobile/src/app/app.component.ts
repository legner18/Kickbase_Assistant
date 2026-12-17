import { Component, inject } from '@angular/core';
import { Capacitor } from '@capacitor/core';
import { StatusBar, Style } from '@capacitor/status-bar';
import { IonApp, IonRouterOutlet } from '@ionic/angular';
import { PushService } from './core/push.service';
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
  private readonly push = inject(PushService);

  constructor() {
    if (Capacitor.isNativePlatform()) {
      void StatusBar.setStyle({ style: Style.Dark }).catch(() => undefined);
    }
    void this.settings.load().then(() => (this.settings.serverUrl() ? this.push.init() : undefined));
  }
}
