import { StateBadge } from '../admin-format';
import { AdminJob, JobOutcome } from '../admin-models';

export const OUTCOME_BADGES: Record<JobOutcome, StateBadge> = {
  Succeeded: { text: 'ok', css: 'badge-good' },
  Warning: { text: 'mit Warnung', css: 'badge-warning' },
  Failed: { text: 'fehlgeschlagen', css: 'badge-critical' },
};

const STATE_BADGES: Record<AdminJob['state'], StateBadge> = {
  Ok: OUTCOME_BADGES.Succeeded,
  Warning: OUTCOME_BADGES.Warning,
  Failed: OUTCOME_BADGES.Failed,
  Running: { text: 'läuft gerade', css: 'badge-neutral' },
  Never: { text: 'noch nie gelaufen', css: 'badge-neutral' },
};

/** Läuft ein Job gerade, zählt ein Problem seines letzten Laufs trotzdem noch. */
export function problemOf(job: AdminJob): 'Warning' | 'Failed' | null {
  const state = job.state === 'Running' ? job.lastOutcome : job.state;
  return state === 'Warning' || state === 'Failed' ? state : null;
}

export function badgesOf(job: AdminJob): StateBadge[] {
  const problem = problemOf(job);
  return job.state === 'Running' && problem ? [STATE_BADGES.Running, OUTCOME_BADGES[problem]] : [STATE_BADGES[job.state]];
}
