import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, input, linkedSignal, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import {
  type ActionSheetButton,
  ActionSheetController,
  AlertController,
  IonButton,
  IonItem,
  IonLabel,
  IonList,
  IonNote,
  IonSelect,
  IonSelectOption,
  IonSpinner,
  ToastController,
} from '@ionic/angular';
import { firstValueFrom } from 'rxjs';
import { ApiService } from '../core/api.service';
import { POSITION_LABELS } from '../core/format';
import { leagueResource } from '../core/league-resource';
import { LeagueService } from '../core/league.service';
import {
  POSITIONS,
  type Position,
  assignSlot,
  buildSlots,
  orderedIds,
  sameLineup,
  shortName,
  validateLineup,
} from '../core/lineup';
import { detailLinks } from '../core/links';
import type { Lineup, LineupPlayer } from '../core/models';
import { onRefresh } from '../core/refresh.service';
import { startProbabilityInfo } from '../core/start-probability';
import { PlayerAvatarComponent } from './player-avatar.component';
import { StartProbabilityLegendComponent } from './start-probability.component';

/**
 * Spielfeld mit Linien für Aufstellung und Dreamteam. Die Reihen kommen als Inhalt, von oben nach
 * unten (Sturm bis Torwart); sie brauchen `position: relative`, damit sie über den Linien liegen.
 */
@Component({
  selector: 'app-pitch',
  template: `
    <span class="mark outline"></span>
    <span class="mark half"></span>
    <span class="mark circle"></span>
    <span class="mark box top"></span>
    <span class="mark box bottom"></span>
    <ng-content />
  `,
  styles: `
    :host {
      position: relative;
      display: flex;
      flex-direction: column;
      justify-content: space-between;
      gap: 14px;
      min-height: 452px;
      margin: 10px 12px 4px;
      padding: 22px 2px 18px;
      overflow: hidden;
      border-radius: 14px;
      background:
        radial-gradient(ellipse at center, transparent 45%, rgba(0, 0, 0, 0.3)),
        repeating-linear-gradient(180deg, #2e7d3a 0, #2e7d3a 44px, #29723a 44px, #29723a 88px);
    }
    :host(.locked) {
      filter: saturate(0.55);
    }
    .mark {
      position: absolute;
      border: 2px solid rgba(255, 255, 255, 0.3);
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
    .top {
      top: 8px;
      border-top: 0;
    }
    .bottom {
      bottom: 8px;
      border-bottom: 0;
    }
  `,
})
export class PitchComponent {}

/**
 * Ein Platz auf dem Spielfeld: Spielerbild, darunter die Zahl (Ø bzw. erwartete Punkte), Kurzname
 * und eine Zeile (Verein oder Marktwert). Ohne Spieler ein gestrichelter Kreis mit der Position.
 * Die Startelf-Plakette sitzt links am Bild, etwas höher als sonst, damit die Zahl frei bleibt.
 */
