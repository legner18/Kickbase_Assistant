import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import type { RefresherCustomEvent } from '@ionic/angular';
import {
  AlertController,
  IonBackButton,
  IonButton,
  IonButtons,
  IonContent,
  IonHeader,
  IonIcon,
  IonItem,
  IonLabel,
  IonList,
  IonModal,
  IonNote,
  IonRefresher,
  IonRefresherContent,
  IonSearchbar,
  IonSelect,
  IonSelectOption,
  IonSpinner,
  IonTitle,
  IonToolbar,
} from '@ionic/angular';
import { addIcons } from 'ionicons';
import { informationCircleOutline } from 'ionicons/icons';
import { firstValueFrom } from 'rxjs';

import type { BudgetChoice, DreamTeam, DreamTeamPlayer, SavedDreamTeam } from '../core/dreamteam';
import { DreamTeamService } from '../core/dreamteam';
import { POSITION_LABELS, money, signedMoney } from '../core/format';
import { LeagueService } from '../core/league.service';
import { POSITIONS, type Position, isPosition, parseFormation, shortName } from '../core/lineup';
import { detailLinks } from '../core/links';
import { actionError } from '../core/market-actions';

type Slots = Record<Position, (DreamTeamPlayer | null)[]>;

interface PitchSlot {
  index: number;
  player: DreamTeamPlayer | null;
}

/** Platz, für den gerade Ersatz gesucht wird. */
interface Picking {
  position: Position;
  index: number;
  current: DreamTeamPlayer | null;
}

const MIO = 1_000_000;
const DEFAULT_FORMATION = '4-4-2';
const FALLBACK_FORMATIONS = ['3-4-3', '3-5-2', '4-3-3', '4-4-2', '4-5-1', '5-3-2', '5-4-1'];
const FIXED_BUDGETS = [50, 100, 150];
const GROUP_NAMES: Record<Position, string> = { 1: 'Torwart', 2: 'Abwehr', 3: 'Mittelfeld', 4: 'Sturm' };

/**
 * Markt → "Dreamteam": der Server schlägt die Elf mit den meisten erwarteten Punkten aus der
 * ganzen Bundesliga vor, wahlweise innerhalb eines Budgets. Jeder Platz lässt sich tauschen, die
 * Summen rechnen sofort mit. Reine Planung – bei Kickbase ändert sich dadurch nichts.
 */
