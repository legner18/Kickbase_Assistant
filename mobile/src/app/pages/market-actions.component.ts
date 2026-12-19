import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IonButton, IonItem, IonLabel, IonList, IonNote, IonSpinner } from '@ionic/angular';
import { firstValueFrom } from 'rxjs';

import { ApiService } from '../core/api.service';
import { money, remaining } from '../core/format';
import { LeagueService } from '../core/league.service';
import type { MarketAction, PricePreset } from '../core/market-actions';
import {
  ActionDialogs,
  acceptOffer,
  actionError,
  declineOffer,
  euros,
  marketValuePresets,
  sellToKickbase,
} from '../core/market-actions';
import type { MarketPlayerState, PlayerLeagueDetails } from '../core/models';
import { onRefresh } from '../core/refresh.service';

import { OfferListComponent } from './offer-list.component';
import { PriceEditorComponent } from './price-editor.component';

type Editor = 'bid' | 'prepare' | 'list';

/**
 * Karte "Transfermarkt" auf der Spielerseite: Live-Stand von Kickbase und die Aktionen dazu
 * (bieten, vormerken, anbieten, Gebote annehmen, an Kickbase verkaufen). Jede Aktion erst nach einer
 * Bestätigung.
 */
@Component({
  selector: 'app-market-actions',
  template: `
    <div class="section-title">Transfermarkt</div>

    @if (loading() && !state()) {
      <div class="small-state"><ion-spinner name="crescent"></ion-spinner></div>
    } @else if (!state()) {
      @if (fallback(); as listing) {
        <ion-list>
          <ion-item>
            <ion-label>
              <h3 class="num price">{{ money(listing.price) }}</h3>
              <p>
                {{ listing.expiresAt ? 'läuft noch ' + left(listing.expiresAt) : 'läuft nicht ab' }}
                @if (listing.offerCount > 0) {
                  · {{ listing.offerCount }} {{ listing.offerCount === 1 ? 'Gebot' : 'Gebote' }}
                }
              </p>
            </ion-label>
          </ion-item>
        </ion-list>
      }
      <div class="error">
        <ion-note color="danger">{{ error() }}</ion-note>
        <ion-button size="small" fill="clear" (click)="reload()">Erneut laden</ion-button>
      </div>
    } @else if (state(); as s) {
      <ion-list>
        @if (s.listed) {
          <ion-item>
            <ion-label>
              <h3 class="num price">{{ s.isMine ? 'Dein Angebot: ' : '' }}{{ euros(s.askingPrice ?? 0) }}</h3>
              <p>
                @if (s.expiresAt) {
                  läuft noch {{ left(s.expiresAt) }} ·
                }
                {{ s.offerCount }} {{ s.offerCount === 1 ? 'Gebot' : 'Gebote' }}
                @if (!s.isMine) {
                  · von {{ s.sellerName ?? 'Kickbase' }}
                }
              </p>
              <p>Marktwert {{ money(s.marketValue) }}</p>
            </ion-label>
          </ion-item>
          @if (s.myOffer; as offer) {
            <ion-item>
              <ion-label>
                <p>Dein Gebot</p>
                <h3 class="num mine">{{ euros(offer.price) }}</h3>
              </ion-label>
            </ion-item>
          }
        } @else {
          <ion-item>
            <ion-label class="ion-text-wrap">
              <h3>{{ s.isMine ? 'Nicht angeboten' : 'Steht nicht auf dem Transfermarkt' }}</h3>
              <p>Marktwert {{ money(s.marketValue) }}</p>
            </ion-label>
          </ion-item>
        }
        <ion-item lines="none">
          <ion-label class="ion-text-wrap">
            <p class="budget">
              Kontostand&nbsp;<span class="num" [class.trend-down]="s.budget.balance < 0">{{
                money(s.budget.balance)
              }}</span>
              @if (s.budget.openOffersTotal > 0) {
                · nach offenen Geboten&nbsp;<span class="num" [class.trend-down]="s.budget.balanceAfterOffers < 0">{{
                  money(s.budget.balanceAfterOffers)
                }}</span>
              }
              · Grenze&nbsp;<span class="num">{{ money(s.budget.floor) }}</span>
            </p>
          </ion-label>
        </ion-item>
      </ion-list>

      @if (s.isMine) {
        <div class="section-title">Gebote auf deinen Spieler</div>
        <ion-list>
          <app-offer-list
            [marketValue]="s.marketValue"
            [offers]="s.incomingOffers"
            [disabled]="!!busy()"
            (accept)="run('accept', acceptOffer(s, $event))"
            (decline)="run('decline', declineOffer(s, $event))"
            (sell)="run('sell', sellToKickbase(s))"
          />
        </ion-list>
      }

      @if (editor(); as kind) {
        <app-price-editor
          [initial]="editorInitial()"
          [label]="kind === 'list' ? 'Preis in €' : 'Gebot in €'"
          [submitLabel]="
            kind === 'bid' ? (s.myOffer ? 'Gebot ändern' : 'Bieten') : kind === 'list' ? 'Anbieten' : 'Vormerken'
          "
          [presets]="editorPresets()"
          [balanceBefore]="kind === 'list' ? null : bidBase()"
          [floor]="kind === 'list' ? null : s.budget.floor"
          [blockBelowFloor]="kind === 'bid'"
          [hint]="kind === 'prepare' ? 'Andere vorgemerkte Gebote sind hier nicht eingerechnet.' : null"
          [busy]="!!busy()"
          (submitted)="submit(kind, s, $event)"
          (cancelled)="editor.set(null)"
        ></app-price-editor>
      } @else {
        <div class="actions">
          @if (!s.isMine && s.listed) {
            <ion-button [disabled]="!!busy()" (click)="editor.set('bid')">{{
              s.myOffer ? 'Gebot ändern' : 'Bieten'
            }}</ion-button>
            @if (s.myOffer) {
              <ion-button fill="outline" color="danger" [disabled]="!!busy()" (click)="withdraw(s)">
                @if (busy() === 'withdraw') {
                  <ion-spinner name="crescent"></ion-spinner>
                } @else {
                  Gebot zurückziehen
                }
              </ion-button>
            }
            <ion-button fill="outline" [disabled]="!!busy()" (click)="editor.set('prepare')"
              >Für später vormerken</ion-button
            >
          }
          @if (s.isMine && s.listed) {
            <ion-button fill="outline" color="danger" [disabled]="!!busy()" (click)="removeListing(s)">
              @if (busy() === 'remove') {
                <ion-spinner name="crescent"></ion-spinner>
              } @else {
                Vom Markt nehmen
              }
            </ion-button>
          }
          @if (s.isMine && !s.listed) {
            <ion-button [disabled]="!!busy()" (click)="editor.set('list')">Auf den Markt stellen</ion-button>
          }
        </div>
      }
      @if (!s.isMine) {
        <a class="link" [routerLink]="['/tabs', 'markt', 'gebote']">Vorgemerkte Gebote ansehen</a>
      }
    }
  `,
  styles: `
    :host {
      display: block;
    }
    :host[hidden] {
      display: none;
    }
    .small-state {
      padding: 16px;
      text-align: center;
    }
    .error {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 8px;
      padding: 8px 8px 0 16px;
      font-size: 14px;
    }
    ion-list {
      margin: 0 12px;
      padding: 0;
      overflow: hidden;
      border: 1px solid rgba(255, 255, 255, 0.06);
      border-radius: 14px;
    }
    ion-item:last-child {
      --border-width: 0;
      --inner-border-width: 0;
    }
    h3 {
      font-weight: 600 !important;
    }
    .price {
      font-size: 18px !important;
      font-weight: 800 !important;
    }
    .mine {
      color: var(--ion-color-primary-tint);
    }
    .budget {
      font-size: 13px !important;
    }
    .actions {
      display: flex;
      flex-wrap: wrap;
      gap: 4px;
      padding: 8px 12px 0;
    }
    .link {
      display: block;
      padding: 8px 16px 0;
      color: var(--ion-color-primary-tint);
      font-size: 14px;
      text-decoration: none;
    }
  `,
  imports: [
    RouterLink,
    IonList,
    IonItem,
    IonLabel,
    IonNote,
    IonButton,
    IonSpinner,
    OfferListComponent,
    PriceEditorComponent,
  ],
})
export class MarketActionsComponent {
  private readonly api = inject(ApiService);
  private readonly leagues = inject(LeagueService);
  private readonly dialogs = inject(ActionDialogs);