@Component({
  selector: 'app-pitch-token',
  imports: [PlayerAvatarComponent],
  template: `
    <span class="photo">
      @if (playerId()) {
        <app-player-avatar
          [playerId]="playerId()"
          [name]="name()"
          [position]="position()"
          [size]="44"
          [startProbability]="startProbability()"
        />
        <span class="value num">{{ value() }}</span>
        @if (status() !== 0) {
          <span class="marker" [class.injured]="status() === 2" [title]="status() === 2 ? 'Verletzt' : 'Angeschlagen?'">
            {{ status() === 2 ? '+' : '!' }}
          </span>
        }
        @if (owned()) {
          <span class="owned" title="Mein Kader">✓</span>
        }
      } @else {
        <span class="add">+</span>
      }
    </span>
    <span class="name">{{ label() }}</span>
    @if (sub(); as line) {
      <span class="sub num">{{ line }}</span>
    }
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      align-items: center;
      width: 100%;
      color: #fff;
    }
    .photo {
      position: relative;
      display: flex;
      width: 44px;
      height: 44px;
      filter: drop-shadow(0 2px 4px rgba(0, 0, 0, 0.45));
    }
    app-player-avatar {
      --avatar-chance-x: -9px;
      --avatar-chance-y: 5px;
    }
    .add {
      display: flex;
      flex: 1;
      align-items: center;
      justify-content: center;
      border: 2px dashed rgba(255, 255, 255, 0.75);
      border-radius: 50%;
      background: rgba(255, 255, 255, 0.12);
      font-size: 22px;
    }
    .value {
      position: absolute;
      bottom: -7px;
      left: 50%;
      min-width: 22px;
      padding: 0 5px;
      border-radius: 8px;
      background: #0f1115;
      font-size: 11px;
      font-weight: 800;
      line-height: 15px;
      text-align: center;
      transform: translateX(-50%);
    }
    :host(.mine) .value {
      background: var(--ion-color-success);
      color: #052e14;
    }
    .marker,
    .owned {
      position: absolute;
      top: -4px;
      display: flex;
      align-items: center;
      justify-content: center;
      width: 16px;
      height: 16px;
      border-radius: 50%;
      font-size: 11px;
      font-weight: 800;
    }
    .marker {
      right: -6px;
      background: #f59e0b;
      color: #111;
    }
    .marker.injured {
      background: var(--ion-color-danger);
      color: #fff;
    }
    .owned {
      left: -6px;
      background: var(--ion-color-success);
    }
    .name,
    .sub {
      max-width: 100%;
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    .name {
      margin-top: 10px;
      padding: 1px 5px;
      border-radius: 5px;
      background: rgba(15, 17, 21, 0.72);
      font-size: 11px;
      font-weight: 700;
    }
    .sub {
      margin-top: 1px;
      font-size: 9.5px;
      text-shadow: 0 1px 2px rgba(0, 0, 0, 0.8);
      opacity: 0.9;
    }
  `,
  host: { '[class.mine]': 'owned()' },
})
export class PitchTokenComponent {
  readonly playerId = input<string | null>(null);
  readonly name = input<string | null>(null);
  /** 1 TW, 2 ABW, 3 MF, 4 ST. */
  readonly position = input<number | null>(null);
  /** Zahl unter dem Bild (Ø bzw. erwartete Punkte). */
  readonly value = input<string | number>('');
  /** Kurzname; bei leeren Plätzen die Position. */
  readonly label = input('');
  /** Zeile unter dem Namen, z. B. Verein oder Marktwert. */
  readonly sub = input<string | null>(null);
  /** Kickbase-Status: 0 fit, 2 verletzt, sonst angeschlagen. */
  readonly status = input(0);
  /** Gehört schon zu meinem Kader (Dreamteam). */
  readonly owned = input(false);
  /** Startelf-Wahrscheinlichkeit 1–5 (LigaInsider). */
  readonly startProbability = input<number | null | undefined>(null);
}

/** Geänderte, noch nicht gespeicherte Aufstellung. */
interface Draft {
  formation: string;
  playerIds: string[];
}

interface PitchSlot {
  index: number;
  player: LineupPlayer | null;
}

const GROUP_NAMES: Record<Position, string> = { 1: 'Torwart', 2: 'Abwehr', 3: 'Mittelfeld', 4: 'Sturm' };