@Component({
  selector: 'app-dreamteam',
  template: `
    <ion-header>
      <ion-toolbar>
        <ion-buttons slot="start">
          <ion-back-button defaultHref="/tabs/markt" text=""></ion-back-button>
        </ion-buttons>
        <ion-title>Dreamteam</ion-title>
      </ion-toolbar>
    </ion-header>
    <ion-content>
      <ion-refresher slot="fixed" (ionRefresh)="refresh($event)">
        <ion-refresher-content></ion-refresher-content>
      </ion-refresher>

      <div class="controls">
        <div class="formation">
          <div class="label">Formation</div>
          <ion-select
            interface="popover"
            aria-label="Formation"
            [value]="formation()"
            [disabled]="loading()"
            (ionChange)="changeFormation($event.detail.value)"
          >
            @for (f of formations(); track f) {
              <ion-select-option [value]="f">{{ f }}</ion-select-option>
            }
          </ion-select>
        </div>
        <div class="budget">
          <div class="label">Budget</div>
          <div class="chips">
            <button
              type="button"
              class="chip"
              [class.active]="choice().kind === 'none'"
              (click)="choose({ kind: 'none' })"
            >
              Ohne Grenze
            </button>
            @if (ownBudget(); as own) {
              <button
                type="button"
                class="chip"
                [class.active]="choice().kind === 'own'"
                (click)="choose({ kind: 'own' })"
              >
                Mein Wert · {{ money(own) }}
              </button>
            }
            @for (value of fixedBudgets; track value) {
              <button
                type="button"
                class="chip"
                [class.active]="isFixed(value * mio)"
                (click)="choose({ kind: 'fixed', value: value * mio })"
              >
                {{ value }} Mio.
              </button>
            }
            <button type="button" class="chip" [class.active]="isCustom()" (click)="askBudget()">
              {{ isCustom() ? money(budget()) : 'Eigenes …' }}
            </button>
          </div>
        </div>
      </div>

      @if (loading() && !team()) {
        <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
      } @else if (error() && !team()) {
        <div class="state">
          {{ error() }}
          <div><ion-button fill="clear" (click)="reload()">Erneut laden</ion-button></div>
        </div>
      } @else if (team(); as t) {
        <div class="summary">
          <div>
            <div class="label">Marktwert</div>
            <div class="value num" [class.trend-down]="overBudget()">{{ money(totalValue()) }}</div>
            @if (budget() !== null) {
              <div class="small num" [class.trend-down]="overBudget()">
                {{ overBudget() ? 'über Budget' : 'Rest' }} {{ money(abs(budgetLeft())) }}
              </div>
            } @else {
              <div class="small">ohne Grenze</div>
            }
          </div>
          <div>
            <div class="label">Erw. Punkte</div>
            <div class="value num">{{ round(totalPoints()) }}</div>
            @if (dirty() && t.players.length > 0) {
              <div class="small num" [class]="pointsDelta() >= 0 ? 'trend-up' : 'trend-down'">
                {{ signedPoints(pointsDelta()) }} zum Vorschlag
              </div>
            } @else {
              <div class="small">je Spieltag</div>
            }
          </div>
          <div>
            <div class="label">Spieler</div>
            <div class="value num">{{ filled() }}/11</div>
            <div class="small num">{{ ownedCount() }} im Kader</div>
          </div>
        </div>

        @if (loading()) {
          <ion-note class="hint">Wird neu berechnet …</ion-note>
        } @else if (error()) {
          <ion-note class="hint" color="warning">{{ error() }}</ion-note>
        }
        @if (t.message) {
          <ion-note class="hint" color="warning">
            {{ t.message }} Plätze lassen sich trotzdem von Hand besetzen.
          </ion-note>
        }

        <div class="pitch">
          <div class="mark outline"></div>
          <div class="mark half"></div>
          <div class="mark circle"></div>
          <div class="mark box top"></div>
          <div class="mark box bottom"></div>

          @for (row of rows(); track row.position) {
            <div class="row">
              @for (slot of row.slots; track slot.index) {
                <button
                  type="button"
                  class="slot"
                  [class.empty]="!slot.player"
                  [class.mine]="slot.player?.ownedByMe"
                  [attr.aria-label]="slotLabel(row.position, slot)"
                  (click)="openPicker(row.position, slot)"
                >
                  @if (slot.player; as p) {
                    <span class="token num">
                      {{ round(p.expectedPoints) }}
                      @if (p.status !== 0) {
                        <span class="marker" [class.injured]="p.status === 2">{{ p.status === 2 ? '+' : '!' }}</span>
                      }
                      @if (p.ownedByMe) {
                        <span class="owned" title="Mein Kader">✓</span>
                      }
                    </span>
                    <span class="name">{{ short(p.name) }}</span>
                    <span class="team num">{{ money(p.marketValue) }}</span>
                  } @else {
                    <span class="token">+</span>
                    <span class="name">{{ labels[row.position] }}</span>
                  }
                </button>
              }
            </div>
          }
        </div>
        <div class="legend">
          Zahl im Kreis: erwartete Punkte · <span class="owned-dot">✓</span> mein Kader · Platz antippen zum Tauschen
        </div>

        @if (dirty() && t.players.length > 0) {
          <div class="actions">
            <ion-button expand="block" fill="outline" (click)="restore()">Vorschlag wiederherstellen</ion-button>
          </div>
        }

        @if (lineupList().length > 0) {
          <div class="section-title">Elf</div>
          <ion-list>
            @for (p of lineupList(); track p.playerId) {
              <ion-item
                [routerLink]="links.player(p.playerId)"
                [queryParams]="{ name: p.name }"
                detail="false"
                [class.me]="p.ownedByMe"
              >
                <span slot="start" class="pill">{{ labels[p.position] ?? '–' }}</span>
                <ion-label>
                  <h3>{{ p.name }}</h3>
                  <p>
                    {{ p.teamName ?? '–' }}
                    @if (p.ownedByMe) {
                      · <span class="mine-text">mein Kader</span>
                    } @else if (p.ownerName) {
                      · bei {{ p.ownerName }}
                    }
                    @if (p.status !== 0) {
                      · <span class="trend-down">{{ statusLabel(p.status) }}</span>
                    }
                  </p>
                </ion-label>
                <div slot="end" class="end">
                  <div class="num strong">{{ money(p.marketValue) }}</div>
                  <div class="num small">≈ {{ round(p.expectedPoints) }} Pkt.</div>
                </div>
              </ion-item>
            }
          </ion-list>
        }
        <p class="footnote">
          Erwartete Punkte wie beim Aufstellungs-Vorschlag: Ø der letzten 5 Einsätze (sonst Saison-Ø) mal
          Startwahrscheinlichkeit laut LigaInsider. Verletzte schlägt der Server nicht vor. Nichts davon wird bei
          Kickbase gespeichert.
        </p>
      }

      <ion-modal [isOpen]="!!picking()" (didDismiss)="closePicker()">
        <ng-template>
          <ion-header>
            <ion-toolbar>
              <ion-title>{{ pickerTitle() }}</ion-title>
              <ion-buttons slot="end">
                <ion-button (click)="closePicker()">Schließen</ion-button>
              </ion-buttons>
            </ion-toolbar>
            <ion-toolbar>
              <ion-searchbar
                placeholder="Name oder Verein"
                [debounce]="150"
                [value]="query()"
                (ionInput)="query.set($event.detail.value ?? '')"
              ></ion-searchbar>
            </ion-toolbar>
          </ion-header>
          <ion-content>
            @if (picking()?.current; as current) {
              <div class="current">
                <div>
                  <div class="label">Jetzt</div>
                  <div class="strong">{{ current.name }}</div>
                  <div class="small num">
                    {{ money(current.marketValue) }} · ≈ {{ round(current.expectedPoints) }} Pkt.
                  </div>
                </div>
                <div class="current-actions">
                  <ion-button size="small" fill="clear" (click)="openDetails(current)">Details</ion-button>
                  <ion-button size="small" fill="clear" color="danger" (click)="put(null)">Leeren</ion-button>
                </div>
              </div>
            }
            @if (candidatesLoading()) {
              <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
            } @else if (candidatesError()) {
              <div class="state">{{ candidatesError() }}</div>
            } @else if (filteredCandidates().length === 0) {
              <div class="state">Keine Spieler gefunden.</div>
            } @else {
              <ion-list>
                @for (c of filteredCandidates(); track c.playerId) {
                  <ion-item button detail="false" [disabled]="inTeam(c)" [class.me]="c.ownedByMe" (click)="put(c)">
                    <ion-label>
                      <h3>{{ c.name }}</h3>
                      <p>
                        {{ c.teamName ?? '–' }}
                        @if (inTeam(c)) {
                          · im Team
                        } @else if (c.ownedByMe) {
                          · <span class="mine-text">mein Kader</span>
                        } @else if (c.ownerName) {
                          · bei {{ c.ownerName }}
                        }
                        @if (c.status !== 0) {
                          · <span class="trend-down">{{ statusLabel(c.status) }}</span>
                        }
                      </p>
                      @if (!inTeam(c)) {
                        <p class="delta num">
                          <span [class]="pointsClass(c)">{{ signedPoints(swapPoints(c)) }} Pkt.</span>
                          · <span [class]="swapFits(c) ? '' : 'trend-down'">{{ swapText(c) }}</span>
                        </p>
                      }
                    </ion-label>
                    <div slot="end" class="end">
                      <div class="num strong">{{ money(c.marketValue) }}</div>
                      <div class="num small">≈ {{ round(c.expectedPoints) }} Pkt.</div>
                    </div>
                    <ion-button
                      slot="end"
                      fill="clear"
                      size="small"
                      class="info"
                      aria-label="Spielerdetails"
                      (click)="$event.stopPropagation(); openDetails(c)"
                    >
                      <ion-icon slot="icon-only" name="information-circle-outline"></ion-icon>
                    </ion-button>
                  </ion-item>
                }
              </ion-list>
            }
          </ion-content>
        </ng-template>
      </ion-modal>
    </ion-content>
  `,
  styles: `
    .controls {
      display: grid;
      grid-template-columns: auto 1fr;
      gap: 10px;
      margin: 12px 12px 4px;
      padding: 10px 12px;
      border-radius: 12px;
      background: var(--ion-card-background);
    }
    .formation ion-select {
      min-height: 0;
      --padding-top: 2px;
      --padding-bottom: 0;
      --padding-start: 0;
      font-size: 16px;
      font-weight: 700;
    }
    .budget {
      min-width: 0;
    }
    .chips {
      display: flex;
      gap: 6px;
      margin-top: 4px;
      overflow-x: auto;
      scrollbar-width: none;
    }
    .chips::-webkit-scrollbar {
      display: none;
    }
    .chip {
      flex: none;
      padding: 5px 10px;
      border: 1px solid var(--ion-border-color);
      border-radius: 999px;
      background: rgba(255, 255, 255, 0.05);
      color: var(--ion-text-color);
      font: inherit;
      font-size: 13px;
      white-space: nowrap;
      cursor: pointer;
    }
    .chip.active {
      border-color: var(--ion-color-primary);
      background: rgba(var(--ion-color-primary-rgb), 0.2);
      color: var(--ion-color-primary-tint);
      font-weight: 600;
    }
    .summary {
      display: grid;
      grid-template-columns: repeat(3, 1fr);
      gap: 8px;
      margin: 8px 12px 4px;
      padding: 10px 12px;
      border-radius: 12px;
      background: var(--ion-card-background);
    }
    .label {
      color: var(--ion-color-medium);
      font-size: 11px;
      letter-spacing: 0.05em;
      text-transform: uppercase;
    }
    .value {
      margin-top: 2px;
      font-size: 16px;
      font-weight: 700;
    }
    .small {
      color: var(--ion-color-medium);
      font-size: 12px;
    }
    .small.trend-down,
    .small.trend-up {
      color: inherit;
    }
    .small.trend-down {
      color: var(--ion-color-danger);
    }
    .small.trend-up {
      color: var(--ion-color-success);
    }
    .strong {
      font-weight: 700;
    }
    .hint {
      display: block;
      padding: 6px 16px 0;
      font-size: 13px;
    }

    .pitch {
      position: relative;
      display: flex;
      flex-direction: column;
      justify-content: space-between;
      gap: 14px;
      min-height: 440px;
      margin: 10px 12px 4px;
      padding: 22px 2px;
      overflow: hidden;
      border-radius: 12px;
      background: repeating-linear-gradient(180deg, #2e7d3a 0, #2e7d3a 44px, #29723a 44px, #29723a 88px);
    }
    .mark {
      position: absolute;
      border: 2px solid rgba(255, 255, 255, 0.35);
      pointer-events: none;
    }
    .outline {
      inset: 8px;
      border-radius: 4px;
    }
    .half {
      top: 50%;
      left: 8px;
      right: 8px;
      height: 0;
      border-width: 2px 0 0;
    }
    .circle {
      top: 50%;
      left: 50%;
      width: 76px;
      height: 76px;
      border-radius: 50%;
      transform: translate(-50%, -50%);
    }
    .box {
      left: 26%;
      right: 26%;
      height: 11%;
    }
    .box.top {
      top: 8px;
      border-top: 0;
    }
    .box.bottom {
      bottom: 8px;
      border-bottom: 0;
    }
    .row {
      position: relative;
      z-index: 1;
      display: flex;
      justify-content: space-evenly;
    }
    .slot {
      display: flex;
      flex-direction: column;
      align-items: center;
      width: 19%;
      max-width: 78px;
      padding: 0;
      border: 0;
      background: none;
      color: #fff;
      font: inherit;
      cursor: pointer;
    }
    .token {
      position: relative;
      display: flex;
      align-items: center;
      justify-content: center;
      width: 40px;
      height: 40px;
      border: 2px solid var(--ion-color-primary);
      border-radius: 50%;
      background: rgba(15, 17, 21, 0.88);
      font-size: 14px;
      font-weight: 700;
    }
    .slot.mine .token {
      border-color: var(--ion-color-success);
    }
    .slot.empty .token {
      border: 2px dashed rgba(255, 255, 255, 0.75);
      background: rgba(255, 255, 255, 0.12);
      font-size: 22px;
      font-weight: 400;
    }
    .marker,
    .owned {
      position: absolute;
      display: flex;
      align-items: center;
      justify-content: center;
      width: 16px;
      height: 16px;
      border-radius: 50%;
      font-size: 11px;
      font-weight: 800;
      line-height: 1;
    }
    .marker {
      top: -4px;
      right: -6px;
      background: #f59e0b;
      color: #111;
    }
    .marker.injured {
      background: var(--ion-color-danger);
      color: #fff;
    }
    .owned {
      top: -4px;
      left: -6px;
      background: var(--ion-color-success);
      color: #fff;
    }
    .name,
    .team {
      max-width: 100%;
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: nowrap;
      text-shadow: 0 1px 2px rgba(0, 0, 0, 0.7);
    }
    .name {
      margin-top: 3px;
      font-size: 11px;
      font-weight: 700;
    }
    .team {
      font-size: 9.5px;
      opacity: 0.85;
    }
    .legend {
      padding: 4px 16px 0;
      color: var(--ion-color-medium);
      font-size: 11.5px;
    }
    .owned-dot {
      color: var(--ion-color-success);
      font-weight: 800;
    }
    .actions {
      padding: 8px 12px 0;
    }
    h3 {
      font-weight: 600 !important;
    }
    .end {
      text-align: right;
    }
    .end .small {
      font-size: 12px;
    }
    .mine-text {
      color: var(--ion-color-success);
    }
    .footnote {
      margin: 12px 16px 0;
      color: var(--ion-color-medium);
      font-size: 12px;
      line-height: 1.4;
    }
    .current {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 8px;
      margin: 10px 12px 4px;
      padding: 10px 12px;
      border-radius: 12px;
      background: var(--ion-card-background);
    }
    .current-actions {
      display: flex;
      flex: none;
    }
    .delta {
      font-size: 12px !important;
    }
    .info {
      margin: 0 -8px 0 0;
    }
  `,
  imports: [
    RouterLink,
    IonHeader,
    IonToolbar,
    IonButtons,
    IonBackButton,
    IonTitle,
    IonContent,
    IonRefresher,
    IonRefresherContent,
    IonSelect,
    IonSelectOption,
    IonSpinner,
    IonNote,
    IonButton,
    IonList,
    IonItem,
    IonLabel,
    IonIcon,
    IonModal,
    IonSearchbar,
  ],
})
export class DreamTeamPage {
  private readonly service = inject(DreamTeamService);
  private readonly leagues = inject(LeagueService);
  private readonly alerts = inject(AlertController);
  private readonly router = inject(Router);
  protected readonly links = detailLinks();

