import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { AdminApiService } from '../admin-api.service';
import { DurationPipe, StateBadge, WhenPipe, describeError, formatCount } from '../admin-format';
import { AdminLoadErrorComponent } from '../admin-load-error.component';
import { AdminJob, AdminJobsOverview, KickbaseHealth } from '../admin-models';
import { refreshWhileVisible } from '../admin-refresh';
import { AdminCallsChartComponent } from './admin-calls-chart.component';
import { AdminJobRunsComponent } from './admin-job-runs.component';
import { badgesOf, problemOf } from './job-badges';

const REFRESH_MS = 30_000;

const WORKER_STATES: Record<AdminJobsOverview['worker']['state'], StateBadge> = {
  Running: { text: 'läuft', css: 'good' },
  Silent: { text: 'meldet sich nicht', css: 'bad' },
  Unknown: { text: 'unbekannt', css: '' },
};

const KICKBASE_STATES: Record<KickbaseHealth['state'], StateBadge> = {
  Ok: { text: 'antwortet', css: 'good' },
  Failing: { text: 'liefert Fehler', css: 'warn' },
  Blocked: { text: 'blockt uns', css: 'bad' },
  Unknown: { text: 'noch keine Aufrufe', css: '' },
};

/** Worker, Kickbase und alle Jobs. Lädt still nach, solange die Seite zu sehen ist. */
@Component({
  selector: 'app-admin-jobs',
  imports: [AdminCallsChartComponent, AdminJobRunsComponent, AdminLoadErrorComponent, DecimalPipe, DurationPipe, WhenPipe],
  templateUrl: './admin-jobs.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['../admin-shared.css', './admin-jobs.component.css'],
})
export class AdminJobsComponent {
  private readonly api = inject(AdminApiService);

  protected readonly overview = signal<AdminJobsOverview | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly loadedAt = signal(0);
  protected readonly openJobs = signal<ReadonlySet<string>>(new Set());

  protected readonly worker = computed(() => {
    const worker = this.overview()?.worker;
    return worker ? { ...worker, ...WORKER_STATES[worker.state] } : null;
  });

  protected readonly kickbase = computed(() => {
    const kickbase = this.overview()?.kickbase;
    if (!kickbase) {
      return null;
    }
    const sum = (field: 'calls' | 'failed' | 'blocked') => kickbase.hours.reduce((total, hour) => total + hour[field], 0);
    return {
      ...kickbase,
      ...KICKBASE_STATES[kickbase.state],
      paused: kickbase.livePausedUntil !== null && Date.parse(kickbase.livePausedUntil) > this.loadedAt(),
      calls: sum('calls'),
      failed: sum('failed'),
      blocked: sum('blocked'),
      callsThisHour: kickbase.hours.at(-1)?.calls ?? 0,
    };
  });

  protected readonly jobs = computed(() =>
    (this.overview()?.jobs ?? []).map((job) => ({
      ...job,
      problem: problemOf(job),
      badges: badgesOf(job),
      open: this.openJobs().has(job.name),
      // Ändert sich mit jedem Lauf, damit aufgeklappte Läufe mitkommen.
      version: `${job.lastStartedAt}|${job.lastDurationMs}|${job.lastOutcome}`,
    })),
  );

  protected readonly problemSummary = computed(() => {
    const problems = this.jobs().filter((job) => job.problem);
    return problems.length > 0
      ? `${formatCount(problems.length, 'Job mit Problem', 'Jobs mit Problemen')}: ${problems.map((job) => job.label).join(', ')}`
      : null;
  });

  constructor() {
    refreshWhileVisible(() => this.load(), REFRESH_MS);
  }

  protected onJobClick(job: AdminJob): void {
    this.openJobs.update((open) => {
      const next = new Set(open);
      if (!next.delete(job.name)) {
        next.add(job.name);
      }
      return next;
    });
  }

  protected async load(): Promise<void> {
    try {
      const overview = await this.api.getJobs();
      this.loadedAt.set(Date.now());
      this.overview.set(overview);
      this.error.set(null);
    } catch (error) {
      console.error('Läufe konnten nicht geladen werden.', error);
      this.error.set(describeError(error));
    }
  }
}