/** Startelf auf dem Spielfeld: Formation wählen, Plätze besetzen, Vorschlag übernehmen, bei Kickbase speichern. */
@Component({
  selector: 'app-lineup-pitch',
  template: `
    @if (resource.loading() && !lineup()) {
      <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
    } @else if (lineup(); as l) {
      @if (resource.error()) {
        <ion-note class="hint" color="warning">{{ resource.error() }}</ion-note>
      }

      <div class="summary">
        <div class="formation">
          <div class="label">Formation</div>
          <ion-select
            interface="popover"
            aria-label="Formation"
            [value]="formation()"
            [disabled]="l.isLocked || saving()"
            (ionChange)="changeFormation($event.detail.value)"
          >
            @for (f of formationOptions(); track f) {
              <ion-select-option [value]="f">{{ f }}</ion-select-option>
            }
          </ion-select>
        </div>
        <div>
          <div class="label">Spieler</div>
          <div class="value num">{{ ids().length }}/11</div>
        </div>
        <div>
          <div class="label">Ø-Summe</div>
          <div class="value num">{{ averageSum() }}</div>
        </div>
        @if (l.matchday !== null) {
          <div>
            <div class="label">Spieltag</div>
            <div class="value num">{{ l.matchday }}</div>
          </div>
        }
      </div>

      @if (l.isLocked) {
        <ion-note class="hint" color="warning">
          @if (l.lockedAt) {
            Kickbase lässt seit {{ dateTime(l.lockedAt) }} keine Änderungen mehr zu. Die Aufstellung ist nur zum
            Ansehen.
          } @else {
            Kickbase lässt gerade keine Änderungen zu. Die Aufstellung ist nur zum Ansehen.
          }
        </ion-note>
      } @else if (l.lockedAt) {
        <ion-note class="hint">Änderungen möglich bis {{ dateTime(l.lockedAt) }}.</ion-note>
      }

      <app-pitch [class.locked]="l.isLocked">
        @for (row of rows(); track row.position) {
          <div class="row">
            @for (slot of row.slots; track slot.index) {
              <button
                type="button"
                class="slot"
                [disabled]="l.isLocked || saving()"
                [attr.aria-label]="slotLabel(row.position, slot)"
                (click)="pick(row.position, slot)"
              >
                @if (slot.player; as p) {
                  <app-pitch-token
                    [playerId]="p.playerId"
                    [name]="p.name"
                    [position]="p.position"
                    [value]="average(p)"
                    [label]="short(p.name)"
                    [sub]="p.teamName ?? '–'"
                    [status]="p.status"
                    [startProbability]="p.startProbability"
                  />
                } @else {
                  <app-pitch-token [label]="labels[row.position]" />
                }
              </button>
            }
          </div>
        }
      </app-pitch>
      <div class="legend">Zahl am Spieler: Ø-Punkte</div>
      @if (hasChances()) {
        <app-start-probability-legend class="legend" />
      }

      @if (!l.isLocked) {
        @if (problems().length > 0) {
          <ion-note class="hint" color="warning">
            @for (problem of problems(); track problem) {
              <div>{{ problem }}</div>
            }
          </ion-note>
        }

        @if (dirty()) {
          <div class="unsaved">
            <span class="pill primary">Nicht gespeichert</span>
            <ion-button size="small" fill="clear" color="medium" [disabled]="saving()" (click)="discard()"
              >Verwerfen</ion-button
            >
          </div>
        }

        <div class="actions">
          @if (l.suggestion; as s) {
            <ion-button
              expand="block"
              fill="outline"
              [disabled]="saving() || suggestionActive()"
              (click)="applySuggestion()"
            >
              Vorschlag {{ s.formation }} übernehmen · ≈ {{ round(s.expectedPoints) }} Pkt.
            </ion-button>
          }
          <ion-button expand="block" [disabled]="saving() || !dirty() || problems().length > 0" (click)="confirmSave()">
            @if (saving()) {
              <ion-spinner name="crescent"></ion-spinner>
            } @else {
              Speichern
            }
          </ion-button>
        </div>
      }

      @if (bench().length > 0) {
        <div class="section-title">Bank</div>
        <ion-list>
          @for (group of bench(); track group.position) {
            <div class="group">{{ groupNames[group.position] }}</div>
            @for (p of group.players; track p.playerId) {
              <ion-item [routerLink]="links.player(p.playerId)" [queryParams]="{ name: p.name }" detail="false">
                <app-player-avatar
                  slot="start"
                  [playerId]="p.playerId"
                  [name]="p.name"
                  [position]="p.position"
                  [size]="40"
                  [startProbability]="p.startProbability"
                />
                <ion-label>
                  <h3>{{ p.name }}</h3>
                  <p>
                    {{ p.teamName ?? '–' }} · Ø {{ average(p) }}
                    @if (p.status !== 0) {
                      · <span class="bad">{{ statusLabel(p.status) }}</span>
                    }
                  </p>
                </ion-label>
              </ion-item>
            }
          }
        </ion-list>
      }
    } @else if (resource.error()) {
      <div class="state">{{ resource.error() }}</div>
    }
  `,
  styles: `
    :host {
      display: block;
    }
    .summary {
      display: grid;
      grid-auto-flow: column;
      grid-auto-columns: 1fr;
      align-items: end;
      gap: 8px;
      margin: 12px 12px 4px;
      padding: 10px 12px;
      border: 1px solid rgba(255, 255, 255, 0.06);
      border-radius: 14px;
      background: var(--ion-card-background);
    }
    .formation {
      min-width: 74px;
    }
    .formation ion-select {
      min-height: 0;
      --padding-top: 2px;
      --padding-bottom: 0;
      --padding-start: 0;
      font-size: 16px;
      font-weight: 700;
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
    .slot:disabled {
      cursor: default;
      opacity: 1;
    }
    .legend {
      padding: 4px 16px 0;
      color: var(--ion-color-medium);
      font-size: 11.5px;
    }

    .unsaved {
      display: flex;
      align-items: center;
      justify-content: space-between;
      padding: 6px 12px 0 16px;
    }
    .actions {
      padding: 8px 12px 0;
    }
    .group {
      padding: 10px 16px 4px;
      color: var(--ion-color-medium);
      font-size: 12px;
      font-weight: 600;
    }
    h3 {
      font-weight: 600 !important;
    }
    .bad {
      color: var(--ion-color-danger);
    }
  `,
  imports: [
    IonButton,
    IonItem,
    IonLabel,
    IonList,
    IonNote,
    IonSelect,
    IonSelectOption,
    IonSpinner,
    RouterLink,
    PitchComponent,
    PitchTokenComponent,
    PlayerAvatarComponent,
    StartProbabilityLegendComponent,
  ],
})
export class LineupPitchComponent {
  private readonly api = inject(ApiService);
  private readonly leagues = inject(LeagueService);
  private readonly router = inject(Router);
  private readonly sheets = inject(ActionSheetController);
  private readonly alerts = inject(AlertController);
  private readonly toasts = inject(ToastController);
  protected readonly links = detailLinks();

