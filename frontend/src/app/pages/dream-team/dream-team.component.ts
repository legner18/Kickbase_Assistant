import { DecimalPipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnDestroy,
  computed,
  effect,
  inject,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { LeagueContextService } from '../../core/league-context.service';
import { DreamTeam, DreamTeamPlan, DreamTeamPlayer, POSITION_LABELS } from '../../core/models';
import { SignedNumberPipe } from '../../shared/signed-number.pipe';
import { DreamTeamSaverService } from './dream-team-saver.service';
import { DEFAULT_FORMATION, Slot, parseMoney, planSlots, shortName, suggestedSlots } from './dream-team-slots';

/** Budget: ohne Grenze, eigener Teamwert + Kontostand oder ein fester Betrag in €. */
type Budget = 'none' | 'own' | number;

const FIXED_BUDGETS = [50_000_000, 100_000_000, 150_000_000];
const GROUP_NAMES: Record<number, string> = { 1: 'Torwart', 2: 'Abwehr', 3: 'Mittelfeld', 4: 'Sturm' };

/**
 * Dreamteam wie in der Android-App: Der Server schlägt die beste Elf der ganzen Bundesliga vor, jeder Platz
 * lässt sich tauschen. Gespeichert wird je Liga eine Elf, dieselbe wie auf dem Handy. Reine Planung - bei
 * Kickbase ändert sich nichts.
 */
@Component({
  selector: 'app-dream-team',
  imports: [DecimalPipe, RouterLink, SignedNumberPipe],
  templateUrl: './dream-team.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './dream-team.component.css',
  host: {
    '(document:visibilitychange)': 'onVisibilityChange()',
    '(window:beforeunload)': 'onBeforeUnload($event)',
  },
})
export class DreamTeamComponent implements OnDestroy {
  private readonly api = inject(ApiService);
  private readonly leagueContext = inject(LeagueContextService);
  private readonly saver = inject(DreamTeamSaverService);
  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('picker');
  private request = 0;

  /** Vorschlag des Servers zu Formation und Budget. */
  readonly suggestion = signal<DreamTeam | null>(null);
  readonly formation = signal(DEFAULT_FORMATION);
  readonly budget = signal<Budget>('none');
  readonly slots = signal<Slot[]>([]);
  /** Es gibt eine eigene, gespeicherte Elf. */
  readonly hasPlan = signal(false);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly note = signal<string | null>(null);
  /** Feld für einen eigenen Betrag ist offen. */
  readonly customBudget = signal(false);

  readonly picking = signal<Slot | null>(null);
  readonly query = signal('');
  readonly candidates = signal<DreamTeamPlayer[] | null>(null);
  readonly candidatesError = signal(false);

  readonly positionLabels = POSITION_LABELS;
  readonly groupNames = GROUP_NAMES;
  readonly shortName = shortName;
  readonly saveState = this.saver.state;

  readonly budgetOptions = computed(() => {
    const budget = this.budget();
    const custom = typeof budget === 'number' && !FIXED_BUDGETS.includes(budget);
    return custom ? [...FIXED_BUDGETS, budget] : FIXED_BUDGETS;
  });
  readonly budgetLimit = computed(() => {
    const budget = this.budget();
    return budget === 'none' ? null : budget === 'own' ? (this.suggestion()?.ownBudget ?? null) : budget;
  });

  /** Reihen auf dem Feld, Sturm oben. */
  readonly rows = computed(() => [4, 3, 2, 1].map((position) => this.slots().filter((slot) => slot.position === position)));
  readonly players = computed(() => this.slots().flatMap((slot) => slot.player ?? []));
  readonly totalValue = computed(() => this.players().reduce((sum, player) => sum + player.marketValue, 0));
  readonly totalPoints = computed(() => this.players().reduce((sum, player) => sum + player.expectedPoints, 0));
  readonly ownedCount = computed(() => this.players().filter((player) => player.ownedByMe).length);
  readonly budgetLeft = computed(() => {
    const limit = this.budgetLimit();
    return limit === null ? null : limit - this.totalValue();
  });
  readonly pointsDelta = computed(() => Math.round(this.totalPoints() - (this.suggestion()?.totalExpectedPoints ?? 0)));

  /** Eigene Elf weicht vom Vorschlag ab. */
  readonly changed = computed(() => {
    const suggested = new Set(this.suggestion()?.players.map((player) => player.playerId));
    const players = this.players();
    return suggested.size > 0 && (players.length !== suggested.size || players.some((p) => !suggested.has(p.playerId)));
  });

  readonly visibleCandidates = computed(() => {
    const query = this.query().trim().toLowerCase();
    const current = this.picking()?.player;
    const inTeam = new Set(this.players().map((player) => player.playerId));
    const left = this.budgetLeft();
    return (this.candidates() ?? [])
      .filter((player) => `${player.name} ${player.teamName ?? ''}`.toLowerCase().includes(query))
      .map((player) => ({
        player,
        inTeam: inTeam.has(player.playerId),
        points: Math.round(player.expectedPoints - (current?.expectedPoints ?? 0)),
        left: left === null ? null : left + (current?.marketValue ?? 0) - player.marketValue,
      }));
  });

  constructor() {
    this.leagueContext.ensureLoaded();

    effect(() => {
      const leagueId = this.leagueContext.selectedLeagueId();
      untracked(() => {
        this.closePicker();
        this.suggestion.set(null);
        if (leagueId) {
          void this.open(leagueId);
        }
      });
    });
    effect(() => {
      const dialog = this.dialog()?.nativeElement;
      if (dialog && !dialog.open) {
        dialog.showModal();
      }
    });
  }

  ngOnDestroy(): void {
    this.request++;
    void this.saver.flush();
  }

  /** Zurück im Tab: Die Elf kann inzwischen auf dem Handy geändert worden sein. */
  onVisibilityChange(): void {
    const leagueId = this.leagueContext.selectedLeagueId();
    const idle = !this.loading() && !this.picking() && this.isSaved();
    if (leagueId && document.visibilityState === 'visible' && idle) {
      void this.open(leagueId, true);
    }
  }

  onBeforeUnload(event: BeforeUnloadEvent): void {
    if (!this.isSaved()) {
      void this.saver.flush();
      event.preventDefault();
    }
  }

  reload(): void {
    const leagueId = this.leagueContext.selectedLeagueId();
    if (leagueId) {
      void this.open(leagueId);
    }
  }

  retrySave(): void {
    void this.saver.flush();
  }

  onFormationChange(event: Event): void {
    void this.recompute((event.target as HTMLSelectElement).value, this.budget());
  }

  onBudgetChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    this.customBudget.set(value === 'custom');
    if (value !== 'custom') {
      void this.recompute(this.formation(), value === 'none' || value === 'own' ? value : Number(value));
    }
  }

  onCustomBudget(event: Event, text: string): void {
    event.preventDefault();
    const value = parseMoney(text);
    if (value) {
      this.customBudget.set(false);
      void this.recompute(this.formation(), value);
    }
  }

  /** Vorschlag wieder als eigene Elf übernehmen. */
  restore(): void {
    const suggestion = this.suggestion();
    if (suggestion) {
      this.slots.set(suggestedSlots(suggestion.formation, suggestion.players));
      this.save();
    }
  }

  /** Beste Elf aus dem eigenen Kader einsetzen. Die Formation richtet sich danach, das Budget bleibt. */
  async useOwnSquad(): Promise<void> {
    const leagueId = this.leagueContext.selectedLeagueId();
    if (!leagueId) {
      return;
    }
    const request = ++this.request;
    this.loading.set(true);
    this.error.set(null);
    try {
      const own = await firstValueFrom(this.api.getDreamTeamOwnSquad(leagueId));
      if (own.slots.every((player) => player === null)) {
        if (request === this.request) {
          this.note.set('In deinem Kader ist noch kein Spieler.');
        }
      } else {
        // Der Vorschlag zum Vergleich gehört zur Formation.
        const ownBudget = this.suggestion()?.ownBudget ?? null;
        const { team, budget } = await this.suggest(leagueId, own.formation, this.budget(), ownBudget);
        if (request === this.request) {
          this.suggestion.set(team);
          this.formation.set(team.formation);
          this.budget.set(budget);
          this.slots.set(planSlots(own.formation, own.slots));
          this.save();
        }
      }
    } catch {
      if (request === this.request) {
        this.error.set('Dein Kader konnte nicht geladen werden.');
      }
    }
    if (request === this.request) {
      this.loading.set(false);
    }
  }

  /** Alle Plätze leeren; Formation und Budget bleiben. */
  clearAll(): void {
    this.slots.update((slots) => slots.map((slot) => ({ ...slot, player: null })));
    this.save();
  }

  async discard(): Promise<void> {
    const leagueId = this.leagueContext.selectedLeagueId();
    if (leagueId && confirm('Deine Elf, Formation und Budget löschen, auch in der Android-App?')) {
      this.loading.set(true);
      await this.saver.discard(leagueId);
      if (leagueId === this.leagueContext.selectedLeagueId()) {
        await this.open(leagueId);
      }
    }
  }

  async pick(slot: Slot): Promise<void> {
    const leagueId = this.leagueContext.selectedLeagueId();
    if (!leagueId || this.loading()) {
      return;
    }
    this.picking.set(slot);
    this.query.set('');
    this.candidates.set(null);
    this.candidatesError.set(false);
    try {
      const candidates = await firstValueFrom(this.api.getDreamTeamCandidates(leagueId, slot.position));
      if (this.picking() === slot) {
        this.candidates.set(candidates);
      }
    } catch {
      if (this.picking() === slot) {
        this.candidatesError.set(true);
      }
    }
  }

  closePicker(): void {
    this.picking.set(null);
  }

  /** Klick neben das Fenster schließt es. */
  onDialogClick(event: MouseEvent): void {
    if (event.target === event.currentTarget) {
      this.closePicker();
    }
  }

  /** Gewählten Spieler auf den offenen Platz setzen, null leert ihn. */
  put(player: DreamTeamPlayer | null): void {
    const index = this.picking()?.index;
    this.slots.update((slots) => slots.map((slot) => (slot.index === index ? { ...slot, player } : slot)));
    this.closePicker();
    this.save();
  }

  statusLabel(status: number): string {
    return status === 2 ? 'Verletzt' : 'Angeschlagen?';
  }

  private isSaved(): boolean {
    return this.saveState() === 'idle' || this.saveState() === 'saved';
  }

  /**
   * Gespeicherte Elf laden, dazu den Vorschlag für ihre Formation und ihr Budget. `silent`: Der gezeigte Stand
   * bleibt stehen, wenn es schiefgeht oder inzwischen etwas geändert wurde.
   */
  private async open(leagueId: string, silent = false): Promise<void> {
    const request = ++this.request;
    this.loading.set(!silent);
    this.error.set(null);
    const saved = await this.saver.flush();
    const changes = this.saver.changes;
    const outdated = () =>
      request !== this.request || (silent && (changes !== this.saver.changes || this.picking() !== null));
    if (outdated()) {
      return;
    }

    try {
      const plan = await firstValueFrom(this.api.getDreamTeamPlan(leagueId));
      const formation = plan?.formation ?? DEFAULT_FORMATION;
      const { team, budget } = await this.suggest(leagueId, formation, budgetOf(plan), plan?.budget ?? null);
      if (outdated()) {
        return;
      }
      if (!saved) {
        this.saver.reset();
      }
      this.suggestion.set(team);
      this.formation.set(team.formation);
      this.budget.set(budget);
      this.customBudget.set(false);
      this.slots.set(plan ? planSlots(plan.formation, plan.slots) : suggestedSlots(team.formation, team.players));
      this.hasPlan.set(plan !== null);
      this.note.set(noteFor(plan, saved));
    } catch {
      if (!outdated() && !silent) {
        this.error.set('Dreamteam konnte nicht geladen werden.');
      }
    }
    if (request === this.request) {
      this.loading.set(false);
    }
  }

  /** Neue Formation oder neues Budget: Der Vorschlag dazu wird die eigene Elf, wie in der Android-App. */
  private async recompute(formation: string, budget: Budget): Promise<void> {
    const leagueId = this.leagueContext.selectedLeagueId();
    if (!leagueId) {
      return;
    }
    const request = ++this.request;
    const before = { formation: this.formation(), budget: this.budget() };
    this.formation.set(formation);
    this.budget.set(budget);
    this.loading.set(true);
    this.error.set(null);
    try {
      const result = await this.suggest(leagueId, formation, budget, this.suggestion()?.ownBudget ?? null);
      if (request === this.request) {
        this.suggestion.set(result.team);
        this.budget.set(result.budget);
        this.slots.set(suggestedSlots(result.team.formation, result.team.players));
        this.save();
      }
    } catch {
      if (request === this.request) {
        this.formation.set(before.formation);
        this.budget.set(before.budget);
        this.error.set('Dreamteam konnte nicht berechnet werden.');
      }
    }
    if (request === this.request) {
      this.loading.set(false);
    }
  }

  /** `ownBudget`: zuletzt bekannter Teamwert + Kontostand; ist er überholt, wird mit dem aktuellen neu gerechnet. */
  private async suggest(
    leagueId: string,
    formation: string,
    budget: Budget,
    ownBudget: number | null,
  ): Promise<{ team: DreamTeam; budget: Budget }> {
    const limit = budget === 'own' ? ownBudget : budget === 'none' ? null : budget;
    let team = await firstValueFrom(this.api.getDreamTeam(leagueId, formation, limit));
    if (budget !== 'own') {
      return { team, budget };
    }
    if (team.ownBudget !== limit) {
      team = await firstValueFrom(this.api.getDreamTeam(leagueId, formation, team.ownBudget));
    }
    // Ohne bekannten Kontostand gibt es das eigene Budget nicht.
    return { team, budget: team.ownBudget === null ? 'none' : 'own' };
  }

  private save(): void {
    const leagueId = this.leagueContext.selectedLeagueId();
    const suggestion = this.suggestion();
    if (!leagueId || !suggestion) {
      return;
    }
    this.hasPlan.set(true);
    this.note.set(null);
    this.saver.schedule(leagueId, {
      formation: suggestion.formation,
      budget: this.budgetLimit(),
      useOwnBudget: this.budget() === 'own',
      includeInjured: suggestion.includeInjured,
      slotPlayerIds: this.slots().map((slot) => slot.player?.playerId ?? null),
    });
  }
}

function budgetOf(plan: DreamTeamPlan | null): Budget {
  return plan?.useOwnBudget ? 'own' : (plan?.budget ?? 'none');
}

function noteFor(plan: DreamTeamPlan | null, saved: boolean): string | null {
  if (!saved) {
    return 'Deine letzte Änderung konnte nicht gespeichert werden. Du siehst den Stand vom Server.';
  }
  const removed = plan?.removedCount ?? 0;
  if (removed === 0) {
    return null;
  }
  return removed === 1
    ? 'Ein Spieler aus deiner Elf spielt nicht mehr dort – Platz geleert.'
    : `${removed} Spieler aus deiner Elf spielen nicht mehr dort – Plätze geleert.`;
}
