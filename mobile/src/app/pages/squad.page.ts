import { Component, inject } from '@angular/core';
import { IonContent, IonRefresher, IonRefresherContent, IonSpinner, RefresherCustomEvent } from '@ionic/angular';
import { ApiService } from '../core/api.service';
import { leagueResource } from '../core/league-resource';
import { PlayerListComponent } from './player-list.component';

/** Tab 4: Eigener Kader mit Marktwert-Bilanz in Rot/Grün. Aufstellung ändern kommt später. */
@Component({
  selector: 'app-squad',
  template: `
    <ion-content>
      <ion-refresher slot="fixed" (ionRefresh)="refresh($event)">
        <ion-refresher-content></ion-refresher-content>
      </ion-refresher>

      @if (squad.loading()) {
        <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
      } @else if (squad.error()) {
        <div class="state">{{ squad.error() }}</div>
      } @else if (squad.value(); as players) {
        <app-player-list [players]="players" [showProfit]="true"></app-player-list>
      }
    </ion-content>
  `,
  imports: [IonContent, IonRefresher, IonRefresherContent, IonSpinner, PlayerListComponent],
})
export class SquadPage {
  private readonly api = inject(ApiService);

  protected readonly squad = leagueResource(
    (leagueId) => this.api.getSquad(leagueId),
    'Kader konnte nicht geladen werden.',
  );

  protected async refresh(event: RefresherCustomEvent): Promise<void> {
    await this.squad.reload();
    await event.target.complete();
  }
}