  protected readonly resource = leagueResource(
    (leagueId) => this.api.getLineup(leagueId),
    'Aufstellung konnte nicht geladen werden.',
    { autoRefresh: false },
  );

  /** Stand bei Kickbase; nach dem Speichern die Antwort des Servers. */
  protected readonly lineup = linkedSignal<Lineup | null>(() => this.resource.value());

  /** Eigene Änderungen; überleben das Neuladen, nicht aber einen Ligawechsel. */
  private readonly draft = linkedSignal<string | null, Draft | null>({
    source: this.leagues.selectedId,
    computation: () => null,
  });

  protected readonly saving = signal(false);

  protected readonly formation = computed(() => this.draft()?.formation ?? this.lineup()?.formation ?? '');

  protected readonly formationOptions = computed(() => {
    const options = this.lineup()?.formations ?? [];
    const current = this.formation();
    return current && !options.includes(current) ? [current, ...options] : options;
  });

  private readonly slots = computed(() => {
    const l = this.lineup();
    if (!l) {
      return null;
    }
    const draft = this.draft();
    return buildSlots(draft?.formation ?? l.formation, draft?.playerIds ?? l.lineupPlayerIds, l.players);
  });

  protected readonly ids = computed(() => {
    const slots = this.slots();
    return slots ? orderedIds(slots) : [];
  });

  private readonly byId = computed(() => new Map((this.lineup()?.players ?? []).map((p) => [p.playerId, p])));

