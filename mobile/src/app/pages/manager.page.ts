import { Component, inject, input } from '@angular/core';
import {
  IonBackButton,
  IonButtons,
  IonContent,
  IonHeader,
  IonRefresher,
  IonRefresherContent,
  IonSpinner,
  IonTitle,
  IonToolbar,
  RefresherCustomEvent,
} from '@ionic/angular';
import { ApiService } from '../core/api.service';
import { leagueResource } from '../core/league-resource';
import { PlayerListComponent } from './player-list.component';

/** Antippen eines Managers in der Tabelle: sein ganzer Kader. */
@Component({
  selector: 'app-manager',
  template: `
    <ion-header>
      <ion-toolbar>
        <ion-buttons slot="start">
          <ion-back-button defaultHref="/tabs/tabelle" text=""></ion-back-button>
        </ion-buttons>
        <ion-title>{{ name() ?? 'Manager' }}</ion-title>
      </ion-toolbar>
    </ion-header>
    <ion-content>
      <ion-refresher slot="fixed" (ionRefresh)="refresh($event)">
        <ion-refresher-content></ion-refresher-content>
      </ion-refresher>

      @if (squad.loading()) {
        <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
      } @else if (squad.error()) {
        <div class="state">{{ squad.error() }}</div>
      } @else if (squad.value(); as players) {
        <app-player-list [players]="players"></app-player-list>
      }
    </ion-content>
  `,
  imports: [
    IonHeader,
    IonToolbar,
    IonButtons,
    IonBackButton,
    IonTitle,
    IonContent,
    IonRefresher,
    IonRefresherContent,
    IonSpinner,
    PlayerListComponent,
  ],
})
export class ManagerPage {
  private readonly api = inject(ApiService);

  /** Aus der Route (withComponentInputBinding). */
  readonly managerId = input.required<string>();
  /** Name kommt als Query-Parameter mit, damit der Titel sofort stimmt. */
  readonly name = input<string>();

  protected readonly squad = leagueResource(
    (leagueId) => this.api.getSquad(leagueId, this.managerId()),
    'Kader konnte nicht geladen werden.',
  );

  protected async refresh(event: RefresherCustomEvent): Promise<void> {
    await this.squad.reload();
    await event.target.complete();
  }
}
