import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  IonButton,
  IonChip,
  IonInput,
  IonItem,
  IonLabel,
  IonList,
  IonNote,
  IonSelect,
  IonSelectOption,
  IonSpinner,
  IonToggle,
} from '@ionic/angular';
import { POSITION_LABELS, money, signedMoney, trendClass } from '../core/format';
import { leagueResource } from '../core/league-resource';
import { LeagueService } from '../core/league.service';
import { detailLinks } from '../core/links';
import { euros, roundPrice } from '../core/market-actions';
import {
  type SellPlanCombination,
  type SimulationPlan,
  type SimulatorMarketPlayer,
  type SimulatorSquadPlayer,
  EMPTY_PLAN,
  SimulatorService,
  initialPlan,
  simulate,
  usableCombinations,
  weightedPoints,
} from '../core/simulator';
import { PlayerAvatarComponent } from './player-avatar.component';

const dateTime = new Intl.DateTimeFormat('de-DE', {
  weekday: 'short',
  day: '2-digit',
  month: '2-digit',
  hour: '2-digit',
  minute: '2-digit',
});

/**
 * Verkaufs-Simulator im Kader-Tab: Verkäufe (und auf Wunsch Käufe) durchspielen und sofort sehen,
 * wie Kontostand, Teamwert, 33-%-Grenze und Mindestbesetzung danach aussehen. Rein rechnerisch –
 * verkauft wird nur auf der Spielerseite mit Bestätigung.
 */
