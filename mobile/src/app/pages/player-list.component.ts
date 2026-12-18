import { Component, computed, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IonItem, IonLabel, IonList, IonSelect, IonSelectOption } from '@ionic/angular';
import { POSITION_LABELS, money, signedMoney, trendClass } from '../core/format';
import { detailLinks } from '../core/links';
import { Player } from '../core/models';
import { playerProfit, profitSummary } from '../core/profit';
import { PlayerAvatarComponent } from './player-avatar.component';

type SortKey = 'position' | 'value' | 'points' | 'average' | 'trend';

/** Kader-Liste mit Summen und Sortierung; für den eigenen Kader und den anderer Manager. */
@Component({
  selector: 'app-player-list',
  template: `
    <div class="summary">
      <div class="head">
        <div>
          <div class="label">Kaderwert</div>
          <div class="big num">{{ money(totalValue()) }}</div>
        </div>
        <div class="today">
          <div class="label">MW heute</div>
          <div class="value num" [class]="trend(totalChange())">{{ signed(totalChange()) }}</div>
        </div>
      </div>
      <div class="stats">
        @if (showProfit() && profits().total !== null) {
          <div>
            <div class="label">Bilanz</div>
            <div class="value num" [class]="trend(profits().total)">{{ signed(profits().total) }}</div>
            @if (profits().missing > 0) {
              <div class="note">ohne {{ profits().missing }}</div>
            }
          </div>
        }
        <div>
          <div class="label">Spieler</div>
          <div class="value num">{{ players().length }}</div>
        </div>
      </div>
    </div>

    <div class="sort">
      <span>Sortieren</span>
      <ion-select
        interface="popover"
        aria-label="Sortierung"
        [value]="sort()"
        (ionChange)="sort.set($event.detail.value)"
      >
        <ion-select-option value="position">Position</ion-select-option>
        <ion-select-option value="value">Marktwert</ion-select-option>
        <ion-select-option value="trend">MW-Trend</ion-select-option>
        <ion-select-option value="points">Punkte</ion-select-option>
        <ion-select-option value="average">Schnitt</ion-select-option>
      </ion-select>
    </div>

    <ion-list>
      @for (p of sorted(); track p.id) {
        <ion-item [routerLink]="links.player(p.id)" [queryParams]="{ name: p.name }" detail="false">
          <app-player-avatar
            slot="start"
            [playerId]="p.id"
            [name]="p.name"
            [position]="p.position"
            [teamId]="p.teamId"
            [teamName]="p.teamName"
            [startProbability]="p.startProbability"
          />
          <ion-label class="ion-text-nowrap">
            <h3>{{ p.name }}</h3>
            <p>
              <span class="pill" [class]="posClass(p.position)">{{ labels[p.position] ?? '–' }}</span>
              {{ p.totalPoints }} Pkt. · Ø {{ p.averagePoints.toFixed(0) }} · {{ p.teamName ?? '–' }}
            </p>
          </ion-label>
          <div slot="end" class="price">
            <div class="num mv">{{ money(p.marketValue) }}</div>
            <div class="num small" [class]="trend(p.latestMarketValueChange)">
              {{ signed(p.latestMarketValueChange) }}
            </div>
            @if (showProfit()) {
              @let value = profit(p);
              @if (value !== null) {
                <div class="num small profit" [class]="trend(value)">Bilanz {{ signed(value) }}</div>
                @if (p.acquisitionKind === 'assigned') {
                  <div class="note">(Start)</div>
                }
              } @else {
                <div class="note">Kaufpreis unbekannt</div>
              }
            }
          </div>
        </ion-item>
      }
    </ion-list>
  `,
  styles: `
    .summary {
      margin: 12px 16px 4px;
      padding: 14px;
      border: 1px solid rgba(255, 255, 255, 0.06);
      border-radius: 14px;
      background:
        linear-gradient(135deg, rgba(var(--ion-color-primary-rgb), 0.16), transparent 60%), var(--ion-card-background);
    }
    .head {
      display: flex;
      align-items: flex-end;
      justify-content: space-between;
      gap: 12px;
    }
    .today {
      text-align: right;
    }
    .stats {
      display: grid;
      grid-auto-columns: 1fr;
      grid-auto-flow: column;
      gap: 8px;
      margin-top: 12px;
      padding-top: 10px;
      border-top: 1px solid rgba(255, 255, 255, 0.06);
    }
    .label {
      color: var(--ion-color-medium);
      font-size: 11px;
      text-transform: uppercase;
      letter-spacing: 0.05em;
    }
    .big {
      font-size: 24px;
      font-weight: 800;
      line-height: 1.2;
    }
    .value {
      margin-top: 2px;
      font-size: 16px;
      font-weight: 700;
    }
    .sort {
      display: flex;
      align-items: center;
      justify-content: flex-end;
      gap: 4px;
      padding: 0 12px;
      color: var(--ion-color-medium);
      font-size: 13px;
    }
    h3 {
      font-weight: 600 !important;
    }
    /* Eine Zeile: Zahlen vorn, der Verein (steht auch am Wappen) wird notfalls gekürzt. */
    p {
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    .price {
      text-align: right;
      font-weight: 600;
    }
    .mv {
      font-size: 15px;
      font-weight: 700;
    }
    .small {
      font-size: 12px;
      font-weight: 500;
    }
    .profit {
      font-size: 11px;
    }
    .note {
      color: var(--ion-color-medium);
      font-size: 11px;
      font-weight: 500;
    }
  `,
  imports: [IonList, IonItem, IonLabel, IonSelect, IonSelectOption, RouterLink, PlayerAvatarComponent],
})
export class PlayerListComponent {
  protected readonly links = detailLinks();
  readonly players = input.required<Player[]>();
  /**
   * Bilanz (Marktwert minus Kaufpreis bzw. Startwert) je Spieler und gesamt - für den eigenen Kader
   * und den anderer Manager. Spieler ohne bekannten Einstand zählen nicht mit.
   */
  readonly showProfit = input(true);

  protected readonly sort = signal<SortKey>('position');

  protected readonly sorted = computed(() => [...this.players()].sort(comparer(this.sort())));
  protected readonly totalValue = computed(() => this.players().reduce((sum, p) => sum + p.marketValue, 0));
  protected readonly totalChange = computed(() =>
    this.players().reduce((sum, p) => sum + (p.latestMarketValueChange ?? 0), 0),
  );
  protected readonly profits = computed(() => profitSummary(this.players()));

  protected readonly labels = POSITION_LABELS;
  protected readonly profit = playerProfit;
  protected readonly money = money;
  protected readonly signed = signedMoney;
  protected readonly trend = trendClass;

  /** Farbe der Position (global.scss), unbekannte grau. */
  protected posClass(position: number): string {
    return `pos-${POSITION_LABELS[position] ? position : 0}`;
  }
}

function comparer(sort: SortKey): (a: Player, b: Player) => number {
  switch (sort) {
    case 'value':
      return (a, b) => b.marketValue - a.marketValue;
    case 'trend':
      return (a, b) => (b.latestMarketValueChange ?? 0) - (a.latestMarketValueChange ?? 0);
    case 'points':
      return (a, b) => b.totalPoints - a.totalPoints;
    case 'average':
      return (a, b) => b.averagePoints - a.averagePoints;
    default:
      return (a, b) => a.position - b.position || b.marketValue - a.marketValue;
  }
}