  readonly playerId = input.required<string>();
  /** Angebot aus der DB, falls der Live-Stand nicht geladen werden kann. */
  readonly fallback = input<PlayerLeagueDetails['listing']>(null);

  protected readonly state = signal<MarketPlayerState | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  /** Welche Aktion gerade läuft; solange sind alle Knöpfe gesperrt. */
  protected readonly busy = signal<string | null>(null);
  protected readonly editor = signal<Editor | null>(null);
  /** Neu laden, sobald kein Betragsfeld offen ist und keine Aktion läuft. */
  private readonly missed = signal(false);
  private request = 0;
  /** Nach einer Aktion: Markt, Kader usw. und den Rest der Spielerseite neu laden. */
  private readonly refreshOthers = onRefresh(
    () => {
      if (this.editor() || this.busy()) {
        this.missed.set(true);
      } else {
        void this.reloadSilently();
      }
    },
    { whenVisible: true },
  );

  /** Kontostand, von dem ein neues Gebot abgeht: nach allen offenen Geboten, ohne mein altes. */
  protected readonly bidBase = computed(() => {
    const s = this.state();
    return s ? s.budget.balanceAfterOffers + (s.myOffer?.price ?? 0) : null;
  });

  protected readonly editorInitial = computed(() => {
    const s = this.state();
    if (!s) {
      return 0;
    }
    if (this.editor() === 'list') {
      return s.marketValue;
    }
    return s.myOffer?.price ?? Math.max(s.askingPrice ?? 0, s.marketValue);
  });

