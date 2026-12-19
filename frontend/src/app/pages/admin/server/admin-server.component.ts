import { Component, computed, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AdminApiService } from '../admin-api.service';
import {
  BytesPipe,
  PercentPipe,
  StateBadge,
  WhenPipe,
  describeError,
  formatBytes,
  formatCount,
  formatLoad,
  formatPercent,
  formatUptime,
  formatWhen,
} from '../admin-format';
import { AdminLoadErrorComponent } from '../admin-load-error.component';
import { AdminServer, ServerHistoryPoint, ServerLevel, ServerService } from '../admin-models';
import { refreshWhileVisible } from '../admin-refresh';
import { AdminHistoryChartComponent, HistorySeries } from './admin-history-chart.component';
import { buildAxis } from './history-axis';

interface ServerTile {
  label: string;
  value: string;
  badge: StateBadge | null;
  /** Füllstand für den Balken; null, wo es keine Obergrenze gibt. */
  percent: number | null;
  css: string;
  notes: string[];
}

interface HistoryChart {
  label: string;
  unit: 'percent' | 'rate';
  series: HistorySeries[];
}

const REFRESH_MS = 10_000;

const RANGES = [
  { hours: 1, label: '1 Stunde' },
  { hours: 24, label: '24 Stunden' },
  { hours: 168, label: '7 Tage' },
  { hours: 336, label: '14 Tage' },
];

const LEVELS: Record<ServerLevel, { badge: StateBadge; css: string }> = {
  Ok: { badge: { text: 'ok', css: 'badge-good' }, css: 'meter-ok' },
  Warning: { badge: { text: 'hoch', css: 'badge-warning' }, css: 'meter-warning' },
  Critical: { badge: { text: 'kritisch', css: 'badge-critical' }, css: 'meter-critical' },
};

const SERVICE_STATES: Record<ServerService['state'], StateBadge> = {
  Active: { text: 'läuft', css: 'badge-good' },
  Inactive: { text: 'gestoppt', css: 'badge-serious' },
  Failed: { text: 'abgestürzt', css: 'badge-critical' },
  Unknown: { text: 'unbekannt', css: 'badge-neutral' },
};

function levelTile(label: string, percent: number, level: ServerLevel, notes: string[]): ServerTile {
  return { label, value: formatPercent(percent), percent, ...LEVELS[level], notes };
}

/** Auslastung des Servers: jetzt, im Verlauf und je Dienst. Lädt still nach, solange die Seite zu sehen ist. */
@Component({
  selector: 'app-admin-server',
  imports: [AdminHistoryChartComponent, AdminLoadErrorComponent, BytesPipe, PercentPipe, RouterLink, WhenPipe],
  templateUrl: './admin-server.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['../admin-shared.css', './admin-server.component.css'],
})
export class AdminServerComponent {
  private readonly api = inject(AdminApiService);

  protected readonly ranges = RANGES;
  protected readonly serviceStates = SERVICE_STATES;

  protected readonly hours = signal(24);
  protected readonly error = signal<string | null>(null);
  protected readonly tableOpen = signal(false);

  /** Mit dem Zeitraum, für den geladen wurde: Bis der neue da ist, bleibt der bisherige Verlauf stehen. */
  private readonly loaded = signal<{ server: AdminServer; hours: number } | null>(null);
  protected readonly server = computed(() => this.loaded()?.server ?? null);
  protected readonly now = computed(() => Date.parse(this.server()?.checkedAt ?? '') || Date.now());
  protected readonly switching = computed(() => this.loaded()?.hours !== this.hours());

