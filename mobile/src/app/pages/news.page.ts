import { Component, inject, signal } from '@angular/core';
import {
  IonContent,
  IonIcon,
  IonItem,
  IonLabel,
  IonList,
  IonRefresher,
  IonRefresherContent,
  IonSegment,
  IonSegmentButton,
  IonSpinner,
  RefresherCustomEvent,
} from '@ionic/angular';
import { addIcons } from 'ionicons';
import { newspaperOutline } from 'ionicons/icons';
import { firstValueFrom } from 'rxjs';
import { ApiService } from '../core/api.service';
import { relativeTime } from '../core/format';
import { NewsItem } from '../core/models';
import { onRefresh } from '../core/refresh.service';
import { PlayerAvatarComponent } from './player-avatar.component';

/** Tab 1: LigaInsider-News, auf Wunsch nur zu Spielern aus dem eigenen Kader. */
@Component({
  selector: 'app-news',
  template: `
    <ion-content>
      <ion-refresher slot="fixed" (ionRefresh)="refresh($event)">
        <ion-refresher-content></ion-refresher-content>
      </ion-refresher>

      <ion-segment [value]="onlySquad() ? 'squad' : 'all'" (ionChange)="setFilter($event.detail.value)">
        <ion-segment-button value="all"><ion-label>Alle</ion-label></ion-segment-button>
        <ion-segment-button value="squad"><ion-label>Mein Kader</ion-label></ion-segment-button>
      </ion-segment>

      @if (loading()) {
        <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
      } @else if (error()) {
        <div class="state">{{ error() }}</div>
      } @else if (items().length === 0) {
        <div class="state">Keine News.</div>
      } @else {
        <ion-list>
          @for (item of items(); track item.id) {
            <ion-item [href]="item.url" target="_blank" rel="noopener" detail="false">
              @if (item.playerId || item.playerName) {
                <app-player-avatar slot="start" class="lead" [playerId]="item.playerId" [name]="item.playerName" />
              } @else {
                <span slot="start" class="lead icon"><ion-icon name="newspaper-outline"></ion-icon></span>
              }
              <ion-label class="ion-text-wrap">
                <div class="meta">
                  @if (item.isOwnPlayer) {
                    <span class="pill primary">Kader</span>
                  }
                  @if (item.playerName) {
                    <strong>{{ item.playerName }}</strong>
                  }
                  @if (item.teamName) {
                    <span class="team">{{ item.teamName }}</span>
                  }
                  <span class="time">{{ time(item.firstSeenAt) }}</span>
                </div>
                <h3>{{ item.title }}</h3>
              </ion-label>
            </ion-item>
          }
        </ion-list>
      }
    </ion-content>
  `,
  styles: `
    ion-segment {
      margin: 12px 16px 4px;
      width: auto;
    }
    .lead {
      align-self: flex-start;
      margin-top: 12px;
    }
    .icon {
      display: grid;
      place-items: center;
      width: 40px;
      height: 40px;
      border-radius: 50%;
      background: rgba(255, 255, 255, 0.07);
      color: var(--ion-color-medium);
      font-size: 20px;
    }
    .meta {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 6px;
      margin-bottom: 4px;
      font-size: 13px;
    }
    .team,
    .time {
      color: var(--ion-color-medium);
    }
    .time {
      margin-left: auto;
    }
    h3 {
      font-size: 15px !important;
      line-height: 1.35;
    }
  `,
  imports: [
    IonContent,
    IonRefresher,
    IonRefresherContent,
    IonSegment,
    IonSegmentButton,
    IonIcon,
    IonLabel,
    IonList,
    IonItem,
    IonSpinner,
    PlayerAvatarComponent,
  ],
})
export class NewsPage {
  private readonly api = inject(ApiService);

  protected readonly items = signal<NewsItem[]>([]);
  protected readonly onlySquad = signal(false);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly time = relativeTime;
  private request = 0;

  constructor() {
    addIcons({ newspaperOutline });
    void this.load();
    onRefresh(() => {
      // Läuft schon das erste Laden oder ein Filterwechsel, kommt ohnehin alles frisch.
      if (!this.loading()) {
        void this.load(true);
      }
    });
  }

  protected setFilter(value: unknown): void {
    this.onlySquad.set(value === 'squad');
    this.loading.set(true);
    void this.load();
  }

  protected async refresh(event: RefresherCustomEvent): Promise<void> {
    await this.load();
    await event.target.complete();
  }

  /** `silent`: Geht es schief, bleiben die alten News ohne Fehlermeldung stehen. */
  private async load(silent = false): Promise<void> {
    const current = ++this.request;
    try {
      const items = await firstValueFrom(this.api.getNews(this.onlySquad()));
      if (current === this.request) {
        this.items.set(items);
        this.error.set(null);
      }
    } catch {
      if (current === this.request && !(silent && this.items().length > 0)) {
        this.error.set('News konnten nicht geladen werden.');
      }
    } finally {
      if (current === this.request) {
        this.loading.set(false);
      }
    }
  }
}