  protected readonly formation = signal(DEFAULT_FORMATION);
  protected readonly choice = signal<BudgetChoice>({ kind: 'none' });
  /** Letzte Antwort des Servers = der Vorschlag. */
  protected readonly team = signal<DreamTeam | null>(null);
  /** Aktuelle, evtl. von Hand geänderte Elf. */
  private readonly slots = signal<Slots>(emptySlots(DEFAULT_FORMATION));
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  private request = 0;

  protected readonly picking = signal<Picking | null>(null);
  protected readonly query = signal('');
  private readonly candidates = signal<DreamTeamPlayer[] | null>(null);
  protected readonly candidatesLoading = signal(false);
  protected readonly candidatesError = signal<string | null>(null);
  private readonly candidateCache = new Map<string, DreamTeamPlayer[]>();

  protected readonly formations = computed(() => this.team()?.formations ?? FALLBACK_FORMATIONS);
  protected readonly ownBudget = computed(() => this.team()?.ownBudget ?? null);

  protected readonly budget = computed<number | null>(() => {
    const choice = this.choice();
    switch (choice.kind) {
      case 'own':
        return this.ownBudget();
      case 'fixed':
        return choice.value;
      default:
        return null;
    }
  });

  protected readonly rows = computed(() => {
    const slots = this.slots();
    return ([4, 3, 2, 1] as Position[]).map((position) => ({
      position,
      slots: slots[position].map((player, index): PitchSlot => ({ index, player })),
    }));
  });

