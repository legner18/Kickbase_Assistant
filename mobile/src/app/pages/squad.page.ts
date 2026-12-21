import { Component, inject, signal, viewChild } from '@angular/core';
import {
  IonContent,
  IonLabel,
  IonRefresher,
  IonRefresherContent,
  IonSegment,
  IonSegmentButton,
  IonSpinner,
  type RefresherCustomEvent,
} from '@ionic/angular';
import { ApiService } from '../core/api.service';
import { leagueResource } from '../core/league-resource';
import { LineupPitchComponent } from './lineup-pitch.component';
import { PlayerListComponent } from './player-list.component';
import { SellSimulatorComponent } from './sell-simulator.component';

type Section = 'squad' | 'lineup' | 'sell';

/**
 * Tab 4: Eigener Kader mit Marktwert-Bilanz in Rot/Grün, die Aufstellung auf dem Spielfeld und der
 * Verkaufs-Simulator.
 */
@Component({
  selector: 'app-squad',
  template: `
    <ion-content>
      <ion-refresher slot="fixed" (ionRefresh)="refresh($event)">
        <ion-refresher-content></ion-refresher-content>
      </ion-refresher>

      <ion-segment [value]="section()" (ionChange)="select($any($event.detail.value))">
        <ion-segment-button value="squad"><ion-label>Kader</ion-label></ion-segment-button>
        <ion-segment-button value="lineup"><ion-label>Aufstellung</ion-label></ion-segment-button>
        <ion-segment-button value="sell"><ion-label>Verkaufen</ion-label></ion-segment-button>
      </ion-segment>

      <div [hidden]="section() !== 'squad'">
        @if (squad.loading()) {
          <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
        } @else if (squad.error()) {
          <div class="state">{{ squad.error() }}</div>
        } @else if (squad.value(); as players) {
          <app-player-list [players]="players" [showProfit]="true"></app-player-list>
        }
      </div>

      <!-- Erst beim ersten Öffnen laden (Kickbase sparsam nutzen), danach behalten, damit Änderungen bleiben. -->
      @if (lineupOpened()) {
        <div [hidden]="section() !== 'lineup'">
          <app-lineup-pitch></app-lineup-pitch>
        </div>
      }

      <!-- Simulator ebenso erst beim ersten Öffnen; bleibt danach, damit der durchgespielte Plan erhalten bleibt. -->
      @if (sellOpened()) {
        <div [hidden]="section() !== 'sell'">
          <app-sell-simulator></app-sell-simulator>
        </div>
      }
    </ion-content>
  `,
  styles: `
    ion-segment {
      margin: 8px 12px 0;
      width: auto;
    }
    ion-segment-button {
      min-width: 0;
      font-size: 13px;
      letter-spacing: 0;
      text-transform: none;
    }
  `,
  imports: [
    IonContent,
    IonLabel,
    IonRefresher,
    IonRefresherContent,
    IonSegment,
    IonSegmentButton,
    IonSpinner,
    LineupPitchComponent,
    PlayerListComponent,
    SellSimulatorComponent,
  ],
})
export class SquadPage {
  private readonly api = inject(ApiService);
  private readonly lineup = viewChild(LineupPitchComponent);
  private readonly sellSimulator = viewChild(SellSimulatorComponent);

  protected readonly section = signal<Section>('squad');
  protected readonly lineupOpened = signal(false);
  protected readonly sellOpened = signal(false);

  protected readonly squad = leagueResource(
    (leagueId) => this.api.getSquad(leagueId),
    'Kader konnte nicht geladen werden.',
    { marketValues: true },
  );

  protected select(section: Section): void {
    this.section.set(section);
    if (section === 'lineup') {
      this.lineupOpened.set(true);
    } else if (section === 'sell') {
      this.sellOpened.set(true);
    }
  }

  protected async refresh(event: RefresherCustomEvent): Promise<void> {
    const lineup = this.lineup();
    const sellSimulator = this.sellSimulator();
    if (this.section() === 'lineup' && lineup) {
      await lineup.reload();
    } else if (this.section() === 'sell' && sellSimulator) {
      await sellSimulator.reload();
    } else {
      await this.squad.reload();
    }
    await event.target.complete();
  }
}
