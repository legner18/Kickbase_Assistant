import { Component, effect, inject, input, signal, untracked, ChangeDetectionStrategy } from '@angular/core';
import { AdminApiService } from '../admin-api.service';
import { describeError, formatDuration, formatWhen } from '../admin-format';
import { AdminJobRun } from '../admin-models';
import { OUTCOME_BADGES } from './job-badges';

/** Die letzten Läufe eines Jobs. Lädt still neu, sobald sich `version` ändert. */
@Component({
  selector: 'app-admin-job-runs',
  template: `
    @if (runs(); as list) {
      @if (list.length === 0) {
        <p>Noch keine Läufe aufgezeichnet.</p>
      } @else {
        <ul tabindex="0" aria-label="Letzte Läufe">
          @for (run of list; track run.id) {
            <li>
              <span>{{ startedLabel(run) }}</span>
              <span>
                <span class="badge" [class]="badges[run.outcome].css">{{ badges[run.outcome].text }}</span>
              </span>
              <span class="wide muted">{{ durationLabel(run) }}</span>
              @if (run.message) {
                <span class="wide message">{{ run.message }}</span>
              }
            </li>
          }
        </ul>
      }
    } @else if (error()) {
      <p role="alert">{{ error() }}</p>
    } @else {
      <div class="skeleton" style="height: 120px"></div>
    }
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `
    :host {
      display: block;
      margin-top: 0.4rem;
      padding: 0.25rem 0.75rem;
      border-radius: var(--radius);
      background: var(--surface-inset);
      font-size: 0.875rem;
    }

    ul {
      max-height: 24rem;
      margin: 0;
      padding: 0;
      overflow-y: auto;
      list-style: none;
    }

    li {
      display: grid;
      grid-template-columns: 9.5rem 8rem 10rem minmax(0, 1fr);
      gap: 0.25rem 0.9rem;
      padding: 0.55rem 0;
      font-variant-numeric: tabular-nums;
    }

    li + li {
      border-top: 1px solid var(--gridline);
    }

    .message {
      white-space: pre-line;
      overflow-wrap: anywhere;
      color: var(--text-secondary);
    }

    p {
      margin: 0.6rem 0;
      color: var(--text-secondary);
    }

    .skeleton {
      margin: 0.5rem 0;
    }

    /* Ohne Meldung darf die Dauer den freien Platz nutzen. */
    .wide:last-child {
      grid-column: 3 / -1;
    }

    @media (max-width: 900px) {
      li {
        grid-template-columns: minmax(0, 1fr) auto;
      }

      .wide,
      .wide:last-child {
        grid-column: 1 / -1;
      }
    }
  `,
})
export class AdminJobRunsComponent {
  readonly jobName = input.required<string>();
  readonly version = input.required<string>();

  private readonly api = inject(AdminApiService);

  protected readonly badges = OUTCOME_BADGES;
  protected readonly runs = signal<AdminJobRun[] | null>(null);
  protected readonly error = signal<string | null>(null);

  constructor() {
    effect(() => {
      const name = this.jobName();
      this.version();
      untracked(() => void this.load(name));
    });
  }

  /** Zusammengefasste Läufe liegen immer in derselben Stunde, deshalb reicht am Ende die Uhrzeit. */
  protected startedLabel(run: AdminJobRun): string {
    const now = Date.now();
    const first = formatWhen(run.startedAt, now);
    const last = formatWhen(run.lastStartedAt, now);
    return first === last ? first : `${first}–${last.split(' ')[1]}`;
  }

  protected durationLabel(run: AdminJobRun): string {
    const duration = formatDuration(run.durationMs);
    if (run.runCount === 1) {
      return duration;
    }
    const longest = run.maxDurationMs > run.durationMs ? `, höchstens ${formatDuration(run.maxDurationMs)}` : '';
    return `${run.runCount} Läufe, zuletzt ${duration}${longest}`;
  }

  private async load(name: string): Promise<void> {
    try {
      this.runs.set(await this.api.getJobRuns(name));
    } catch (error) {
      console.error('Läufe konnten nicht geladen werden.', error);
      this.error.set(describeError(error));
    }
  }
}