  protected readonly editorPresets = computed<PricePreset[]>(() => {
    const s = this.state();
    if (!s) {
      return [];
    }
    const extra: PricePreset[] = [];
    if (this.editor() !== 'list') {
      if (s.myOffer) {
        extra.push({ label: 'Dein Gebot', value: s.myOffer.price });
      }
      if (s.askingPrice) {
        extra.push({ label: 'Preis', value: s.askingPrice });
      }
    }
    return marketValuePresets(s.marketValue, extra);
  });

  protected readonly money = money;
  protected readonly euros = euros;
  protected readonly left = remaining;
  protected readonly acceptOffer = acceptOffer;
  protected readonly declineOffer = declineOffer;
  protected readonly sellToKickbase = sellToKickbase;

  constructor() {
    effect(() => {
      const leagueId = this.leagues.selectedId();
      const playerId = this.playerId();
      untracked(() => {
        this.state.set(null);
        this.editor.set(null);
        void this.load(leagueId, playerId);
      });
    });
    effect(() => {
      if (this.missed() && !this.editor() && !this.busy()) {
        untracked(() => void this.reloadSilently());
      }
    });
  }

  /** Frisch von Kickbase laden (Herunterziehen auf der Spielerseite). */
  reload(): Promise<void> {
    return this.load(this.leagues.selectedId(), this.playerId());
  }

  private reloadSilently(): Promise<void> {
    return this.load(this.leagues.selectedId(), this.playerId(), true);
  }

  /** `silent`: Ist inzwischen ein Betragsfeld offen, kommt der neue Stand erst danach - er würde die Eingabe ersetzen. */
  private async load(leagueId: string | null, playerId: string, silent = false): Promise<void> {
    this.missed.set(false);
    if (!leagueId) {
      return;
    }
    const current = ++this.request;
    this.loading.set(true);
    try {
      const state = await firstValueFrom(this.api.getMarketState(leagueId, playerId));
      if (current === this.request) {
        if (silent && this.editor()) {
          this.missed.set(true);
        } else {
          this.state.set(state);
          this.error.set(null);
        }
      }
    } catch (error) {
      if (current === this.request) {
        this.error.set(actionError(error, 'Transfermarkt konnte nicht geladen werden.'));
      }
    } finally {
      if (current === this.request) {
        this.loading.set(false);
      }
    }
  }

  protected submit(kind: Editor, s: MarketPlayerState, price: number): void {
    switch (kind) {
      case 'bid':
        void this.bid(s, price);
        break;
      case 'prepare':
        void this.prepare(s, price);
        break;
      case 'list':
        void this.list(s, price);
        break;
    }
  }

