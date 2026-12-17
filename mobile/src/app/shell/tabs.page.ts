import { Component, inject } from '@angular/core';
import {
  IonIcon,
  IonLabel,
  IonSelect,
  IonSelectOption,
  IonTabBar,
  IonTabButton,
  IonTabs,
  IonToolbar,
} from '@ionic/angular';
import { addIcons } from 'ionicons';
import {
  calendarOutline,
  cartOutline,
  ellipsisHorizontal,
  newspaperOutline,
  peopleOutline,
  pulseOutline,
  shirtOutline,
  swapHorizontalOutline,
  trophyOutline,
} from 'ionicons/icons';
import { LeagueService } from '../core/league.service';

interface MainTab {
  tab: string;
  label: string;
  icon: string;
}

/** Hauptnavigation: Leiste oben, wie gewünscht, und darüber die Ligaauswahl. */
@Component({
  selector: 'app-tabs',
  template: `
    <ion-tabs (ionTabsDidChange)="reveal($event.tab)">
      <div slot="top" class="top">
        <ion-toolbar>
          <div class="brand" slot="start">
            <span class="logo">KA</span>
            <span class="name">Kickbase Assistant</span>
          </div>
          @if (leagues.leagues().length > 1) {
            <ion-select
              slot="end"
              interface="popover"
              aria-label="Liga"
              [value]="leagues.selectedId()"
              (ionChange)="leagues.select($event.detail.value)"
            >
              @for (league of leagues.leagues(); track league.id) {
                <ion-select-option [value]="league.id">{{ league.name }}</ion-select-option>
              }
            </ion-select>
          } @else if (leagues.selected(); as league) {
            <span slot="end" class="league">{{ league.name }}</span>
          }
        </ion-toolbar>
        <ion-tab-bar>
          @for (item of tabs; track item.tab) {
            <ion-tab-button [tab]="item.tab">
              <ion-icon aria-hidden="true" [name]="item.icon"></ion-icon>
              <ion-label>{{ item.label }}</ion-label>
            </ion-tab-button>
          }
        </ion-tab-bar>
      </div>
    </ion-tabs>
  `,
  styles: `
    .top {
      background: var(--ion-toolbar-background, var(--ion-background-color));
      padding-top: var(--ion-safe-area-top, 0);
    }
    ion-toolbar {
      --min-height: 48px;
      padding-top: 0 !important;
    }
    .brand {
      display: flex;
      align-items: center;
      gap: 8px;
      padding-inline-start: 12px;
      font-weight: 700;
    }
    .logo {
      display: grid;
      place-items: center;
      width: 28px;
      height: 28px;
      border-radius: 8px;
      background: var(--ion-color-primary);
      color: var(--ion-color-primary-contrast);
      font-size: 12px;
      letter-spacing: 0.5px;
    }
    .name {
      font-size: 16px;
    }
    .league {
      padding-inline-end: 16px;
      color: var(--ion-color-medium);
      font-size: 14px;
    }
    ion-select {
      max-width: 50vw;
      padding-inline-end: 12px;
      font-size: 14px;
    }
    /* Acht Tabs passen nicht nebeneinander: die Leiste scrollt seitlich. */
    ion-tab-bar {
      justify-content: flex-start;
      overflow-x: auto;
      scrollbar-width: none;
      border-bottom: 1px solid var(--ion-border-color, rgba(255, 255, 255, 0.08));
      border-top: none;
    }
    ion-tab-button {
      flex: 0 0 auto;
      min-width: 76px;
    }
  `,
  imports: [IonTabs, IonTabBar, IonTabButton, IonIcon, IonLabel, IonToolbar, IonSelect, IonSelectOption],
})
export class TabsPage {
  protected readonly leagues = inject(LeagueService);

  protected readonly tabs: MainTab[] = [
    { tab: 'news', label: 'News', icon: 'newspaper-outline' },
    { tab: 'liga', label: 'Liga', icon: 'swap-horizontal-outline' },
    { tab: 'markt', label: 'Markt', icon: 'cart-outline' },
    { tab: 'kader', label: 'Kader', icon: 'shirt-outline' },
    { tab: 'live', label: 'Live', icon: 'pulse-outline' },
    { tab: 'tabelle', label: 'Tabelle', icon: 'trophy-outline' },
    { tab: 'spieltag', label: 'Spieltag', icon: 'calendar-outline' },
    { tab: 'mehr', label: 'Mehr', icon: 'ellipsis-horizontal' },
  ];

  constructor() {
    addIcons({
      newspaperOutline,
      swapHorizontalOutline,
      cartOutline,
      shirtOutline,
      pulseOutline,
      trophyOutline,
      calendarOutline,
      ellipsisHorizontal,
      peopleOutline,
    });
    void this.leagues.refresh();
  }

  /** Bei acht Tabs liegt der gewählte evtl. außerhalb der sichtbaren Leiste: dann hinscrollen. */
  protected reveal(tab: string): void {
    const button = [...document.querySelectorAll<HTMLIonTabButtonElement>("ion-tab-button")].find((b) => b.tab === tab);
    button?.scrollIntoView({ behavior: "smooth", inline: "center", block: "nearest" });
  }
}