  protected readonly lineupList = computed(() => {
    const slots = this.slots();
    return POSITIONS.flatMap((position) => slots[position].filter((p): p is DreamTeamPlayer => p !== null));
  });

  protected readonly totalValue = computed(() => this.lineupList().reduce((sum, p) => sum + p.marketValue, 0));
  protected readonly totalPoints = computed(() => this.lineupList().reduce((sum, p) => sum + p.expectedPoints, 0));
  protected readonly filled = computed(() => this.lineupList().length);
  protected readonly ownedCount = computed(() => this.lineupList().filter((p) => p.ownedByMe).length);
  protected readonly budgetLeft = computed(() => (this.budget() ?? 0) - this.totalValue());
  protected readonly overBudget = computed(() => this.budget() !== null && this.budgetLeft() < 0);
  protected readonly pointsDelta = computed(() => this.totalPoints() - (this.team()?.totalExpectedPoints ?? 0));

  protected readonly dirty = computed(() => {
    const suggested = (this.team()?.players ?? []).map((p) => p.playerId).sort();
    const current = this.lineupList()
      .map((p) => p.playerId)
      .sort();
    return suggested.length !== current.length || suggested.some((id, i) => id !== current[i]);
  });

  private readonly teamIds = computed(() => new Set(this.lineupList().map((p) => p.playerId)));