  protected readonly tiles = computed<ServerTile[]>(() => {
    const server = this.server();
    if (!server) {
      return [];
    }

    const { host, now, disks } = server;
    const tiles: ServerTile[] = [];
    if (now) {
      tiles.push(
        levelTile('Prozessor', now.cpuPercent, now.cpuLevel, [
          ...(host ? [formatCount(host.cores, 'Kern', 'Kerne')] : []),
          `Last ${[now.load1, now.load5, now.load15].map(formatLoad).join(' · ')}`,
          'über 1, 5 und 15 Min.',
        ]),
        levelTile('Arbeitsspeicher', (now.memoryUsedBytes / now.memoryTotalBytes) * 100, now.memoryLevel, [
          `${formatBytes(now.memoryUsedBytes)} von ${formatBytes(now.memoryTotalBytes)} belegt`,
          now.swapTotalBytes > 0 ? `Swap ${formatBytes(now.swapUsedBytes)} von ${formatBytes(now.swapTotalBytes)}` : 'kein Swap',
        ]),
      );
    }
    for (const disk of disks) {
      tiles.push(
        levelTile('Festplatte', (disk.usedBytes / disk.totalBytes) * 100, disk.level, [
          `${formatBytes(disk.usedBytes)} von ${formatBytes(disk.totalBytes)} belegt`,
          ...(disks.length > 1 ? [`unter ${disk.mount}`] : []),
        ]),
      );
    }
    if (now) {
      tiles.push({
        label: 'Netzwerk',
        value: `${formatBytes(now.networkReceivedPerSecond + now.networkSentPerSecond)}/s`,
        badge: null,
        percent: null,
        css: '',
        notes: [`${formatBytes(now.networkReceivedPerSecond)}/s empfangen`, `${formatBytes(now.networkSentPerSecond)}/s gesendet`],
      });
    }
    return tiles;
  });

  protected readonly hostLabel = computed(() => {
    const host = this.server()?.host;
    const uptime = host?.startedAt
      ? `Laufzeit ${formatUptime(this.now() - Date.parse(host.startedAt))}, gestartet ${formatWhen(host.startedAt, this.now())}`
      : null;
    return [host?.os, uptime].filter((part) => !!part).join(' · ');
  });

  protected readonly axis = computed(() => {
    const loaded = this.loaded();
    const times = loaded?.server.history.map((point) => Date.parse(point.time)) ?? [];
    return buildAxis(times, this.now(), loaded?.hours ?? 24, loaded?.server.historyStepMinutes ?? 5);
  });

  protected readonly charts = computed<HistoryChart[]>(() => {
    const history = this.server()?.history ?? [];
    const values = (field: Exclude<keyof ServerHistoryPoint, 'time'>) => history.map((point) => point[field]);
    return [
      {
        label: 'Prozessor',
        unit: 'percent',
        series: [
          { label: 'Mittel', css: 'main', values: values('cpuPercent') },
          { label: 'Spitze', css: 'peak', values: values('cpuPeakPercent') },
        ],
      },
      { label: 'Arbeitsspeicher', unit: 'percent', series: [{ label: 'belegt', css: 'main', values: values('memoryPercent') }] },
      {
        label: 'Netzwerk je Sekunde',
        unit: 'rate',
        series: [
          { label: 'empfangen', css: 'main', values: values('networkReceivedPerSecond') },
          { label: 'gesendet', css: 'second', values: values('networkSentPerSecond') },
        ],
      },
      { label: 'Festplatte', unit: 'percent', series: [{ label: 'belegt', css: 'main', values: values('diskPercent') }] },
    ];
  });

  protected readonly newestFirst = computed(() => [...(this.server()?.history ?? [])].reverse());

  constructor() {
    refreshWhileVisible(() => this.load(), REFRESH_MS);
  }

  protected onRangeClick(hours: number): void {
    this.hours.set(hours);
    void this.load();
  }

  protected onTableToggle(event: Event): void {
    this.tableOpen.set((event.target as HTMLDetailsElement).open);
  }

  protected async load(): Promise<void> {
    const hours = this.hours();
    try {
      const server = await this.api.getServer(hours);
      // Inzwischen anderer Zeitraum gewählt: Diese Antwort käme zu spät.
      if (hours === this.hours()) {
        this.loaded.set({ server, hours });
        this.error.set(null);
      }
    } catch (error) {
      console.error('Auslastung konnte nicht geladen werden.', error);
      if (hours === this.hours()) {
        this.error.set(describeError(error));
      }
    }
  }
}
