import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IonItem, IonLabel, IonSpinner } from '@ionic/angular';
import { firstValueFrom } from 'rxjs';

import { ApiService } from '../core/api.service';
import { POSITION_LABELS, money } from '../core/format';
import { leagueResource } from '../core/league-resource';
import { LeagueService } from '../core/league.service';
import { detailLinks } from '../core/links';
import type { MarketAction } from '../core/market-actions';
import { ActionDialogs, acceptOffer, actionError, declineOffer, sellToKickbase } from '../core/market-actions';
import { RefreshService } from '../core/refresh.service';

import { OfferListComponent } from './offer-list.component';
import { PlayerAvatarComponent } from './player-avatar.component';

/**
 * Markt → "Verkauf": meine Spieler auf dem Transfermarkt mit allen Geboten und dem Angebot von Kickbase.
 * Kommt live von Kickbase, deshalb erst beim Öffnen des Abschnitts.
 */
@Component({
  selector: 'app-my-sales',
  template: `
    @if (sales.loading()) {
      <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
    } @else if (sales.error()) {
      <div class="state">{{ sales.error() }}</div>
    } @else {
      @for (sale of sales.value(); track sale.playerId) {
        <div class="card">
          <ion-item
            lines="full"
            detail="false"
            [routerLink]="links.player(sale.playerId)"
            [queryParams]="{ name: sale.playerName }"
          >
            <app-player-avatar
              slot="start"
              [playerId]="sale.playerId"
              [name]="sale.playerName"
              [position]="sale.position"
              [teamId]="sale.teamId"
              [teamName]="sale.teamName"
            />
            <ion-label class="ion-text-nowrap">
              <h3>{{ sale.playerName }}</h3>
              <p>
                <span [class]="'pill pos-' + sale.position">{{ labels[sale.position] ?? '–' }}</span>
                {{ sale.teamName ?? '–' }}
              </p>
            </ion-label>
            <div slot="end" class="asking">
              <div class="num value">{{ money(sale.askingPrice) }}</div>
              <div class="small">dein Preis</div>
            </div>
          </ion-item>
          <app-offer-list
            [marketValue]="sale.marketValue"
            [offers]="sale.offers"
            [disabled]="busy()"
            (accept)="run(acceptOffer(sale, $event))"
            (decline)="run(declineOffer(sale, $event))"
            (sell)="run(sellToKickbase(sale))"
          />
        </div>
      } @empty {
        <div class="state">Du bietest gerade keinen Spieler an.</div>
      }
      <p class="hint">
        Kickbase kauft jeden deiner Spieler sofort zum Marktwert, auch wenn er nicht auf dem Markt steht: im
        <a routerLink="/tabs/kader">Kader</a> den Spieler antippen.
      </p>
    }
  `,
  styles: `
    :host {
      display: block;
      padding-top: 12px;
    }
    .card {
      margin: 0 12px 12px;
      overflow: hidden;
      border: 1px solid rgba(255, 255, 255, 0.06);
      border-radius: 14px;
      background: var(--ion-card-background);
    }
    h3 {
      font-weight: 600 !important;
    }
    .asking {
      text-align: right;
    }
    .value {
      font-size: 15px;
      font-weight: 700;
    }
    .small {
      color: var(--ion-color-medium);
      font-size: 12px;
    }
    .hint {
      margin: 0 16px;
      color: var(--ion-color-medium);
      font-size: 13px;
    }
    .hint a {
      color: var(--ion-color-primary-tint);
    }
  `,
  imports: [RouterLink, IonItem, IonLabel, IonSpinner, PlayerAvatarComponent, OfferListComponent],
})
export class MySalesComponent {
  private readonly api = inject(ApiService);
  private readonly leagues = inject(LeagueService);
  private readonly dialogs = inject(ActionDialogs);
  private readonly refresh = inject(RefreshService);
  protected readonly links = detailLinks();

  protected readonly sales = leagueResource(
    (leagueId) => this.api.getMySales(leagueId),
    (error) => actionError(error, 'Deine Angebote konnten nicht geladen werden.'),
    { whenVisible: true },
  );
  protected readonly busy = signal(false);

  protected readonly labels = POSITION_LABELS;
  protected readonly money = money;
  protected readonly acceptOffer = acceptOffer;
  protected readonly declineOffer = declineOffer;
  protected readonly sellToKickbase = sellToKickbase;

  reload(): Promise<void> {
    return this.sales.reload();
  }

  /** Nachfragen, ausführen und Bescheid geben; danach zeigen alle Seiten den neuen Stand. */
  protected async run(action: MarketAction): Promise<void> {
    const leagueId = this.leagues.selectedId();
    if (!leagueId || this.busy()) {
      return;
    }
    if (!(await this.dialogs.confirm(action.header, action.message, action.confirmText, action.destructive))) {
      return;
    }
    this.busy.set(true);
    try {
      await firstValueFrom(action.call(this.api, leagueId));
      this.refresh.request({ catchUp: true });
      await this.dialogs.toast(action.success, 'success');
    } catch (error) {
      await this.dialogs.error(error);
    } finally {
      await this.sales.reload(); // auch nach einem Fehler, z. B. weil ein Gebot inzwischen zurückgezogen ist
      this.busy.set(false);
    }
  }
}
