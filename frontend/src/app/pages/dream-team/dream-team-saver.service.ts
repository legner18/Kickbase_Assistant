import { Injectable, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { DreamTeamPlanSave } from '../../core/models';

/** Wartezeit nach der letzten Änderung, bevor gespeichert wird. */
export const SAVE_DELAY_MS = 800;

export type SaveState = 'idle' | 'pending' | 'saving' | 'saved' | 'error';

interface Job {
  leagueId: string;
  /** null = Plan löschen. */
  plan: DreamTeamPlanSave | null;
}

/**
 * Speichert die Dreamteam-Elf kurz nach jeder Änderung, immer nur den neuesten Stand und nie zwei
 * gleichzeitig. Lebt länger als die Seite, damit eine Änderung kurz vor dem Verlassen nicht verloren geht.
 */
@Injectable({ providedIn: 'root' })
export class DreamTeamSaverService {
  private readonly api = inject(ApiService);
  private waiting: Job | null = null;
  private running: Promise<void> | null = null;
  private timer?: ReturnType<typeof setTimeout>;

  readonly state = signal<SaveState>('idle');
  /** Zählt jede Änderung: Was davor angefragt wurde, kennt sie nicht. */
  changes = 0;

  schedule(leagueId: string, plan: DreamTeamPlanSave): void {
    this.queue({ leagueId, plan });
    this.timer = setTimeout(() => void this.flush(), SAVE_DELAY_MS);
  }

  /** Plan löschen; false, wenn es nicht geklappt hat. */
  discard(leagueId: string): Promise<boolean> {
    this.queue({ leagueId, plan: null });
    return this.flush();
  }

  /**
   * Wartendes sofort speichern, auch was zuletzt gescheitert ist.
   * @returns false, wenn danach noch etwas nicht gespeichert ist.
   */
  async flush(): Promise<boolean> {
    clearTimeout(this.timer);
    while (this.running) {
      await this.running;
    }
    if (this.waiting) {
      const job = this.waiting;
      this.waiting = null;
      this.running = this.write(job);
      await this.running;
    }
    return this.state() !== 'error';
  }

  /** Nicht Gespeichertes vergessen, weil gleich der Stand vom Server gilt. */
  reset(): void {
    clearTimeout(this.timer);
    this.waiting = null;
    this.state.set('idle');
  }

  private queue(job: Job): void {
    clearTimeout(this.timer);
    this.changes++;
    this.waiting = job;
    this.state.set('pending');
  }

  private async write({ leagueId, plan }: Job): Promise<void> {
    this.state.set('saving');
    let failed = false;
    try {
      await firstValueFrom(plan ? this.api.saveDreamTeamPlan(leagueId, plan) : this.api.deleteDreamTeamPlan(leagueId));
    } catch {
      failed = true;
    }
    this.running = null;
    // Kam inzwischen eine neuere Änderung, zählt nur noch die.
    if (!this.waiting) {
      this.waiting = failed ? { leagueId, plan } : null;
      this.state.set(failed ? 'error' : plan ? 'saved' : 'idle');
    }
  }
}