@Component({
  selector: 'app-sell-simulator',
  template: `
    <ion-note class="banner">Nur Simulation – bei Kickbase ändert sich nichts.</ion-note>

    @if (resource.loading() && !resource.value()) {
      <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
    } @else if (resource.error() && !resource.value()) {
      <div class="state">{{ resource.error() }}</div>
    } @else if (resource.value()?.data; as d) {
      @if (result(); as r) {
        <div class="summary">
          <div>
            <div class="label">Kontostand danach</div>
            <div class="value num" [class.trend-down]="r.balanceAfter < 0">{{ money(r.balanceAfter) }}</div>
            <div class="sub num">jetzt {{ money(r.balanceNow) }}</div>
          </div>
          <div>
            <div class="label">Teamwert danach</div>
            <div class="value num">{{ money(r.teamValueAfter) }}</div>
            <div class="sub num">jetzt {{ money(r.teamValueNow) }}</div>
          </div>
          <div>
            <div class="label">Abstand 33-%-Grenze</div>
            <div class="value num" [class.trend-down]="r.headroomAfter < 0">{{ money(r.headroomAfter) }}</div>
            <div class="sub num">Grenze {{ money(r.floorAfter) }}</div>
          </div>
          <div>
            <div class="label">Kader danach</div>
            <div class="value num" [class.trend-down]="r.gaps.length > 0">{{ r.squadSizeAfter }} Spieler</div>
            <div class="sub num">
              @if (r.expectedPointsLost !== null && r.expectedPointsLost > 0) {
                −{{ points(r.expectedPointsLost) }} erw. Pkt.
              } @else {
                jetzt {{ r.squadSizeNow }}
              }
            </div>
          </div>
        </div>

        <div class="verdict" [class.bad]="r.balanceAfter < 0 || r.gaps.length > 0 || r.headroomAfter < 0">
          @if (r.balanceAfter < 0) {
            <div>
              Kontostand zum Anpfiff von Spieltag {{ d.nextMatchdayNumber }} ({{ kickoff(d.nextKickoffAt) }}) im Minus –
              dann gibt es 0 Punkte.
            </div>
          } @else {
            <div>
              Kontostand zum Anpfiff von Spieltag {{ d.nextMatchdayNumber }} ({{ kickoff(d.nextKickoffAt) }}) im Plus.
            </div>
          }
          @if (r.headroomAfter < 0) {
            <div>Unter der 33-%-Grenze – Kickbase lässt keine weiteren Gebote zu.</div>
          }
          @if (r.gaps.length > 0) {
            <div>Mindestbesetzung nicht erfüllt: {{ r.gaps.join(', ') }}</div>
          }
        </div>

        <div class="positions">
          @for (p of r.positions; track p.position) {
            <span class="pill" [class.gap]="p.count < p.minCount">
              {{ labels[p.position] ?? p.label }} {{ p.count }}<span class="min">/min {{ p.minCount }}</span>
            </span>
          }
        </div>

        @if (combinations().length > 0) {
          <div class="section-title">Verkaufsvorschlag</div>
          <ion-note class="hint">
            Bringt den Kontostand ohne Käufe ins Plus und kostet deine beste Elf dabei am wenigsten erwartete Punkte.
          </ion-note>
          <ion-list>
            @for (c of combinations(); track $index) {
              <ion-item lines="full">
                <ion-label class="ion-text-wrap">
                  <div class="faces">
                    @for (id of c.playerIds; track id) {
                      @let sp = squadById().get(id);
                      <app-player-avatar
                        [playerId]="id"
                        [name]="sp?.playerName"
                        [position]="sp?.position"
                        [size]="28"
                      />
                    }
                  </div>
                  <h3>{{ c.playerNames.join(', ') }}</h3>
                  <!-- Bricht zwischen den Angaben um, nicht in ihnen – so bleiben alle Stellen sichtbar. -->
                  <p>
                    <span class="num">Erlös {{ money(c.proceeds) }}</span> ·
                    <span class="num">danach {{ money(c.resultingBalance) }}</span> ·
                    @if (c.lostExpectedPoints > 0) {
                      <span class="num">−{{ points(c.lostExpectedPoints) }} erw. Pkt.</span>
                    } @else {
                      <span>beste Elf bleibt</span>
                    }
                  </p>
                  @if (c.openSlots) {
                    <p>
                      <span class="trend-down">
                        Danach {{ c.openSlots === 1 ? 'fehlt 1 Spieler' : 'fehlen ' + c.openSlots + ' Spieler' }} für
                        eine volle Elf.
                      </span>
                    </p>
                  }
                </ion-label>
                <ion-button slot="end" size="small" fill="outline" (click)="applyCombination(c)">Übernehmen</ion-button>
              </ion-item>
            }
          </ion-list>
        }

        <div class="section-title">Verkaufen</div>
        <ion-list>
          @for (p of d.squad; track p.playerId) {
            <ion-item lines="full" [class.selected]="isSold(p)">
              <app-player-avatar
                slot="start"
                [playerId]="p.playerId"
                [name]="p.playerName"
                [position]="p.position"
                [size]="40"
              />
              <ion-toggle
                [checked]="isSold(p)"
                (ionChange)="toggleSale(p, $event.detail.checked)"
                justify="space-between"
                [attr.aria-label]="p.playerName + ' verkaufen'"
              >
                <div class="name">{{ p.playerName }}</div>
                <div class="meta num">
                  <span [class]="'pill mini pos-' + p.position">{{ labels[p.position] ?? '–' }}</span>
                  MW&nbsp;{{ money(p.marketValue) }}
                  @if (p.purchasePrice !== null) {
                    ·
                    <span [class]="trend(saleFor(p) - p.purchasePrice)"
                      >Bilanz&nbsp;{{ signed(saleFor(p) - p.purchasePrice) }}</span
                    >
                  }
                </div>
                <div class="meta num">
                  @if (expectedPoints().get(p.playerId); as ep) {
                    ≈ {{ points(ep) }} Pkt. ·
                  }
                  @if (p.latestChange !== null) {
                    bis Anpfiff
                    <span [class]="trend(p.predictedChangeUntilKickoff)">{{
                      signed(p.predictedChangeUntilKickoff)
                    }}</span>
                  } @else {
                    keine Prognose
                  }
                </div>
              </ion-toggle>
            </ion-item>
            @if (isSold(p)) {
              <div class="editor">
                <ion-input
                  label="Verkaufspreis in €"
                  labelPlacement="stacked"
                  type="number"
                  inputmode="numeric"
                  min="1"
                  step="1000"
                  [value]="saleFor(p)"
                  (ionInput)="setSalePrice(p, $event.detail.value)"
                ></ion-input>
                <div class="chips">
                  @for (preset of salePresets(p); track preset.label) {
                    <ion-chip [outline]="preset.value !== saleFor(p)" (click)="setSale(p.playerId, preset.value)">
                      <ion-label>{{ preset.label }} · {{ money(preset.value) }}</ion-label>
                    </ion-chip>
                  }
                </div>
                <div class="editor-foot">
                  <span class="num muted">{{ euros(saleFor(p)) }}</span>
                  <ion-button
                    size="small"
                    fill="clear"
                    [routerLink]="links.player(p.playerId)"
                    [queryParams]="{ name: p.playerName }"
                  >
                    Auf den Markt stellen …
                  </ion-button>
                </div>
              </div>
            }
          }
        </ion-list>

        @if (d.market.length > 0) {
          <div class="section-title">Käufe dazurechnen</div>
          <ion-item lines="none" button="true" detail="false" (click)="marketOpen.set(!marketOpen())">
            <ion-label>
              {{ marketOpen() ? 'Transfermarkt ausblenden' : 'Transfermarkt anzeigen' }} ({{ d.market.length }})
              @if (r.purchasedCount > 0) {
                · {{ r.purchasedCount }} gewählt
              }
            </ion-label>
          </ion-item>
          @if (marketOpen()) {
            <ion-note class="hint">Deine offenen Gebote sind vorausgewählt.</ion-note>
            <ion-list>
              @for (m of d.market; track m.playerId) {
                <ion-item lines="full" [class.selected]="isBought(m)">
                  <app-player-avatar
                    slot="start"
                    [playerId]="m.playerId"
                    [name]="m.playerName"
                    [position]="m.position"
                    [size]="40"
                  />
                  <ion-toggle
                    [checked]="isBought(m)"
                    (ionChange)="togglePurchase(m, $event.detail.checked)"
                    justify="space-between"
                    [attr.aria-label]="m.playerName + ' kaufen'"
                  >
                    <div class="name">
                      {{ m.playerName }}
                      @if (m.ownOfferPrice !== null) {
                        <span class="pill primary">dein Gebot</span>
                      }
                    </div>
                    <div class="meta num">
                      <span [class]="'pill mini pos-' + m.position">{{ labels[m.position] ?? '–' }}</span>
                      MW&nbsp;{{ money(m.marketValue) }} · Preis&nbsp;{{ money(m.price) }}
                    </div>
                    <div class="meta">
                      {{ m.ownerManagerName ?? 'Kickbase' }}
                      @if (m.expiresAt) {
                        · bis {{ kickoff(m.expiresAt) }}
                      }
                    </div>
                  </ion-toggle>
                </ion-item>
                @if (isBought(m)) {
                  <div class="editor">
                    <ion-input
                      label="Gebot in €"
                      labelPlacement="stacked"
                      type="number"
                      inputmode="numeric"
                      min="1"
                      step="1000"
                      [value]="plan().purchases.get(m.playerId)"
                      (ionInput)="setBid(m, $event.detail.value)"
                    ></ion-input>
                  </div>
                }
              }
            </ion-list>
          }
        }

        <div class="section-title">Bonus &amp; Prämien</div>
        <ion-list>
          @if (d.loginBonusDays > 0) {
            <ion-item>
              <ion-select
                label="Login-Bonus"
                interface="popover"
                [value]="plan().loginBonusDays"
                (ionChange)="setLoginBonusDays($event.detail.value)"
              >
                @for (days of loginBonusOptions(); track days) {
                  <ion-select-option [value]="days">
                    {{
                      days === 0
                        ? 'keiner'
                        : days + (days === 1 ? ' Tag' : ' Tage') + ' · +' + money(days * d.loginBonusPerDay)
                    }}
                  </ion-select-option>
                }
              </ion-select>
            </ion-item>
          }
          <ion-item>
            <ion-input
              label="Erfolgsprämie in €"
              labelPlacement="stacked"
              type="number"
              inputmode="numeric"
              min="0"
              step="100000"
              [value]="plan().successBonus || null"
              (ionInput)="setSuccessBonus($event.detail.value)"
            ></ion-input>
          </ion-item>
        </ion-list>

        <div class="section-title">Rechnung</div>
        <div class="ledger">
          <div>
            <span>Kontostand jetzt</span><span class="num">{{ euros(r.balanceNow) }}</span>
          </div>
          <div>
            <span>+ Verkäufe ({{ r.soldCount }})</span><span class="num">{{ euros(r.salesTotal) }}</span>
          </div>
          <div>
            <span>− Käufe ({{ r.purchasedCount }})</span><span class="num">{{ euros(r.purchasesTotal) }}</span>
          </div>
          @if (r.loginBonusTotal > 0) {
            <div>
              <span>+ Login-Bonus</span><span class="num">{{ euros(r.loginBonusTotal) }}</span>
            </div>
          }
          @if (r.successBonus !== 0) {
            <div>
              <span>+ Erfolgsprämie</span><span class="num">{{ euros(r.successBonus) }}</span>
            </div>
          }
          <div class="total">
            <span>Neuer Kontostand</span>
            <span class="num" [class]="r.balanceAfter < 0 ? 'trend-down' : 'trend-up'">{{
              euros(r.balanceAfter)
            }}</span>
          </div>
          @if (r.soldCount > 0 && r.salesProfit !== 0) {
            <div class="muted">
              <span>Gewinn/Verlust der Verkäufe</span
              ><span class="num" [class]="trend(r.salesProfit)">{{ signed(r.salesProfit) }}</span>
            </div>
          }
          <div class="muted">
            <span
              >MW-Prognose bis Anpfiff ({{ d.updatesUntilKickoff }}
              {{ d.updatesUntilKickoff === 1 ? 'Update' : 'Updates' }})</span
            >
            <span class="num" [class]="trend(r.predictedUntilKickoffAfter)">{{
              signed(r.predictedUntilKickoffAfter)
            }}</span>
          </div>
        </div>

        <div class="actions">
          <ion-button fill="outline" color="medium" [disabled]="!changed()" (click)="reset()">Zurücksetzen</ion-button>
        </div>
      }
    } @else {
      <div class="state">Noch keine Kontostand-Daten für diese Liga. Der Kontostand-Wächter läuft stündlich.</div>
    }
  `,
  styles: `
    :host {
      display: block;
    }
    .banner {
      display: block;
      margin: 10px 16px 0;
      padding: 8px 12px;
      border-radius: 10px;
      background: rgba(var(--ion-color-warning-rgb), 0.12);
      color: var(--ion-color-warning);
      font-size: 13px;
      font-weight: 600;
      text-align: center;
    }
    .summary,
    .ledger {
      border: 1px solid rgba(255, 255, 255, 0.06);
      border-radius: 14px;
      background: var(--ion-card-background);
    }
    .summary {
      position: sticky;
      top: 0;
      z-index: 2;
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 10px 12px;
      margin: 8px 12px 4px;
      padding: 12px;
      box-shadow: 0 4px 12px rgba(0, 0, 0, 0.35);
    }
    .label {
      color: var(--ion-color-medium);
      font-size: 11px;
      text-transform: uppercase;
      letter-spacing: 0.05em;
    }
    .value {
      margin-top: 2px;
      font-size: 17px;
      font-weight: 700;
    }
    .sub {
      color: var(--ion-color-medium);
      font-size: 12px;
    }
    .verdict {
      display: grid;
      gap: 4px;
      margin: 8px 12px 0;
      padding: 10px 12px;
      border-radius: 10px;
      background: rgba(var(--ion-color-success-rgb), 0.12);
      color: var(--ion-color-success);
      font-size: 13px;
      font-weight: 600;
    }
    .verdict.bad {
      background: rgba(var(--ion-color-danger-rgb), 0.12);
      color: var(--ion-color-danger);
    }
    .positions {
      display: flex;
      flex-wrap: wrap;
      gap: 6px;
      margin: 10px 16px 0;
    }
    .positions .pill {
      font-size: 12px;
    }
    .positions .pill.gap {
      background: rgba(var(--ion-color-danger-rgb), 0.18);
      color: var(--ion-color-danger);
    }
    .min {
      opacity: 0.7;
      font-weight: 500;
    }
    .hint {
      display: block;
      margin: 0 16px 6px;
      font-size: 13px;
    }
    h3 {
      font-weight: 600 !important;
    }
    ion-item.selected {
      --background: rgba(var(--ion-color-primary-rgb), 0.1);
    }
    ion-toggle {
      --track-background-checked: var(--ion-color-primary);
    }
    .name {
      font-weight: 600;
      white-space: normal;
    }
    .name .pill {
      margin-left: 4px;
      min-width: 0;
      font-size: 10px;
    }
    .mini {
      min-width: 0;
      margin-right: 2px;
      padding: 0 5px;
      font-size: 10px;
      line-height: 15px;
      vertical-align: 1px;
    }
    .faces {
      display: flex;
      margin-bottom: 4px;
    }
    .faces app-player-avatar {
      border-radius: 50%;
      box-shadow: 0 0 0 2px var(--ion-item-background);
    }
    .faces app-player-avatar + app-player-avatar {
      margin-left: -7px;
    }
    .meta {
      color: var(--ion-color-medium);
      font-size: 12px;
      white-space: normal;
    }
    .editor {
      padding: 4px 16px 8px;
      background: rgba(var(--ion-color-primary-rgb), 0.06);
      border-bottom: 1px solid var(--ion-border-color);
    }
    .chips {
      display: flex;
      flex-wrap: wrap;
      gap: 2px;
    }
    ion-chip {
      font-size: 13px;
    }
    .editor-foot {
      display: flex;
      align-items: center;
      justify-content: space-between;
      font-size: 13px;
    }
    .muted {
      color: var(--ion-color-medium);
    }
    .ledger {
      display: grid;
      gap: 6px;
      margin: 0 12px;
      padding: 12px;
      font-size: 14px;
    }
    .ledger > div {
      display: flex;
      justify-content: space-between;
      gap: 8px;
    }
    .ledger .total {
      padding-top: 6px;
      border-top: 1px solid var(--ion-border-color);
      font-weight: 700;
    }
    .ledger .muted {
      font-size: 12px;
    }
    .actions {
      display: flex;
      justify-content: center;
      padding: 12px;
    }
  `,
  imports: [
    IonButton,
    IonChip,
    IonInput,
    IonItem,
    IonLabel,
    IonList,
    IonNote,
    IonSelect,
    IonSelectOption,
    IonSpinner,
    IonToggle,
    RouterLink,
    PlayerAvatarComponent,
  ],
})
export class SellSimulatorComponent {
  private readonly simulator = inject(SimulatorService);
  private readonly leagues = inject(LeagueService);
  protected readonly links = detailLinks();