  /** Von oben nach unten: Sturm, Mittelfeld, Abwehr, Torwart. */
  protected readonly rows = computed(() => {
    const slots = this.slots();
    if (!slots) {
      return [];
    }
    const byId = this.byId();
    return ([4, 3, 2, 1] as Position[]).map((position) => ({
      position,
      slots: slots[position].map((id, index): PitchSlot => ({ index, player: id ? (byId.get(id) ?? null) : null })),
    }));
  });

  protected readonly bench = computed(() => {
    const inLineup = new Set(this.ids());
    const players = (this.lineup()?.players ?? []).filter((p) => !inLineup.has(p.playerId));
    return POSITIONS.map((position) => ({
      position,
      players: players.filter((p) => p.position === position).sort(byAverage),
    })).filter((group) => group.players.length > 0);
  });

  protected readonly averageSum = computed(() =>
    Math.round(this.ids().reduce((sum, id) => sum + (this.byId().get(id)?.averagePoints ?? 0), 0)),
  );

  /** Legende nur, wenn der Server Startelf-Prognosen liefert. */
  protected readonly hasChances = computed(() =>
    (this.lineup()?.players ?? []).some((p) => startProbabilityInfo(p.startProbability) !== null),
  );

  protected readonly problems = computed(() =>
    validateLineup(this.formation(), this.ids(), this.lineup()?.players ?? []),
  );

  protected readonly dirty = computed(() => {
    const l = this.lineup();
    if (!l || !this.draft()) {
      return false;
    }
    const saved = orderedIds(buildSlots(l.formation, l.lineupPlayerIds, l.players));
    return !sameLineup(
      { formation: this.formation(), playerIds: this.ids() },
      { formation: l.formation, playerIds: saved },
    );
  });

  protected readonly suggestionActive = computed(() => {
    const suggestion = this.lineup()?.suggestion;
    return (
      !!suggestion &&
      sameLineup(
        { formation: this.formation(), playerIds: this.ids() },
        { formation: suggestion.formation, playerIds: suggestion.playerIds },
      )
    );
  });

  protected readonly labels = POSITION_LABELS;
  protected readonly groupNames = GROUP_NAMES;
  protected readonly short = shortName;
  protected readonly round = Math.round;

  constructor() {
    onRefresh(
      () => {
        if (!this.saving()) {
          void this.reload();
        }
      },
      { whenVisible: true },
    );
  }

  /** Neu laden, z. B. beim Herunterziehen; nicht gespeicherte Änderungen bleiben. */
  reload(): Promise<void> {
    return this.resource.reload();
  }

  protected changeFormation(formation: string): void {
    const l = this.lineup();
    if (!l || !formation || formation === this.formation()) {
      return;
    }
    // Behält so viele Spieler je Position, wie in die neue Formation passen.
    const kept = orderedIds(buildSlots(formation, this.ids(), l.players));
    this.draft.set({ formation, playerIds: kept });
  }

  protected applySuggestion(): void {
    const suggestion = this.lineup()?.suggestion;
    if (suggestion) {
      this.draft.set({ formation: suggestion.formation, playerIds: [...suggestion.playerIds] });
    }
  }

  protected discard(): void {
    this.draft.set(null);
  }

  protected async pick(position: Position, slot: PitchSlot): Promise<void> {
    const l = this.lineup();
    const slots = this.slots();
    if (!l || !slots || l.isLocked || this.saving()) {
      return;
    }
    const inLineup = new Set(this.ids());
    const candidates = l.players.filter((p) => p.position === position && !inLineup.has(p.playerId)).sort(byAverage);
    const formation = this.formation();
    const put = (playerId: string | null) =>
      this.draft.set({ formation, playerIds: assignSlot(slots, position, slot.index, playerId) });

    const buttons: ActionSheetButton[] = candidates.map((p) => {
      const chance = startProbabilityInfo(p.startProbability);
      return {
        text:
          `${p.name} · ${p.teamName ?? '–'} · Ø ${this.average(p)}` +
          (chance ? ` · ${chance.label}` : '') +
          (p.status !== 0 ? ` · ${this.statusLabel(p.status)}` : ''),
        handler: () => put(p.playerId),
      };
    });
    const current = slot.player;
    if (current) {
      buttons.push({
        text: 'Spielerdetails',
        handler: () => {
          void this.router.navigate(this.links.player(current.playerId), { queryParams: { name: current.name } });
        },
      });
      buttons.push({ text: 'Leeren', role: 'destructive', handler: () => put(null) });
    }
    buttons.push({ text: 'Abbrechen', role: 'cancel' });

    const sheet = await this.sheets.create({
      header: current ? `${current.name} ersetzen` : `${GROUP_NAMES[position]} besetzen`,
      subHeader: candidates.length === 0 ? `Keine weiteren Spieler für ${GROUP_NAMES[position]} im Kader.` : undefined,
      buttons,
    });
    await sheet.present();
  }

