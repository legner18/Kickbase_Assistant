import { Component, OnInit, computed, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { AdminApiService } from '../admin-api.service';
import { StateBadge, WhenPipe, describeError } from '../admin-format';
import { AdminLoadErrorComponent } from '../admin-load-error.component';
import { AdminDataOverview, DataItem } from '../admin-models';
import { AdminDataTableComponent, DataGroup } from './admin-data-table.component';

interface DataCard {
  id: string;
  title: string;
  note: string | null;
  status: StateBadge | null;
  hasIssues: boolean;
  groups: DataGroup[];
}

interface DataSection {
  title: string;
  hint: string;
  cards: DataCard[];
}

function isIssue(item: DataItem): boolean {
  return item.state === 'Missing' || item.state === 'Stale';
}

function issueText(items: DataItem[]): string | null {
  const missing = items.filter((item) => item.state === 'Missing').length;
  const stale = items.filter((item) => item.state === 'Stale').length;
  const parts = [missing > 0 ? `${missing} ${missing === 1 ? 'fehlt' : 'fehlen'}` : null, stale > 0 ? `${stale} veraltet` : null];
  return parts.filter((part) => part !== null).join(' · ') || null;
}

function statusOf(items: DataItem[]): StateBadge | null {
  const issues = issueText(items);
  if (issues) {
    return { text: issues, css: items.some((item) => item.state === 'Missing') ? 'badge-critical' : 'badge-warning' };
  }
  return items.some((item) => item.state === 'Ok') ? { text: 'aktuell', css: 'badge-good' } : null;
}

@Component({
  selector: 'app-admin-data',
  imports: [AdminDataTableComponent, AdminLoadErrorComponent, WhenPipe],
  templateUrl: './admin-data.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['../admin-shared.css', './admin-data.component.css'],
})
export class AdminDataComponent implements OnInit {
  private readonly api = inject(AdminApiService);

  protected readonly overview = signal<AdminDataOverview | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly loading = signal(false);
  protected readonly onlyIssues = signal(false);

  protected readonly now = computed(() => Date.parse(this.overview()?.checkedAt ?? '') || Date.now());

  private readonly sections = computed<DataSection[]>(() => {
    const overview = this.overview();
    if (!overview) {
      return [];
    }

    return [
      {
        title: 'Je Benutzer',
        hint: 'Gehört nur diesem Konto und wird mit seinem Kickbase-Login geladen.',
        cards: overview.users.map((user) =>
          this.toCard(user.id, user.name, user.note, [
            { key: 'own', title: user.leagues.length > 0 ? 'Eigene Daten' : null, items: user.items },
            ...user.leagues.map((league) => ({ key: league.id, title: leagueTitle(league), items: league.items })),
          ]),
        ),
      },
      {
        title: 'Daten der Ligen',
        hint: 'Gemeinsam für alle Mitglieder einer Liga.',
        cards: overview.leagues.map((league) =>
          this.toCard(league.id, leagueTitle(league), `Mitglieder: ${league.members.join(', ') || 'keine'}`, [
            { key: league.id, title: null, items: league.items },
          ]),
        ),
      },
      {
        title: 'Für alle gleich',
        hint: 'Spieler, Spielplan und News hängen an keinem Konto.',
        cards: [this.toCard('shared', 'Gemeinsame Daten', null, [{ key: 'shared', title: null, items: overview.shared }])],
      },
    ];
  });

  protected readonly visibleSections = computed<DataSection[]>(() => {
    if (!this.onlyIssues()) {
      return this.sections().filter((section) => section.cards.length > 0);
    }
    return this.sections()
      .map((section) => ({
        ...section,
        cards: section.cards
          .filter((card) => card.hasIssues)
          .map((card) => ({
            ...card,
            groups: card.groups
              .map((group) => ({ ...group, items: group.items.filter(isIssue) }))
              .filter((group) => group.items.length > 0),
          })),
      }))
      .filter((section) => section.cards.length > 0);
  });

  protected readonly issues = computed(() =>
    issueText(this.sections().flatMap((section) => section.cards.flatMap((card) => card.groups.flatMap((group) => group.items)))),
  );

  ngOnInit(): void {
    void this.load();
  }

  protected async load(): Promise<void> {
    this.loading.set(true);
    this.loadError.set(null);
    try {
      this.overview.set(await this.api.getData());
    } catch (error) {
      console.error('Datenstand konnte nicht geladen werden.', error);
      this.loadError.set(describeError(error));
    } finally {
      this.loading.set(false);
    }
  }

  protected onOnlyIssuesChange(event: Event): void {
    this.onlyIssues.set((event.target as HTMLInputElement).checked);
  }

  private toCard(id: string, title: string, note: string | null, groups: DataGroup[]): DataCard {
    const items = groups.flatMap((group) => group.items);
    return {
      id,
      title,
      note,
      status: statusOf(items),
      hasIssues: items.some(isIssue),
      groups: groups.filter((group) => group.items.length > 0),
    };
  }
}

function leagueTitle(league: { name: string; isActive: boolean }): string {
  return league.isActive ? league.name : `${league.name} (archiviert)`;
}