  private bid(s: MarketPlayerState, price: number): Promise<void> {
    const after = (this.bidBase() ?? 0) - price;
    const balance = `Kontostand danach: ${euros(after)}.`;
    if (s.myOffer) {
      return this.run('bid', {
        header: 'Gebot ändern?',
        message: `Gebot für ${s.playerName} von ${euros(s.myOffer.price)} auf ${euros(price)} ändern? ${balance}`,
        confirmText: 'Ändern',
        call: (api, leagueId) => api.placeOffer(leagueId, s.playerId, price),
        success: 'Gebot geändert.',
      });
    }
    return this.run('bid', {
      header: 'Gebot abgeben?',
      message: `Gebot über ${euros(price)} für ${s.playerName} abgeben? ${balance}`,
      confirmText: 'Bieten',
      call: (api, leagueId) => api.placeOffer(leagueId, s.playerId, price),
      success: 'Gebot abgegeben.',
    });
  }

  protected withdraw(s: MarketPlayerState): Promise<void> {
    return this.run('withdraw', {
      header: 'Gebot zurückziehen?',
      message: `Gebot über ${euros(s.myOffer?.price ?? 0)} für ${s.playerName} zurückziehen?`,
      confirmText: 'Zurückziehen',
      destructive: true,
      call: (api, leagueId) => api.withdrawOffer(leagueId, s.playerId),
      success: 'Gebot zurückgezogen.',
    });
  }

  private list(s: MarketPlayerState, price: number): Promise<void> {
    return this.run('list', {
      header: 'Auf den Markt stellen?',
      message: `${s.playerName} für ${euros(price)} auf den Transfermarkt stellen?`,
      confirmText: 'Anbieten',
      call: (api, leagueId) => api.listPlayer(leagueId, s.playerId, price),
      success: `${s.playerName} steht auf dem Transfermarkt.`,
    });
  }

  protected removeListing(s: MarketPlayerState): Promise<void> {
    return this.run('remove', {
      header: 'Vom Markt nehmen?',
      message: `Angebot über ${euros(s.askingPrice ?? 0)} für ${s.playerName} zurücknehmen?`,
      confirmText: 'Vom Markt nehmen',
      destructive: true,
      call: (api, leagueId) => api.removeListing(leagueId, s.playerId),
      success: `${s.playerName} ist nicht mehr angeboten.`,
    });
  }

  private async prepare(s: MarketPlayerState, price: number): Promise<void> {
    const leagueId = this.leagues.selectedId();
    if (!leagueId || this.busy()) {
      return;
    }
    const ok = await this.dialogs.confirm(
      'Gebot vormerken?',
      `Gebot über ${euros(price)} für ${s.playerName} vormerken? Abgeschickt wird es erst unter „Vorgemerkte Gebote“.`,
      'Vormerken',
    );
    if (!ok) {
      return;
    }
    this.busy.set('prepare');
    try {
      await firstValueFrom(this.api.savePreparedBid(leagueId, s.playerId, price));
      this.editor.set(null);
      await this.dialogs.toast(`Gebot für ${s.playerName} vorgemerkt.`, 'success');
    } catch (error) {
      await this.dialogs.error(error, 'Vormerken hat nicht geklappt.');
    } finally {
      this.busy.set(null);
    }
  }

  /** Nachfragen, ausführen, den neuen Stand übernehmen und Bescheid geben. */
  protected async run(key: string, action: MarketAction): Promise<void> {
    const leagueId = this.leagues.selectedId();
    if (!leagueId || this.busy()) {
      return;
    }
    if (!(await this.dialogs.confirm(action.header, action.message, action.confirmText, action.destructive))) {
      return;
    }
    this.busy.set(key);
    this.missed.set(false); // die Antwort zeigt alles bis hierhin; was ab jetzt gemeldet wird, vielleicht nicht
    try {
      const state = await firstValueFrom(action.call(this.api, leagueId));
      if (leagueId === this.leagues.selectedId()) {
        this.request++;
        this.state.set(state);
        this.error.set(null);
        this.loading.set(false);
      }
      this.editor.set(null);
      this.refreshOthers();
      await this.dialogs.toast(action.success, 'success');
    } catch (error) {
      // Ein Teil kann trotzdem bei Kickbase angekommen sein, z. B. das alte Gebot schon zurückgezogen.
      this.missed.set(true);
      await this.dialogs.error(error);
    } finally {
      this.busy.set(null);
    }
  }
}
