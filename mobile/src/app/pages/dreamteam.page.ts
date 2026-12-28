import { Component, OnDestroy, computed, effect, inject, signal, untracked } from '@angular/core';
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

import type {
  BudgetChoice,
  DreamTeam,
  DreamTeamPlan,
  DreamTeamPlayer,
  OwnSquadLineup,
  SavedDreamTeam,
} from '../core/dreamteam';
import { DreamTeamService, budgetChoiceOf, flattenSlots, unflattenSlots } from '../core/dreamteam';
import { POSITION_LABELS, groupWhileTyping, money, parseMoney, signedMoney } from '../core/format';
import { LeagueService } from '../core/league.service';
import { POSITIONS, STANDARD_FORMATIONS, type Position, isPosition, parseFormation, shortName } from '../core/lineup';
import { detailLinks } from '../core/links';
import { actionError } from '../core/market-actions';
import { onRefresh } from '../core/refresh.service';

import { PitchComponent, PitchTokenComponent } from './lineup-pitch.component';
import { PlayerAvatarComponent } from './player-avatar.component';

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

const DEFAULT_FORMATION = '4-4-2';
const FIXED_BUDGETS = [50_000_000, 100_000_000, 150_000_000];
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
        @if (saveText(); as text) {
          <div
            slot="end"
            class="save-state"
            [class.warn]="saveState() === 'offline' || saveState() === 'error'"
            [attr.title]="saveError()"
            role="status"
          >
            {{ text }}
          </div>
        }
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
            [disabled]="loading() || opening()"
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
              [disabled]="opening()"
              (click)="choose({ kind: 'none' })"
            >
              Ohne Grenze
            </button>
            @if (ownBudget(); as own) {
              <button
                type="button"
                class="chip"
                [class.active]="choice().kind === 'own'"
                [disabled]="opening()"
                (click)="choose({ kind: 'own' })"
              >
                Mein Wert · {{ money(own) }}
              </button>
            }
            @for (value of fixedBudgets; track value) {
              <button
                type="button"
                class="chip"
                [class.active]="isFixed(value)"
                [disabled]="opening()"
                (click)="choose({ kind: 'fixed', value })"
              >
                {{ money(value) }}
              </button>
            }
            <button type="button" class="chip" [class.active]="isCustom()" [disabled]="opening()" (click)="askBudget()">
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
          <div><ion-button fill="clear" (click)="reopen()">Erneut laden</ion-button></div>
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
        @if (planNote()) {
          <ion-note class="hint" color="warning">{{ planNote() }}</ion-note>
        }
        @if (saveState() === 'error' && saveError()) {
          <ion-note class="hint" color="warning">Plan nicht gespeichert: {{ saveError() }}</ion-note>
        }

        <app-pitch>
          @for (row of rows(); track row.position) {
            <div class="row">
              @for (slot of row.slots; track slot.index) {
                <button
                  type="button"
                  class="slot"
                  [attr.aria-label]="slotLabel(row.position, slot)"
                  (click)="openPicker(row.position, slot)"
                >
                  @if (slot.player; as p) {
                    <app-pitch-token
                      [playerId]="p.playerId"
                      [name]="p.name"
                      [position]="p.position"
                      [value]="round(p.expectedPoints)"
                      [label]="short(p.name)"
                      [sub]="money(p.marketValue)"
                      [status]="p.status"
                      [owned]="p.ownedByMe"
                    />
                  } @else {
                    <app-pitch-token [label]="labels[row.position]" />
                  }
                </button>
              }
            </div>
          }
        </app-pitch>
        <div class="legend">
          Zahl am Spieler: erwartete Punkte · <span class="owned-dot">✓</span> mein Kader · Platz antippen zum Tauschen
        </div>

        <div class="actions pair">
          <ion-button expand="block" [disabled]="loading() || opening()" (click)="useOwnSquad()">
            Mein Kader
          </ion-button>
          <ion-button
            expand="block"
            fill="outline"
            [disabled]="loading() || opening() || filled() === 0"
            (click)="clearAll()"
          >
            Alle leeren
          </ion-button>
        </div>
        <div class="legend">
          „Mein Kader“ setzt deine beste Elf für die gewählte Formation ein. Fehlt jemand, bleibt der Platz leer.
        </div>

        @if ((dirty() && t.players.length > 0) || hasPlan()) {
          <div class="actions">
            @if (dirty() && t.players.length > 0) {
              <ion-button expand="block" fill="outline" (click)="restore()">Vorschlag wiederherstellen</ion-button>
            }
            @if (hasPlan()) {
              <ion-button expand="block" fill="clear" size="small" color="medium" (click)="discard()">
                Plan verwerfen
              </ion-button>
            }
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
                <app-player-avatar
                  slot="start"
                  [playerId]="p.playerId"
                  [name]="p.name"
                  [position]="p.position"
                  [size]="40"
                />
                <ion-label>
                  <h3>{{ p.name }}</h3>
                  <p>
                    <span [class]="'pill mini pos-' + p.position">{{ labels[p.position] ?? '–' }}</span>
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
                  @if (p.forecast; as f) {
                    <div class="num small">{{ f.low }} bis {{ f.high }}</div>
                  }
                </div>
              </ion-item>
            }
          </ion-list>
        }
        <p class="footnote">
          Erwartete Punkte wie beim Aufstellungs-Vorschlag, mit Form, Gegner und Einsatzchance. Darunter steht der
          Bereich, in dem zwei von drei Spielen liegen, wenn er spielt; die Gründe findest du auf der Seite des
          Spielers. Verletzte schlägt der Server nicht vor. Deine Elf wird auf dem Server gespeichert und ist auf allen
          Geräten gleich – bei Kickbase ändert sich nichts.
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
                <app-player-avatar
                  [playerId]="current.playerId"
                  [name]="current.name"
                  [position]="current.position"
                  [size]="40"
                />
                <div class="now">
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
                    <app-player-avatar
                      slot="start"
                      [playerId]="c.playerId"
                      [name]="c.name"
                      [position]="c.position"
                      [size]="40"
                    />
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
    .save-state {
      max-width: 46vw;
      padding: 0 12px 0 4px;
      overflow: hidden;
      color: var(--ion-color-medium);
      font-size: 12px;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    .save-state.warn {
      color: var(--ion-color-warning);
    }
    .controls,
    .summary {
      display: grid;
      grid-template-columns: auto 1fr;
      gap: 10px;
      margin: 12px 12px 4px;
      padding: 10px 12px;
      border: 1px solid rgba(255, 255, 255, 0.06);
      border-radius: 14px;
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
    .chip:disabled {
      opacity: 0.5;
      cursor: default;
    }
    .chip.active {
      border-color: var(--ion-color-primary);
      background: rgba(var(--ion-color-primary-rgb), 0.2);
      color: var(--ion-color-primary-tint);
      font-weight: 600;
    }
    .summary {
      grid-template-columns: repeat(3, 1fr);
      gap: 8px;
      margin-top: 8px;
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
    /* Zweite Zeile der Kacheln, damit z. B. "über Budget 12.345.678" auch auf 360 px passt. */
    .summary .small {
      font-size: 11px;
    }
    .strong {
      font-weight: 700;
    }
    .hint {
      display: block;
      padding: 6px 16px 0;
      font-size: 13px;
    }

    .row {
      position: relative;
      display: flex;
      justify-content: space-evenly;
    }
    .slot {
      /* Schrumpft bei 6 Plätzen in einer Reihe (3-6-1). */
      flex: 0 1 19%;
      min-width: 0;
      max-width: 78px;
      padding: 0;
      border: 0;
      background: none;
      font: inherit;
      cursor: pointer;
    }
    .mini {
      min-width: 0;
      margin-right: 2px;
      padding: 0 5px;
      font-size: 10px;
      line-height: 16px;
      vertical-align: 1px;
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
    .pair {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 8px;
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
      gap: 12px;
      margin: 10px 12px 4px;
      padding: 10px 12px;
      border: 1px solid rgba(255, 255, 255, 0.06);
      border-radius: 14px;
      background: var(--ion-card-background);
    }
    .now {
      flex: 1;
      min-width: 0;
    }
    .current-actions {
      display: flex;
      flex: none;
    }
    .delta {
      font-size: 12px !important;
      /* Lieber zwei Zeilen als abgeschnittene Beträge. */
      white-space: normal;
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
    PitchComponent,
    PitchTokenComponent,
    PlayerAvatarComponent,
  ],
})
export class DreamTeamPage implements OnDestroy {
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

  /** Gespeicherter Plan wird gerade geladen – solange keine Änderungen, sonst überschreiben sie ihn. */
  protected readonly opening = signal(false);
  /** Es gibt einen eigenen Plan auf dem Server (oder er ist auf dem Weg dorthin). */
  protected readonly hasPlan = signal(false);
  protected readonly planNote = signal<string | null>(null);
  /** Budget aus dem gespeicherten Plan, solange "Mein Wert" noch unbekannt ist. */
  private planBudget: number | null = null;
  /** Der gezeigte Stand kann veraltet sein und wird still neu geladen, sobald die Seite {@link idle} ist. */
  private readonly stale = signal(false);
  /** Liga der gezeigten Elf. Auf einer verdeckten oder schon verlassenen Seite nicht immer die gewählte. */
  private leagueId: string | null = null;
  private destroyed = false;

  protected readonly saveState = computed(() => {
    const leagueId = this.leagues.selectedId();
    return leagueId ? this.service.planState(leagueId) : 'none';
  });
  protected readonly saveError = computed(() => {
    const leagueId = this.leagues.selectedId();
    return leagueId ? this.service.planError(leagueId) : null;
  });
  protected readonly saveText = computed(() => {
    switch (this.saveState()) {
      case 'pending':
      case 'saving':
        return 'speichert …';
      case 'saved':
        return this.hasPlan() ? 'gespeichert' : null;
      case 'offline':
        return 'nicht gespeichert – offline';
      case 'error':
        return 'nicht gespeichert';
      default:
        return null;
    }
  });

  protected readonly picking = signal<Picking | null>(null);
  /** Stilles Neuladen stört nicht: keine Auswahl offen, kein anderes Laden, keine ungespeicherte Änderung. */
  private readonly idle = computed(
    () => !this.picking() && !this.loading() && !this.opening() && ['none', 'saved'].includes(this.saveState()),
  );
  protected readonly query = signal('');
  private readonly candidates = signal<DreamTeamPlayer[] | null>(null);
  protected readonly candidatesLoading = signal(false);
  protected readonly candidatesError = signal<string | null>(null);
  private readonly candidateCache = new Map<string, DreamTeamPlayer[]>();

  protected readonly formations = computed(() => this.team()?.formations ?? STANDARD_FORMATIONS);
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
  protected readonly money = money;
  protected readonly short = shortName;
  protected readonly round = Math.round;
  protected readonly abs = Math.abs;

  constructor() {
    addIcons({ informationCircleOutline });

    // Beim Öffnen und bei jedem Ligawechsel: gemerkten Stand der Liga zeigen und still neu laden, sonst
    // den gespeicherten Plan vom Server laden (oder, ohne Plan, nur den Vorschlag).
    effect(() => {
      const leagueId = this.leagues.selectedId();
      untracked(() => {
        void this.service.flush();
        this.leagueId = leagueId;
        this.candidateCache.clear();
        this.closePicker();
        const saved = leagueId ? this.service.recall(leagueId) : null;
        if (saved) {
          this.request++;
          this.formation.set(saved.formation);
          this.choice.set(saved.choice);
          this.team.set(saved.team);
          this.slots.set(toPlanSlots(saved.formation, saved.slots));
          this.hasPlan.set(saved.hasPlan);
          this.planNote.set(saved.planNote);
          this.error.set(null);
          this.opening.set(false);
          this.loading.set(false);
          this.stale.set(true);
        } else {
          this.team.set(null);
          void this.open(leagueId);
        }
      });
    });
    onRefresh(() => {
      this.candidateCache.clear();
      this.stale.set(true);
      void this.service.retryFailed(); // solange etwas nicht gespeichert ist, lädt die Seite nicht still neu
    });
    effect(() => {
      if (this.stale() && this.idle()) {
        untracked(() => void this.open(this.leagues.selectedId(), true));
      }
    });
  }

  ngOnDestroy(): void {
    this.destroyed = true;
    // Wartende Änderung nicht erst nach der Wartezeit, sondern gleich speichern.
    void this.service.flush();
  }

  protected reopen(): Promise<void> {
    return this.open(this.leagues.selectedId());
  }

  protected async refresh(event: RefresherCustomEvent): Promise<void> {
    this.candidateCache.clear();
    const leagueId = this.leagues.selectedId();
    const request = this.request;
    // Erst eigene Änderungen loswerden, dann den Stand vom Server holen (evtl. von einem anderen Gerät).
    if (leagueId) {
      await this.service.retryFailed();
      await this.service.flush();
    }
    // Lädt schon etwas Neueres (andere Liga, anderes Budget, andere Formation)? Dann nicht dazwischenfunken.
    if (request === this.request && !(this.loading() && this.team())) {
      await this.open(leagueId);
    }
    await event.target.complete();
  }

  /**
   * Gespeicherten Plan laden und den Vorschlag für seine Formation und sein Budget dazu. `silent`: ohne
   * Ladeanzeige und ohne etwas zu sperren; geht etwas schief, bleibt der alte Stand.
   */
  private async open(leagueId: string | null, silent = false): Promise<void> {
    this.stale.set(false);
    if (!leagueId) {
      return;
    }
    const current = ++this.request;
    const changes = this.service.changeCount(leagueId);
    const unsaved = ['pending', 'saving', 'offline'].includes(this.service.planState(leagueId));
    this.opening.set(!silent);
    this.loading.set(!silent);
    let plan: DreamTeamPlan | null = null;
    let planFailed = false;
    try {
      plan = await firstValueFrom(this.service.getPlan(leagueId));
    } catch {
      planFailed = true;
    }
    // Was beim Anfragen noch nicht gespeichert war oder seitdem geändert wurde (z. B. ein getauschter Platz), fehlt
    // in der Antwort. Dann gilt die eigene Elf, und die Seite lädt nach dem Speichern noch einmal.
    const keepOwn = unsaved || changes !== this.service.changeCount(leagueId);
    if (this.superseded(current, keepOwn) || (silent && (this.postponed(keepOwn) || planFailed))) {
      return;
    }
    if (keepOwn) {
      this.stale.set(true);
    }
    if (plan && !keepOwn) {
      this.planBudget = plan.budget;
      this.formation.set(plan.formation);
      this.choice.set(budgetChoiceOf(plan));
      this.slots.set(toPlanSlots(plan.formation, plan.slots));
      this.hasPlan.set(true);
      this.planNote.set(
        plan.removedCount > 0
          ? `${plan.removedCount === 1 ? 'Ein Spieler' : `${plan.removedCount} Spieler`} aus deinem Plan ` +
              'spielt nicht mehr dort – Platz geleert.'
          : null,
      );
      this.service.markLoaded(leagueId, true);
    } else if (!plan && !keepOwn) {
      this.planBudget = null;
      this.hasPlan.set(false);
      this.planNote.set(planFailed ? 'Gespeicherter Plan konnte nicht geladen werden.' : null);
      if (!planFailed) {
        this.service.markLoaded(leagueId, false);
      }
    }
    await this.load(leagueId, { keepSlots: (plan !== null || keepOwn) && this.hasPlan(), silent });
  }

  /**
   * Antwort verwerfen: Es gibt eine neuere Anfrage, oder die Seite ist schon verlassen und die Elf danach
   * geändert (`changed`) - auf der wieder geöffneten Seite.
   */
  private superseded(request: number, changed: boolean): boolean {
    return request !== this.request || (this.destroyed && changed);
  }

  /**
   * Antwort eines stillen Ladens nicht übernehmen, sondern es nachholen: Seit der Anfrage wurde eine Auswahl
   * geöffnet oder die Elf geändert (`changed`) - die Antwort kennt das nicht.
   */
  private postponed(changed: boolean): boolean {
    if (this.idle() && !changed) {
      return false;
    }
    this.stale.set(true);
    return true;
  }

  /**
   * Vorschlag des Servers für Formation und Budget. `keepSlots`: die eigene Elf bleibt stehen
   * (gespeicherter Plan); `save`: die Elf des Vorschlags übernehmen und speichern, weil der Benutzer
   * Formation oder Budget geändert hat; `silent`: wie bei {@link open}.
   */
  private async load(
    leagueId: string | null,
    options: { keepSlots?: boolean; save?: boolean; silent?: boolean } = {},
  ): Promise<void> {
    if (!leagueId) {
      return;
    }
    const current = ++this.request;
    const changes = this.service.changeCount(leagueId);
    const formation = this.formation();
    const budget = this.choice().kind === 'own' ? (this.ownBudget() ?? this.planBudget) : this.budget();
    this.opening.set(false);
    this.loading.set(!options.silent);
    try {
      const team = await firstValueFrom(this.service.getDreamTeam(leagueId, formation, budget));
      const changed = changes !== this.service.changeCount(leagueId);
      if (this.superseded(current, changed) || (options.silent && this.postponed(changed))) {
        return;
      }
      // Die eigene Elf kann auch erst während des Ladens entstanden sein, sogar noch auf der zuvor verlassenen Seite.
      const keepSlots = options.keepSlots || (changed && !options.save);
      if (changed) {
        this.stale.set(true);
      }
      if (!keepSlots) {
        this.slots.set(toSlots(team.formation, team.players));
      }
      this.team.set(team);
      this.formation.set(formationOf(this.slots()));
      // "Mein Wert" aus einem gespeicherten Plan ist der Wert beim Speichern – mit dem aktuellen neu rechnen.
      if (this.choice().kind === 'own' && team.ownBudget !== null && budget !== team.ownBudget) {
        return this.load(leagueId, { ...options, keepSlots });
      }
      // "Mein Wert" ist erst nach der ersten Antwort bekannt; ohne Kontostand gibt es ihn nicht.
      if (this.choice().kind === 'own' && team.ownBudget === null) {
        this.choice.set({ kind: 'none' });
      }
      this.error.set(null);
      if (options.save) {
        this.queueSave();
      } else {
        this.remember();
      }
    } catch (error) {
      if (current === this.request && !options.silent) {
        if (options.save) {
          this.formation.set(formationOf(this.slots())); // Wechsel gescheitert: wieder die der gezeigten Elf
        }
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
    void this.load(this.leagues.selectedId(), { save: true });
  }

  protected choose(choice: BudgetChoice): void {
    this.choice.set(choice);
    void this.load(this.leagues.selectedId(), { save: true });
  }

  protected isFixed(value: number): boolean {
    const choice = this.choice();
    return choice.kind === 'fixed' && choice.value === value;
  }

  protected isCustom(): boolean {
    const choice = this.choice();
    return choice.kind === 'fixed' && !FIXED_BUDGETS.includes(choice.value);
  }

  protected async askBudget(): Promise<void> {
    const current = this.budget();
    const alert = await this.alerts.create({
      header: 'Budget in €',
      message: 'Höchstens so viel Marktwert darf die Elf zusammen haben.',
      inputs: [
        {
          name: 'budget',
          type: 'text',
          placeholder: 'z. B. 120.000.000',
          value: current !== null ? money(current) : '',
          attributes: {
            inputmode: 'numeric',
            maxlength: '999.999.999'.length,
            onInput: (event: Event) => groupWhileTyping(event.target as HTMLInputElement),
          },
        },
      ],
      buttons: [
        { text: 'Abbrechen', role: 'cancel' },
        { text: 'Übernehmen', role: 'confirm' },
      ],
    });
    await alert.present();
    const { role, data } = await alert.onDidDismiss<{ values: { budget?: string } }>();
    const value = parseMoney(data?.values?.budget);
    if (role === 'confirm' && value) {
      this.choose({ kind: 'fixed', value });
    }
  }

  /** Elf des Vorschlags übernehmen und speichern – Formation und Budget bleiben im Plan erhalten. */
  protected restore(): void {
    const team = this.team();
    if (team && this.leagues.selectedId()) {
      this.slots.set(toSlots(team.formation, team.players));
      this.planNote.set(null);
      this.queueSave();
    }
  }

  /** Beste Elf aus dem Kader für die gewählte Formation einsetzen und speichern; fehlt jemand, bleibt der Platz leer. */
  protected async useOwnSquad(): Promise<void> {
    const leagueId = this.leagues.selectedId();
    if (!leagueId) {
      return;
    }
    const current = ++this.request;
    const changes = this.service.changeCount(leagueId);
    this.loading.set(true);
    let own: OwnSquadLineup;
    try {
      own = await firstValueFrom(this.service.getOwnSquad(leagueId, this.formation()));
    } catch (error) {
      if (current === this.request) {
        this.loading.set(false);
        this.error.set(actionError(error, 'Dein Kader konnte nicht geladen werden.'));
      }
      return;
    }
    if (this.superseded(current, changes !== this.service.changeCount(leagueId))) {
      return;
    }
    if (own.slots.every((player) => player === null)) {
      this.loading.set(false);
      this.planNote.set('In deinem Kader ist noch kein Spieler.');
      return;
    }
    this.formation.set(own.formation);
    this.slots.set(toPlanSlots(own.formation, own.slots));
    this.planNote.set(null);
    this.queueSave();
    // Ein älterer Server sucht die Formation selbst aus; der Vorschlag zum Vergleich gehört dazu.
    await this.load(leagueId, { keepSlots: true });
  }

  /** Alle Plätze leeren und speichern; Formation und Budget bleiben. */
  protected clearAll(): void {
    this.slots.set(emptySlots(formationOf(this.slots())));
    this.planNote.set(null);
    this.queueSave();
  }

  /** Plan verwerfen: eigene Elf, Formation und Budget zurück auf den Standard-Vorschlag. */
  protected async discard(): Promise<void> {
    const leagueId = this.leagues.selectedId();
    if (!leagueId) {
      return;
    }
    const alert = await this.alerts.create({
      header: 'Plan verwerfen?',
      message: 'Deine Elf, Formation und Budget werden gelöscht – danach gilt wieder der Vorschlag.',
      buttons: [
        { text: 'Abbrechen', role: 'cancel' },
        { text: 'Verwerfen', role: 'destructive' },
      ],
    });
    await alert.present();
    const { role } = await alert.onDidDismiss();
    if (role !== 'destructive' || leagueId !== this.leagues.selectedId()) {
      return;
    }
    this.formation.set(DEFAULT_FORMATION);
    this.choice.set({ kind: 'none' });
    this.dropPlan(leagueId);
    await this.load(leagueId);
  }

  private dropPlan(leagueId: string): void {
    this.planBudget = null;
    this.hasPlan.set(false);
    this.planNote.set(null);
    void this.service.discardPlan(leagueId);
    this.remember();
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
    this.queueSave();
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

  /** Mit geschützten Leerzeichen, damit eine umbrechende Zeile keinen Betrag von seiner Angabe trennt. */
  protected swapText(player: DreamTeamPlayer): string {
    const budget = this.budget();
    const cost = signedMoney(this.swapCost(player));
    if (budget === null) {
      return `${cost}\u00a0MW`;
    }
    const left = budget - this.totalValue() - this.swapCost(player);
    return left >= 0 ? `${cost} · Rest\u00a0${money(left)}` : `${cost} · ${money(-left)}\u00a0über\u00a0Budget`;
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
    const leagueId = this.leagueId;
    const team = this.team();
    if (!leagueId || !team) {
      return;
    }
    const state: SavedDreamTeam = {
      formation: formationOf(this.slots()),
      choice: this.choice(),
      team,
      slots: flattenSlots(this.slots()),
      hasPlan: this.hasPlan(),
      planNote: this.planNote(),
    };
    this.service.remember(leagueId, state);
  }

  /** Nach einer Änderung: im Speicher merken und kurz danach auf dem Server speichern. */
  private queueSave(): void {
    const leagueId = this.leagueId;
    if (!leagueId) {
      return;
    }
    const budget = this.budget();
    this.hasPlan.set(true);
    this.service.schedulePlanSave(leagueId, {
      formation: formationOf(this.slots()),
      budget: budget === null ? null : Math.round(budget),
      useOwnBudget: this.choice().kind === 'own',
      includeInjured: this.team()?.includeInjured ?? false,
      slotPlayerIds: flattenSlots(this.slots()).map((player) => player?.playerId ?? null),
    });
    this.remember();
  }
}

/** Plätze in Server-Reihenfolge (Torwart, Abwehr, Mittelfeld, Sturm) auf die Formation verteilen. */
function toPlanSlots(formation: string, flat: readonly (DreamTeamPlayer | null)[]): Slots {
  return unflattenSlots(parseFormation(formation) ?? parseFormation(DEFAULT_FORMATION)!, flat);
}

/** Formation der belegten Reihen. Die gewählte ist schon eine andere, solange der Vorschlag für sie noch fehlt. */
function formationOf(slots: Slots): string {
  return [slots[2], slots[3], slots[4]].map((row) => row.length).join('-');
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