  protected async confirmSave(): Promise<void> {
    const l = this.lineup();
    const leagueId = this.leagues.selectedId();
    if (!l || !leagueId || l.isLocked || this.problems().length > 0) {
      return;
    }
    const formation = this.formation();
    const playerIds = this.ids();
    const alert = await this.alerts.create({
      header:
        l.matchday !== null
          ? `Aufstellung ${formation} für Spieltag ${l.matchday} speichern?`
          : `Aufstellung ${formation} speichern?`,
      message: 'Die Aufstellung wird direkt bei Kickbase gesetzt.',
      buttons: [
        { text: 'Abbrechen', role: 'cancel' },
        { text: 'Speichern', handler: () => void this.save(leagueId, formation, playerIds) },
      ],
    });
    await alert.present();
  }

  private async save(leagueId: string, formation: string, playerIds: string[]): Promise<void> {
    this.saving.set(true);
    try {
      const result = await firstValueFrom(this.api.saveLineup(leagueId, formation, playerIds));
      if (this.leagues.selectedId() === leagueId) {
        this.lineup.set(result);
        this.draft.set(null);
      }
      await this.toast('Aufstellung gespeichert.');
    } catch (error) {
      const alert = await this.alerts.create({
        header: 'Speichern fehlgeschlagen',
        message: errorText(error),
        buttons: ['OK'],
      });
      await alert.present();
    } finally {
      this.saving.set(false);
    }
  }

  protected average(p: LineupPlayer): string {
    return p.averagePoints === null ? '–' : String(Math.round(p.averagePoints));
  }

  protected statusLabel(status: number): string {
    return status === 2 ? 'Verletzt' : 'Angeschlagen?';
  }

  protected slotLabel(position: Position, slot: PitchSlot): string {
    if (!slot.player) {
      return `${GROUP_NAMES[position]}: leerer Platz`;
    }
    const chance = startProbabilityInfo(slot.player.startProbability);
    return `${GROUP_NAMES[position]}: ${slot.player.name}${chance ? `, ${chance.label}` : ''}`;
  }

  protected dateTime(iso: string): string {
    return new Date(iso).toLocaleString('de-DE', {
      weekday: 'short',
      day: '2-digit',
      month: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
    });
  }

  private async toast(message: string): Promise<void> {
    const toast = await this.toasts.create({ message, duration: 2500, position: 'bottom' });
    await toast.present();
  }
}

function byAverage(a: LineupPlayer, b: LineupPlayer): number {
  return (b.averagePoints ?? 0) - (a.averagePoints ?? 0) || b.marketValue - a.marketValue;
}

/** Fehlertext des Servers (`{ error: "…" }`), sonst ein allgemeiner. */
function errorText(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    const text: unknown = error.error?.error;
    if (typeof text === 'string' && text.trim()) {
      return text;
    }
    if (error.status === 0) {
      return 'Server nicht erreichbar.';
    }
    if (error.status === 409) {
      return 'Kickbase lässt keine Änderungen an der Aufstellung mehr zu.';
    }
  }
  return 'Die Aufstellung konnte nicht gespeichert werden. Bitte später noch einmal versuchen.';
}