  protected readonly resource = leagueResource(
    (leagueId) => this.simulator.load(leagueId),
    'Simulator konnte nicht geladen werden.',
  );

  protected readonly plan = signal<SimulationPlan>(EMPTY_PLAN);
  protected readonly marketOpen = signal(false);
  /** Für welche Daten der Plan zuletzt neu angelegt wurde (Liga). */
  private planLeague: string | null = null;

  protected readonly data = computed(() => this.resource.value()?.data ?? null);
  /** Kaderspieler nach Id, für die Bilder im Verkaufsvorschlag. */
  protected readonly squadById = computed(() => new Map((this.data()?.squad ?? []).map((p) => [p.playerId, p])));
  protected readonly expectedPoints = computed(
    () => new Map((this.resource.value()?.plan?.candidates ?? []).map((c) => [c.playerId, weightedPoints(c)])),
  );
  protected readonly result = computed(() => {
    const data = this.data();
    return data ? simulate(data, this.plan(), this.resource.value()?.plan?.candidates ?? null) : null;
  });
  protected readonly combinations = computed(() => {
    const data = this.data();
    return data ? usableCombinations(this.resource.value()?.plan ?? null, data) : [];
  });
  protected readonly loginBonusOptions = computed(() => [...Array((this.data()?.loginBonusDays ?? 0) + 1).keys()]);
  protected readonly changed = computed(() => {
    const data = this.data();
    if (!data) {
      return false;
    }
    const start = initialPlan(data);
    const plan = this.plan();
    return (
      plan.sales.size > 0 ||
      plan.loginBonusDays > 0 ||
      plan.successBonus !== 0 ||
      plan.purchases.size !== start.purchases.size ||
      [...plan.purchases].some(([id, bid]) => start.purchases.get(id) !== bid)
    );
  });

