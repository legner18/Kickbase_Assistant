import { Component, computed, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IonItem, IonLabel, IonList, IonSelect, IonSelectOption } from '@ionic/angular';
import { POSITION_LABELS, money, signedMoney, trendClass } from '../core/format';
import { detailLinks } from '../core/links';
import { Player } from '../core/models';
import { playerProfit, profitSummary } from '../core/profit';

type SortKey = 'position' | 'value' | 'points' | 'average' | 'trend';

/** Kader-Liste mit Summen und Sortierung; für den eigenen Kader und den anderer Manager. */
@Component({
  selector: 'app-player-list',
  template: `
    <div class="summary">
      <div>
        <div class="label">Kaderwert</div>
        <div class="value num">{{ money(totalValue()) }}</div>
      </div>
      <div>
        <div class="label">MW heute</div>
        <div class="value num" [class]="trend(totalChange())">{{ signed(totalChange()) }}</div>
      </div>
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

    <div class="sort">
      <span>Sortieren</span>
      <ion-select interface="popover" aria-label="Sortierung" [value]="sort()" (ionChange)="sort.set($event.detail.value)">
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
          <span slot="start" class="pill">{{ labels[p.position] ?? '–' }}</span>
          <ion-label>
            <h3>{{ p.name }}</h3>
            <p>
              {{ p.teamName ?? '–' }} · {{ p.totalPoints }} Pkt. · Ø {{ p.averagePoints.toFixed(0) }}
              @if (p.latestLineupStatus) {
                · {{ p.latestLineupStatus }}
              }
            </p>
          </ion-label>
          <div slot="end" class="price">
            <div class="num">{{ money(p.marketValue) }}</div>
            <div class="num small" [class]="trend(p.latestMarketValueChange)">
              {{ signed(p.latestMarketValueChange) }}
            </div>
            @if (showProfit()) {
              @let value = profit(p);
              @if (value !== null) {
                <div class="num small" [class]="trend(value)">
                  Bilanz {{ signed(value) }}{{ p.acquisitionKind === 'assigned' ? ' (Start)' : '' }}
                </div>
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
      display: grid;
      grid-auto-flow: column;
      gap: 8px;
      margin: 12px 16px 4px;
      padding: 12px;
      border-radius: 12px;
      background: var(--ion-card-background);
    }
    .label {
      color: var(--ion-color-medium);
      font-size: 11px;
      text-transform: uppercase;
      letter-spacing: 0.05em;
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
    .price {
      text-align: right;
      font-weight: 600;
    }
    .small {
      font-size: 12px;
      font-weight: 500;
    }
    .note {
      color: var(--ion-color-medium);
      font-size: 11px;
      font-weight: 500;
    }
  `,
  imports: [IonList, IonItem, IonLabel, IonSelect, IonSelectOption, RouterLink],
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