  protected readonly filteredCandidates = computed(() => {
    const query = this.query().trim().toLowerCase();
    return (this.candidates() ?? []).filter(
      (c) => !query || c.name.toLowerCase().includes(query) || (c.teamName ?? '').toLowerCase().includes(query),
    );
  });

  protected readonly pickerTitle = computed(() => {
    const picking = this.picking();
    if (!picking) {
      return '';
    }
    return picking.current
      ? `${shortName(picking.current.name)} ersetzen`
      : `${GROUP_NAMES[picking.position]} besetzen`;
  });

  protected readonly labels = POSITION_LABELS;
  protected readonly fixedBudgets = FIXED_BUDGETS;
  protected readonly mio = MIO;
  protected readonly money = money;
  protected readonly short = shortName;
  protected readonly round = Math.round;
  protected readonly abs = Math.abs;

  constructor() {
    addIcons({ informationCircleOutline });

    // Beim Öffnen und bei jedem Ligawechsel: gemerkten Stand der Liga zeigen, sonst neu rechnen.
    effect(() => {
      const leagueId = this.leagues.selectedId();
      untracked(() => {
        this.candidateCache.clear();
        this.closePicker();
        const saved = leagueId ? this.service.recall(leagueId) : null;
        if (saved) {
          this.formation.set(saved.formation);
          this.choice.set(saved.choice);
          this.team.set(saved.team);
          this.slots.set(toSlots(saved.formation, saved.players));
          this.error.set(null);
          this.loading.set(false);
        } else {
          this.team.set(null);
          void this.load(leagueId);
        }
      });
    });
  }

