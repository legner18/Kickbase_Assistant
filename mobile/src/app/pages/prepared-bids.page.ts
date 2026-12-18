import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { RefresherCustomEvent } from '@ionic/angular';
import {
  IonBackButton,
  IonButton,
  IonButtons,
  IonContent,
  IonHeader,
  IonIcon,
  IonItem,
  IonLabel,
  IonList,
  IonNote,
  IonRefresher,
  IonRefresherContent,
  IonSpinner,
  IonTitle,
  IonToolbar,
} from '@ionic/angular';
import { addIcons } from 'ionicons';
import { alertCircle, checkmarkCircle, timeOutline } from 'ionicons/icons';
import { firstValueFrom } from 'rxjs';

import { ApiService } from '../core/api.service';
import { POSITION_LABELS, money, remaining } from '../core/format';
import { LeagueService } from '../core/league.service';
import { detailLinks } from '../core/links';
import type { PricePreset } from '../core/market-actions';
import { ActionDialogs, actionError, euros, marketValuePresets } from '../core/market-actions';
import type { PreparedBid, PreparedBidStatus, PreparedBids } from '../core/models';
import { onRefresh } from '../core/refresh.service';

import { PlayerAvatarComponent } from './player-avatar.component';
import { PriceEditorComponent } from './price-editor.component';

interface SendResultView {
  id: number;
  name: string;
  ok: boolean;
  error: string | null;
}

const STATUS_LABELS: Record<PreparedBidStatus, string> = {
  Prepared: 'vorgemerkt',
  Sent: 'abgeschickt',
  Failed: 'fehlgeschlagen',
};

/**
 * Markt → "Vorgemerkte Gebote": Gebote in Ruhe sammeln, mit Blick auf den Kontostand, und erst
 * nach einer Bestätigung bei Kickbase abgeben. Nichts davon geht automatisch raus.
 */