  protected readonly labels = POSITION_LABELS;
  protected readonly money = money;
  protected readonly signed = signedMoney;
  protected readonly trend = trendClass;
  protected readonly euros = euros;

  constructor() {
    // Neue Liga → neuer Plan. Beim Neuladen derselben Liga bleibt der Plan, damit nichts verloren geht.
    effect(() => {
      const data = this.data();
      const leagueId = this.leagues.selectedId();
      untracked(() => {
        if (data && leagueId !== this.planLeague) {
          this.planLeague = leagueId;
          this.plan.set(initialPlan(data));
        }
      });
    });
  }

  /** Für das Herunterziehen im Kader-Tab. */
  reload(): Promise<void> {
    return this.resource.reload();
  }

  protected isSold(player: SimulatorSquadPlayer): boolean {
    return this.plan().sales.has(player.playerId);
  }

  protected isBought(player: SimulatorMarketPlayer): boolean {
    return this.plan().purchases.has(player.playerId);
  }

  protected saleFor(player: SimulatorSquadPlayer): number {
    return this.plan().sales.get(player.playerId) ?? player.marketValue;
  }

  protected salePresets(player: SimulatorSquadPlayer): { label: string; value: number }[] {
    const presets = [
      { label: 'Marktwert', value: player.marketValue },
      { label: '+5 %', value: roundPrice(player.marketValue * 1.05) },
      { label: '+10 %', value: roundPrice(player.marketValue * 1.1) },
    ];
    return presets.filter((p, i) => presets.findIndex((q) => q.value === p.value) === i);
  }