  protected reload(): Promise<void> {
    return this.load(this.leagues.selectedId());
  }

  protected async refresh(event: RefresherCustomEvent): Promise<void> {
    this.candidateCache.clear();
    await this.reload();
    await event.target.complete();
  }

  private async load(leagueId: string | null): Promise<void> {
    if (!leagueId) {
      return;
    }
    const current = ++this.request;
    const formation = this.formation();
    this.loading.set(true);
    try {
      const team = await firstValueFrom(this.service.getDreamTeam(leagueId, formation, this.budget()));
      if (current !== this.request) {
        return;
      }
      this.team.set(team);
      this.formation.set(team.formation);
      // "Mein Wert" ist erst nach der ersten Antwort bekannt; ohne Kontostand gibt es ihn nicht.
      if (this.choice().kind === 'own' && team.ownBudget === null) {
        this.choice.set({ kind: 'none' });
      }
      this.slots.set(toSlots(team.formation, team.players));
      this.error.set(null);
      this.remember();
    } catch (error) {
      if (current === this.request) {
        this.error.set(actionError(error, 'Dreamteam konnte nicht berechnet werden.'));
      }
    } finally {
      if (current === this.request) {
        this.loading.set(false);
      }
    }
  }

  protected changeFormation(formation: string): void {
    if (!formation || formation === this.formation()) {
      return;
    }
    this.formation.set(formation);
    void this.reload();
  }

