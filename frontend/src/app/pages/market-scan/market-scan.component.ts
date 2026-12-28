import { DecimalPipe } from '@angular/common';
import { Component, OnDestroy, OnInit, computed, effect, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { Router } from '@angular/router';
import { ApiService } from '../../core/api.service';
import { LeagueContextService } from '../../core/league-context.service';
import { LiveHubService } from '../../core/live-hub.service';
import { LiveTransferActivity, MarketScanEntry, POSITION_LABELS } from '../../core/models';

type SortKey = 'playerName' | 'price' | 'expiresAt' | 'dayChangePercent' | 'marketValueChangePercent' | 'expectedPoints' | 'overallScore';
const MAX_RECENT_ACTIVITY = 10;

@Component({
  selector: 'app-market-scan',
  imports: [DecimalPipe],
  templateUrl: './market-scan.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './market-scan.component.css',
})
export class MarketScanComponent implements OnInit, OnDestroy {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  readonly leagueContext = inject(LeagueContextService);
  readonly liveHub = inject(LiveHubService);

  readonly entries = signal<MarketScanEntry[]>([]);
  readonly loading = signal(true);
  readonly sortKey = signal<SortKey>('overallScore');
  readonly sortDesc = signal(true);
  readonly positionLabels = POSITION_LABELS;
  readonly recentActivity = signal<LiveTransferActivity[]>([]);

  readonly sorted = computed(() => {
    const key = this.sortKey();
    const dir = this.sortDesc() ? -1 : 1;
    return [...this.entries()].sort((a, b) => {
      // Angebote von Managern laufen nicht ab - bei der Ablaufzeit stehen sie deshalb in beiden
      // Richtungen am Ende.
      if (key === 'expiresAt') {
        const byOwner = Number(!!a.ownerManagerName) - Number(!!b.ownerManagerName);
        if (byOwner !== 0) return byOwner;
      }
      const av = sortValue(a, key) ?? -Infinity;
      const bv = sortValue(b, key) ?? -Infinity;
      if (typeof av === 'string' || typeof bv === 'string') {
        return dir * String(av).localeCompare(String(bv));
      }
      return dir * ((av as number) - (bv as number));
    });
  });

  /**
   * Trennlinien wie in der Kickbase-App, je Spieler der Text über seiner Zeile: "Marktwert-Update" trennt
   * die Angebote, die vor 22 Uhr enden, von denen danach. Nur mit den bald endenden zuerst.
   */
  readonly dividers = computed(() => {
    const texts = new Map<string, string>();
    if (this.sortKey() !== 'expiresAt' || this.sortDesc()) return texts;
    let above: string | null = null;
    for (const entry of this.sorted()) {
      const text = entry.ownerManagerName ? 'Von Managern angeboten' : updateText(entry.lastValueUpdateAt);
      if (text && text !== above) texts.set(entry.playerId, text);
      above = text;
    }
    return texts;
  });

  constructor() {
    this.leagueContext.ensureLoaded();

    effect(() => {
      const leagueId = this.leagueContext.selectedLeagueId();
      if (leagueId) {
        this.load(leagueId);
      }
    });

    // Live-Markt-Updates (LiveMarketJob, alle 60s, nur bei echten Änderungen): Angebots-Änderungen
    // lösen einen schlichten Re-Fetch aus (die Server-Diff-Logik verhindert bereits unnötige
    // Pushes, ein erneutes GET ist hier einfacher als serverseitige Deltas im Frontend nachzubauen).
    // Transfer-Aktivität wird direkt aus dem Push in eine kleine rollierende Liste übernommen, da es
    // dafür keinen REST-Endpoint gibt (rein transient, wie die Live-Punkte-Seite).
    effect(() => {
      const update = this.liveHub.lastMarketUpdate();
      const leagueId = this.leagueContext.selectedLeagueId();
      if (!update || update.leagueId !== leagueId) {
        return;
      }

      if (update.kind === 'listings') {
        this.load(leagueId);
      } else {
        this.recentActivity.update((current) => [...update.transfers, ...current].slice(0, MAX_RECENT_ACTIVITY));
      }
    });
  }

  ngOnInit(): void {
    this.liveHub.connect();
  }

  ngOnDestroy(): void {
    this.liveHub.disconnect();
  }

  load(leagueId: string): void {
    this.loading.set(true);
    this.api.getMarketScan(leagueId).subscribe((entries) => {
      this.entries.set(entries);
      this.loading.set(false);
    });
  }

  refresh(): void {
    const leagueId = this.leagueContext.selectedLeagueId();
    if (leagueId) {
      this.load(leagueId);
    }
  }

  openPlayer(playerId: string): void {
    this.router.navigate(['/spieler', playerId]);
  }

  setSort(key: SortKey): void {
    if (this.sortKey() === key) {
      this.sortDesc.update((d) => !d);
    } else {
      this.sortKey.set(key);
      // Ablaufzeit startet mit den am frühesten endenden Angeboten, alles andere absteigend.
      this.sortDesc.set(key !== 'expiresAt');
    }
  }

  // Fixed status hexes (same light/dark per the palette) - returned as real hex, not var(),
  // so callers can append an alpha suffix for badge backgrounds.
  scoreColor(score: number): string {
    if (score >= 65) return '#0ca30c';
    if (score >= 40) return '#fab219';
    return '#d03b3b';
  }

  expiresInLabel(iso: string | null): string {
    if (!iso) return 'läuft nicht ab';
    const diffMs = new Date(iso).getTime() - Date.now();
    if (diffMs <= 0) return 'abgelaufen';
    const hours = Math.round(diffMs / 3_600_000);
    if (hours < 1) return '< 1 Std.';
    if (hours < 24) return `${hours} Std.`;
    return `${Math.round(hours / 24)} Tage`;
  }
}

function sortValue(entry: MarketScanEntry, key: SortKey): string | number | null | undefined {
  return key === 'expectedPoints' ? entry.forecast?.expectedPoints : entry[key];
}

/** Null auch, wenn das Update inzwischen vorbei ist, z. B. in einer Liste von kurz vor 22 Uhr. */
function updateText(updateAt: string | null): string | null {
  if (!updateAt || new Date(updateAt).getTime() <= Date.now()) return null;
  const time = new Date(updateAt).toLocaleString('de-DE', { weekday: 'short', hour: '2-digit', minute: '2-digit' });
  return `Marktwert-Update · ${time} Uhr`;
}