  protected toggleSale(player: SimulatorSquadPlayer, checked: boolean): void {
    this.updateSales((sales) => {
      if (checked) {
        sales.set(player.playerId, sales.get(player.playerId) ?? player.marketValue);
      } else {
        sales.delete(player.playerId);
      }
    });
  }

  protected setSale(playerId: string, price: number): void {
    this.updateSales((sales) => sales.set(playerId, price));
  }

  protected setSalePrice(player: SimulatorSquadPlayer, value: string | null | undefined): void {
    const price = parseAmount(value);
    if (price !== null && price > 0) {
      this.setSale(player.playerId, price);
    }
  }

  protected applyCombination(combination: SellPlanCombination): void {
    const squad = new Map((this.data()?.squad ?? []).map((p) => [p.playerId, p.marketValue]));
    this.plan.update((plan) => ({
      ...plan,
      sales: new Map(combination.playerIds.map((id) => [id, squad.get(id) ?? 0])),
    }));
  }

  protected togglePurchase(player: SimulatorMarketPlayer, checked: boolean): void {
    this.updatePurchases((purchases) => {
      if (checked) {
        purchases.set(player.playerId, player.ownOfferPrice ?? Math.max(player.price, player.marketValue));
      } else {
        purchases.delete(player.playerId);
      }
    });
  }