@Component({
  selector: 'app-prepared-bids',
  template: `
    <ion-header>
      <ion-toolbar>
        <ion-buttons slot="start">
          <ion-back-button defaultHref="/tabs/markt" text=""></ion-back-button>
        </ion-buttons>
        <ion-title>Vorgemerkte Gebote</ion-title>
      </ion-toolbar>
    </ion-header>
    <ion-content>
      <ion-refresher slot="fixed" (ionRefresh)="refresh($event)">
        <ion-refresher-content></ion-refresher-content>
      </ion-refresher>

      @if (loading() && !bids()) {
        <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
      } @else if (!bids()) {
        <div class="state">
          {{ error() }}
          <div><ion-button fill="clear" (click)="reload()">Erneut laden</ion-button></div>
        </div>
      } @else if (bids(); as b) {
        <div class="summary">
          <div>
            <div class="label">Kontostand</div>
            <div class="value num" [class.trend-down]="b.budget.balance < 0">{{ money(b.budget.balance) }}</div>
          </div>
          <div>
            <div class="label">Offene Gebote</div>
            <div class="value num">{{ money(b.budget.openOffersTotal) }}</div>
          </div>
          <div>
            <div class="label">Vorgemerkt</div>
            <div class="value num">{{ b.preparedTotal ? money(b.preparedTotal) : '–' }}</div>
          </div>
          <div>
            <div class="label">Danach</div>
            <div class="value num" [class.trend-down]="!b.withinLimit || b.balanceAfterAll < 0">
              {{ money(b.balanceAfterAll) }}
            </div>
            <div class="small">Grenze {{ money(b.budget.floor) }}</div>
          </div>
        </div>
        @if (!b.withinLimit) {
          <ion-note color="danger" class="warn">
            Gehen alle offenen und vorgemerkten Gebote durch, fällt der Kontostand auf {{ euros(b.balanceAfterAll) }} –
            unter die 33-%-Grenze von {{ euros(b.budget.floor) }}. Kickbase lehnt Gebote ab, die darunter führen.
          </ion-note>
        }

        @if (results(); as list) {
          <div class="section-title">Ergebnis</div>
          <ion-list>
            @for (r of list; track r.id) {
              <ion-item>
                <ion-icon
                  slot="start"
                  [name]="r.ok ? 'checkmark-circle' : 'alert-circle'"
                  [color]="r.ok ? 'success' : 'danger'"
                ></ion-icon>
                <ion-label class="ion-text-wrap">
                  <h3>{{ r.name }}</h3>
                  <p [class.trend-up]="r.ok" [class.trend-down]="!r.ok">
                    {{ r.ok ? 'Gebot abgegeben' : (r.error ?? 'Fehlgeschlagen') }}
                  </p>
                </ion-label>
              </ion-item>
            }
          </ion-list>
          <div class="actions">
            <ion-button size="small" fill="clear" color="medium" (click)="results.set(null)">Ausblenden</ion-button>
          </div>
        }

        @if (b.items.length === 0) {
          <div class="state">
            Noch keine Gebote vorgemerkt. Auf der Seite eines Spielers vom Transfermarkt „Für später vormerken“
            antippen.
          </div>
        } @else {
          @if (sendable().length > 0) {
            <div class="actions">
              <ion-button expand="block" [disabled]="!!busy()" (click)="sendAll()">
                @if (busy() === 'all') {
                  <ion-spinner name="crescent"></ion-spinner>
                } @else {
                  Alle abschicken ({{ sendable().length }} · {{ money(sendableTotal()) }})
                }
              </ion-button>
            </div>
          }

          @for (bid of b.items; track bid.id) {
            <div class="card">
              <ion-item lines="none">
                <app-player-avatar
                  slot="start"
                  [routerLink]="links.player(bid.playerId)"
                  [queryParams]="{ name: bid.playerName }"
                  [playerId]="bid.playerId"
                  [name]="bid.playerName"
                  [position]="bid.position"
                />
                <ion-label class="ion-text-nowrap">
                  <a class="name" [routerLink]="links.player(bid.playerId)" [queryParams]="{ name: bid.playerName }">
                    {{ bid.playerName }}
                  </a>
                  <p>
                    <span class="pill" [class]="posClass(bid.position)">{{ labels[bid.position] ?? '–' }}</span>
                    {{ bid.teamName ?? '–' }} · MW&nbsp;{{ money(bid.marketValue) }}
                  </p>
                  <p>
                    @if (bid.listed) {
                      @if (bid.expiresAt) {
                        <span class="chip" [class.trend-down]="endsSoon(bid.expiresAt)">
                          <ion-icon name="time-outline"></ion-icon>läuft noch {{ left(bid.expiresAt) }}
                        </span>
                      } @else {
                        <span class="chip">auf dem Markt</span>
                      }
                    } @else {
                      <span class="chip trend-down">nicht mehr auf dem Markt</span>
                    }
                    <span class="chip" [class]="statusClass(bid.status)" [class.primary]="bid.status === 'Prepared'">
                      {{ statusLabels[bid.status] }}
                    </span>
                  </p>
                  @if (bid.status === 'Failed' && bid.error) {
                    <p class="trend-down">{{ bid.error }}</p>
                  }
                </ion-label>
                <div slot="end" class="price num">{{ euros(bid.price) }}</div>
              </ion-item>
              @if (editingId() === bid.id) {
                <app-price-editor
                  [initial]="bid.price"
                  label="Gebot in €"
                  submitLabel="Speichern"
                  [presets]="presets(bid)"
                  [balanceBefore]="editBase(b, bid)"
                  [floor]="b.budget.floor"
                  hint="Kontostand danach mit allen offenen und vorgemerkten Geboten."
                  [busy]="!!busy()"
                  (submitted)="updatePrice(bid, $event)"
                  (cancelled)="editingId.set(null)"
                ></app-price-editor>
              } @else {
                <div class="row-actions">
                  <ion-button size="small" fill="clear" [disabled]="!!busy()" (click)="editingId.set(bid.id)"
                    >Preis ändern</ion-button
                  >
                  <ion-button size="small" fill="clear" color="danger" [disabled]="!!busy()" (click)="remove(bid)">
                    @if (busy() === 'delete-' + bid.id) {
                      <ion-spinner name="crescent"></ion-spinner>
                    } @else {
                      Löschen
                    }
                  </ion-button>
                  @if (canSend(bid)) {
                    <ion-button size="small" fill="outline" [disabled]="!!busy()" (click)="sendOne(bid)">
                      @if (busy() === 'send-' + bid.id) {
                        <ion-spinner name="crescent"></ion-spinner>
                      } @else {
                        Abschicken
                      }
                    </ion-button>
                  }
                </div>
              }
            </div>
          }
        }
      }
    </ion-content>
  `,
  styles: `
    .summary {
      display: grid;
      grid-template-columns: repeat(2, 1fr);
      gap: 12px;
      margin: 12px 16px 8px;
      padding: 14px;
      border: 1px solid rgba(255, 255, 255, 0.06);
      border-radius: 14px;
      background:
        linear-gradient(135deg, rgba(var(--ion-color-primary-rgb), 0.16), transparent 60%), var(--ion-card-background);
    }
    .label {
      color: var(--ion-color-medium);
      font-size: 11px;
      font-weight: 500;
      letter-spacing: 0.05em;
      text-transform: uppercase;
    }
    .value {
      margin-top: 2px;
      font-size: 17px;
      font-weight: 700;
    }
    .small {
      color: var(--ion-color-medium);
      font-size: 12px;
    }
    .warn {
      display: block;
      padding: 0 16px 4px;
      font-size: 13px;
      font-weight: 600;
    }
    .actions {
      padding: 8px 16px;
    }
    .card {
      margin: 0 12px 10px;
      overflow: hidden;
      border: 1px solid rgba(255, 255, 255, 0.06);
      border-radius: 14px;
      background: var(--ion-card-background);
    }
    .name {
      display: block;
      overflow: hidden;
      color: var(--ion-color-primary-tint);
      font-size: 16px;
      font-weight: 600;
      text-decoration: none;
      text-overflow: ellipsis;
    }
    p {
      white-space: normal;
    }
    .chip {
      display: inline-flex;
      align-items: center;
      gap: 3px;
      margin: 4px 4px 0 0;
      padding: 0 7px;
      border-radius: 6px;
      background: rgba(255, 255, 255, 0.08);
      font-size: 11px;
      font-weight: 600;
      line-height: 18px;
    }
    .chip.trend-up {
      background: rgba(34, 197, 94, 0.15);
    }
    .chip.trend-down {
      background: rgba(239, 68, 68, 0.15);
    }
    .chip.primary {
      background: rgba(var(--ion-color-primary-rgb), 0.16);
      color: var(--ion-color-primary-tint);
    }
    .price {
      font-weight: 700;
    }
    .row-actions {
      display: flex;
      justify-content: flex-end;
      gap: 4px;
      padding: 4px 8px 6px;
      border-top: 1px solid var(--ion-border-color);
    }
    h3 {
      font-weight: 600 !important;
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
    IonList,
    IonItem,
    IonIcon,
    IonLabel,
    IonNote,
    IonButton,
    IonSpinner,
    PlayerAvatarComponent,
    PriceEditorComponent,
  ],
})
export class PreparedBidsPage {
  private readonly api = inject(ApiService);
  private readonly leagues = inject(LeagueService);
  private readonly dialogs = inject(ActionDialogs);
  protected readonly links = detailLinks();

  protected readonly bids = signal<PreparedBids | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  /** Welche Aktion gerade läuft; solange sind alle Knöpfe gesperrt. */
  protected readonly busy = signal<string | null>(null);
  protected readonly editingId = signal<number | null>(null);
  protected readonly results = signal<SendResultView[] | null>(null);
  /** Neu laden, sobald kein Preis geändert wird und keine Aktion läuft. */
  private readonly missed = signal(false);
  private request = 0;
  /** Nach dem Abschicken: den Markt mit den neuen Geboten neu laden. */
  private readonly refreshOthers = onRefresh(
    () => {
      if (this.editingId() !== null || this.busy()) {
        this.missed.set(true);
      } else {
        void this.reload();
      }
    },
    { whenVisible: true },
  );

  /** Was "Alle abschicken" abgibt: noch nicht abgeschickt und der Spieler steht noch auf dem Markt. */
  protected readonly sendable = computed(() => (this.bids()?.items ?? []).filter((bid) => this.canSend(bid)));
  protected readonly sendableTotal = computed(() => this.sendable().reduce((sum, bid) => sum + bid.price, 0));

  protected readonly labels = POSITION_LABELS;
  protected readonly statusLabels = STATUS_LABELS;
  protected readonly money = money;
  protected readonly euros = euros;
  protected readonly left = remaining;

  constructor() {
    addIcons({ alertCircle, checkmarkCircle, timeOutline });
    effect(() => {
      const leagueId = this.leagues.selectedId();
      untracked(() => {
        this.bids.set(null);
        this.results.set(null);
        this.editingId.set(null);
        void this.load(leagueId);
      });
    });
    effect(() => {
      if (this.missed() && this.editingId() === null && !this.busy()) {
        untracked(() => void this.reload());
      }
    });
  }

  protected reload(): Promise<void> {
    return this.load(this.leagues.selectedId());
  }

  private async load(leagueId: string | null): Promise<void> {
    this.missed.set(false);
    if (!leagueId) {
      return;
    }
    const current = ++this.request;
    this.loading.set(true);
    try {
      const bids = await firstValueFrom(this.api.getPreparedBids(leagueId));
      if (current === this.request) {
        this.bids.set(bids);
        this.error.set(null);
        // Das Gebot mit offenem Betragsfeld kann weg sein, z. B. auf einem anderen Gerät gelöscht.
        if (!bids.items.some((bid) => bid.id === this.editingId())) {
          this.editingId.set(null);
        }
      }
    } catch (error) {
      if (current === this.request) {
        this.error.set(actionError(error, 'Vorgemerkte Gebote konnten nicht geladen werden.'));
      }
    } finally {
      if (current === this.request) {
        this.loading.set(false);
      }
    }
  }

  /** Stand aus der Antwort einer Aktion übernehmen; eine noch laufende Abfrage von vorher zählt nicht mehr. */
  private apply(leagueId: string, bids: PreparedBids): void {
    if (leagueId !== this.leagues.selectedId()) {
      return;
    }
    this.request++;
    this.bids.set(bids);
    this.error.set(null);
    this.loading.set(false);
  }

  protected async refresh(event: RefresherCustomEvent): Promise<void> {
    await this.reload();
    await event.target.complete();
  }

  protected canSend(bid: PreparedBid): boolean {
    return bid.status !== 'Sent' && bid.listed;
  }

  protected statusClass(status: PreparedBidStatus): string {
    return status === 'Sent' ? 'trend-up' : status === 'Failed' ? 'trend-down' : '';
  }

  /** Farbe der Position (global.scss), unbekannte grau. */
  protected posClass(position: number): string {
    return `pos-${POSITION_LABELS[position] ? position : 0}`;
  }

  /** Weniger als eine Stunde übrig: Zeit rot. */
  protected endsSoon(iso: string): boolean {
    return new Date(iso).getTime() - Date.now() < 3_600_000;
  }

  protected presets(bid: PreparedBid): PricePreset[] {
    return marketValuePresets(bid.marketValue, [{ label: 'Bisher', value: bid.price }]);
  }

  /**
   * Kontostand, von dem der neue Preis abgeht: nach allen offenen und vorgemerkten Geboten, aber
   * ohne den bisherigen Preis dieses Gebots (ein abgeschicktes steckt schon in den offenen).
   */
  protected editBase(b: PreparedBids, bid: PreparedBid): number {
    return b.balanceAfterAll + (bid.status === 'Sent' ? 0 : bid.price);
  }

  protected async updatePrice(bid: PreparedBid, price: number): Promise<void> {
    const ok = await this.dialogs.confirm(
      'Preis ändern?',
      `Vorgemerktes Gebot für ${bid.playerName} von ${euros(bid.price)} auf ${euros(price)} ändern?`,
      'Speichern',
    );
    if (ok) {
      await this.write(
        `edit-${bid.id}`,
        (leagueId) => this.api.updatePreparedBid(leagueId, bid.id, price),
        'Preis geändert.',
      );
    }
  }

  protected async remove(bid: PreparedBid): Promise<void> {
    const ok = await this.dialogs.confirm(
      'Löschen?',
      `Vorgemerktes Gebot über ${euros(bid.price)} für ${bid.playerName} löschen? Bei Kickbase ändert sich dadurch nichts.`,
      'Löschen',
      true,
    );
    if (ok) {
      await this.write(`delete-${bid.id}`, (leagueId) => this.api.deletePreparedBid(leagueId, bid.id), 'Gelöscht.');
    }
  }

  protected async sendOne(bid: PreparedBid): Promise<void> {
    const after = (this.bids()?.budget.balanceAfterOffers ?? 0) - bid.price;
    const ok = await this.dialogs.confirm(
      'Gebot abgeben?',
      `Gebot über ${euros(bid.price)} für ${bid.playerName} jetzt bei Kickbase abgeben? Kontostand danach: ${euros(after)}.`,
      'Abschicken',
    );
    if (ok) {
      await this.send(`send-${bid.id}`, [bid]);
    }
  }

  protected async sendAll(): Promise<void> {
    const list = this.sendable();
    const b = this.bids();
    if (list.length === 0 || !b) {
      return;
    }
    const total = this.sendableTotal();
    const after = b.budget.balanceAfterOffers - total;
    const names = list.map((bid) => `${bid.playerName} (${euros(bid.price)})`).join(', ');
    const warning =
      after < b.budget.floor ? ' Achtung: Das liegt unter der 33-%-Grenze, einzelne Gebote werden abgelehnt.' : '';
    const ok = await this.dialogs.confirm(
      'Alle abschicken?',
      `${list.length} ${list.length === 1 ? 'Gebot' : 'Gebote'} über zusammen ${euros(total)} jetzt bei Kickbase abgeben: ${names}. ` +
        `Kontostand danach: ${euros(after)}.${warning}`,
      'Alle abschicken',
    );
    if (ok) {
      await this.send('all', list);
    }
  }

  /** Abschicken und je Gebot zeigen, was geklappt hat. */
  private async send(key: string, list: PreparedBid[]): Promise<void> {
    const leagueId = this.leagues.selectedId();
    if (!leagueId || this.busy()) {
      return;
    }
    this.busy.set(key);
    this.missed.set(false); // die Antwort zeigt alles bis hierhin; was ab jetzt gemeldet wird, vielleicht nicht
    try {
      const response = await firstValueFrom(
        this.api.sendPreparedBids(
          leagueId,
          list.map((bid) => bid.id),
        ),
      );
      const names = new Map(list.map((bid) => [bid.id, bid.playerName]));
      this.apply(leagueId, response.bids);
      this.refreshOthers();
      this.editingId.set(null);
      this.results.set(
        response.results.map((r) => ({ id: r.id, name: names.get(r.id) ?? `Gebot ${r.id}`, ok: r.ok, error: r.error })),
      );
      const failed = response.results.filter((r) => !r.ok).length;
      await this.dialogs.toast(
        failed === 0
          ? `${response.results.length} ${response.results.length === 1 ? 'Gebot' : 'Gebote'} abgegeben.`
          : `${failed} von ${response.results.length} fehlgeschlagen.`,
        failed === 0 ? 'success' : 'warning',
      );
    } catch (error) {
      this.missed.set(true); // ein Teil kann schon abgeschickt sein
      await this.dialogs.error(error, 'Abschicken hat nicht geklappt.');
    } finally {
      this.busy.set(null);
    }
  }

  private async write(
    key: string,
    call: (leagueId: string) => ReturnType<ApiService['getPreparedBids']>,
    success: string,
  ): Promise<void> {
    const leagueId = this.leagues.selectedId();
    if (!leagueId || this.busy()) {
      return;
    }
    this.busy.set(key);
    this.missed.set(false);
    try {
      this.apply(leagueId, await firstValueFrom(call(leagueId)));
      this.editingId.set(null);
      await this.dialogs.toast(success, 'success');
    } catch (error) {
      this.missed.set(true); // z. B. auf einem anderen Gerät schon gelöscht
      await this.dialogs.error(error);
    } finally {
      this.busy.set(null);
    }
  }
}