  protected choose(choice: BudgetChoice): void {
    this.choice.set(choice);
    void this.reload();
  }

  protected isFixed(value: number): boolean {
    const choice = this.choice();
    return choice.kind === 'fixed' && choice.value === value;
  }

  protected isCustom(): boolean {
    const choice = this.choice();
    return choice.kind === 'fixed' && !FIXED_BUDGETS.some((value) => value * MIO === choice.value);
  }

  protected async askBudget(): Promise<void> {
    const current = this.budget();
    const alert = await this.alerts.create({
      header: 'Budget',
      message: 'Höchstens so viel Marktwert darf die Elf zusammen haben.',
      inputs: [
        {
          name: 'millions',
          type: 'number',
          placeholder: 'in Mio. €, z. B. 120',
          value: current !== null ? String(Math.round((current / MIO) * 10) / 10) : '',
          attributes: { min: 1, step: 0.1, inputmode: 'decimal' },
        },
      ],
      buttons: [
        { text: 'Abbrechen', role: 'cancel' },
        { text: 'Übernehmen', role: 'confirm' },
      ],
    });
    await alert.present();
    const { role, data } = await alert.onDidDismiss<{ values: { millions?: string } }>();
    if (role !== 'confirm') {
      return;
    }
    const millions = Number(String(data?.values?.millions ?? '').replace(',', '.'));
    if (!Number.isFinite(millions) || millions <= 0) {
      return;
    }
    this.choose({ kind: 'fixed', value: Math.round(millions * MIO) });
  }

  protected restore(): void {
    const team = this.team();
    if (team) {
      this.slots.set(toSlots(team.formation, team.players));
      this.remember();
    }
  }

  protected async openPicker(position: Position, slot: PitchSlot): Promise<void> {
    const leagueId = this.leagues.selectedId();
    if (!leagueId) {
      return;
    }
    this.query.set('');
    this.picking.set({ position, index: slot.index, current: slot.player });
    const key = `${leagueId}:${position}`;
    const cached = this.candidateCache.get(key);
    if (cached) {
      this.candidates.set(cached);
      this.candidatesError.set(null);
      return;
    }
    this.candidates.set(null);
    this.candidatesLoading.set(true);
    this.candidatesError.set(null);
    try {
      const list = await firstValueFrom(this.service.getCandidates(leagueId, position));
      this.candidateCache.set(key, list);
      if (this.picking()?.position === position) {
        this.candidates.set(list);
      }
    } catch (error) {
      this.candidatesError.set(actionError(error, 'Spieler konnten nicht geladen werden.'));
    } finally {
      this.candidatesLoading.set(false);
    }
  }