  protected setBid(player: SimulatorMarketPlayer, value: string | null | undefined): void {
    const bid = parseAmount(value);
    if (bid !== null && bid >= 0) {
      this.updatePurchases((purchases) => purchases.set(player.playerId, bid));
    }
  }

  protected setLoginBonusDays(days: number): void {
    this.plan.update((plan) => ({ ...plan, loginBonusDays: Number(days) || 0 }));
  }

  protected setSuccessBonus(value: string | null | undefined): void {
    const amount = parseAmount(value);
    this.plan.update((plan) => ({ ...plan, successBonus: amount !== null && amount > 0 ? amount : 0 }));
  }

  protected reset(): void {
    const data = this.data();
    if (data) {
      this.plan.set(initialPlan(data));
    }
  }

  protected kickoff(iso: string): string {
    return `${dateTime.format(new Date(iso))} Uhr`;
  }

  protected points(value: number): string {
    return value.toLocaleString('de-DE', { maximumFractionDigits: 1 });
  }

  private updateSales(change: (sales: Map<string, number>) => void): void {
    this.plan.update((plan) => {
      const sales = new Map(plan.sales);
      change(sales);
      return { ...plan, sales };
    });
  }

  private updatePurchases(change: (purchases: Map<string, number>) => void): void {
    this.plan.update((plan) => {
      const purchases = new Map(plan.purchases);
      change(purchases);
      return { ...plan, purchases };
    });
  }
}

function parseAmount(value: string | null | undefined): number | null {
  if (value === null || value === undefined || value.trim() === '') {
    return null;
  }
  const parsed = Math.round(Number(value));
  return Number.isFinite(parsed) ? parsed : null;
}
