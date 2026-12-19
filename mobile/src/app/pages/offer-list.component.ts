import { Component, input, output } from '@angular/core';
import { IonButton, IonItem, IonLabel } from '@ionic/angular';

import { signedMoney, trendClass } from '../core/format';
import { euros } from '../core/market-actions';
import type { IncomingOffer } from '../core/models';

/**
 * Wer einen eigenen Spieler kaufen will: die Gebote der Manager und darunter immer Kickbase, das jeden
 * Spieler sofort zum Marktwert nimmt. Nachfragen und ausführen muss, wer die Liste einbindet.
 */
@Component({
  selector: 'app-offer-list',
  template: `
    @for (o of offers(); track o.offerId) {
      <ion-item>
        <ion-label>
          <h3>{{ o.managerName }}</h3>
          <p class="num price">{{ euros(o.price) }}</p>
          @let difference = o.price - marketValue();
          <p class="small">
            <span class="num" [class]="trend(difference)">{{ signed(difference) }}</span> zum MW
          </p>
        </ion-label>
        <div slot="end" class="buttons">
          <ion-button size="small" fill="outline" color="medium" [disabled]="disabled()" (click)="decline.emit(o)">
            Ablehnen
          </ion-button>
          <ion-button size="small" [disabled]="disabled()" (click)="accept.emit(o)">Annehmen</ion-button>
        </div>
      </ion-item>
    }
    <ion-item>
      <ion-label>
        <h3>Kickbase</h3>
        <p class="num price">{{ euros(marketValue()) }}</p>
        <p class="small">sofort, zum Marktwert</p>
      </ion-label>
      <div slot="end" class="buttons">
        <ion-button size="small" [disabled]="disabled()" (click)="sell.emit()">Annehmen</ion-button>
      </div>
    </ion-item>
  `,
  styles: `
    :host {
      display: block;
    }
    ion-item:last-child {
      --border-width: 0;
      --inner-border-width: 0;
    }
    h3 {
      font-weight: 600 !important;
    }
    .price {
      color: var(--ion-text-color);
      font-weight: 600;
    }
    .small {
      font-size: 12px;
    }
    .buttons {
      display: flex;
      gap: 4px;
      margin-left: 8px;
    }
    ion-button {
      --padding-start: 9px;
      --padding-end: 9px;
    }
  `,
  imports: [IonItem, IonLabel, IonButton],
})
export class OfferListComponent {
  readonly marketValue = input.required<number>();
  readonly offers = input.required<IncomingOffer[]>();
  readonly disabled = input(false);

  readonly accept = output<IncomingOffer>();
  readonly decline = output<IncomingOffer>();
  /** Sofort an Kickbase. */
  readonly sell = output<void>();

  protected readonly euros = euros;
  protected readonly signed = signedMoney;
  protected readonly trend = trendClass;
}