  protected closePicker(): void {
    if (this.picking()) {
      this.picking.set(null);
    }
  }

  protected put(player: DreamTeamPlayer | null): void {
    const picking = this.picking();
    if (!picking || (player && this.inTeam(player))) {
      return;
    }
    this.slots.update((slots) => {
      const next = { ...slots, [picking.position]: [...slots[picking.position]] } as Slots;
      next[picking.position][picking.index] = player;
      return next;
    });
    this.remember();
    this.closePicker();
  }

  protected openDetails(player: DreamTeamPlayer): void {
    this.closePicker();
    void this.router.navigate(this.links.player(player.playerId), { queryParams: { name: player.name } });
  }

  protected inTeam(player: DreamTeamPlayer): boolean {
    return this.teamIds().has(player.playerId);
  }

  protected swapPoints(player: DreamTeamPlayer): number {
    return player.expectedPoints - (this.picking()?.current?.expectedPoints ?? 0);
  }

  protected swapCost(player: DreamTeamPlayer): number {
    return player.marketValue - (this.picking()?.current?.marketValue ?? 0);
  }

  protected swapFits(player: DreamTeamPlayer): boolean {
    const budget = this.budget();
    return budget === null || this.totalValue() + this.swapCost(player) <= budget;
  }

  protected swapText(player: DreamTeamPlayer): string {
    const budget = this.budget();
    const cost = signedMoney(this.swapCost(player));
    if (budget === null) {
      return `${cost} MW`;
    }
    const left = budget - this.totalValue() - this.swapCost(player);
    return left >= 0 ? `${cost} · Rest ${money(left)}` : `${cost} · ${money(-left)} über Budget`;
  }

  protected pointsClass(player: DreamTeamPlayer): string {
    const delta = this.swapPoints(player);
    return delta > 0.05 ? 'trend-up' : delta < -0.05 ? 'trend-down' : 'trend-flat';
  }

  protected signedPoints(value: number): string {
    const rounded = Math.round(value);
    return rounded > 0 ? `+${rounded}` : rounded < 0 ? `−${-rounded}` : '±0';
  }

  protected statusLabel(status: number): string {
    return status === 2 ? 'Verletzt' : 'Angeschlagen?';
  }

  protected slotLabel(position: Position, slot: PitchSlot): string {
    return slot.player
      ? `${GROUP_NAMES[position]}: ${slot.player.name}, ${money(slot.player.marketValue)}`
      : `${GROUP_NAMES[position]}: leerer Platz`;
  }

  /** Stand der Liga im Dienst merken, damit er Detailseiten und Tabwechsel übersteht. */
  private remember(): void {
    const leagueId = this.leagues.selectedId();
    const team = this.team();
    if (!leagueId || !team) {
      return;
    }
    const state: SavedDreamTeam = {
      formation: this.formation(),
      choice: this.choice(),
      team,
      players: this.lineupList(),
    };
    this.service.remember(leagueId, state);
  }
}

function emptySlots(formation: string): Slots {
  const counts = parseFormation(formation) ?? parseFormation(DEFAULT_FORMATION)!;
  return {
    1: Array<DreamTeamPlayer | null>(counts[1]).fill(null),
    2: Array<DreamTeamPlayer | null>(counts[2]).fill(null),
    3: Array<DreamTeamPlayer | null>(counts[3]).fill(null),
    4: Array<DreamTeamPlayer | null>(counts[4]).fill(null),
  };
}

/** Spieler der Reihe nach auf die Plätze ihrer Position verteilen; Überzählige fallen weg. */
function toSlots(formation: string, players: DreamTeamPlayer[]): Slots {
  const slots = emptySlots(formation);
  for (const player of players) {
    if (!isPosition(player.position)) {
      continue;
    }
    const row = slots[player.position];
    const free = row.indexOf(null);
    if (free >= 0) {
      row[free] = player;
    }
  }
  return slots;
}
