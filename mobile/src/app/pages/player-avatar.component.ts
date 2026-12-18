import { Component, computed, inject, input, linkedSignal } from '@angular/core';

import { playerInitials, playerPhotoUrl } from '../core/images';
import { SettingsService } from '../core/settings.service';
import { startProbabilityInfo } from '../core/start-probability';
import { StartProbabilityBadgeComponent } from './start-probability.component';
import { TeamCrestComponent } from './team-crest.component';

/**
 * Rundes Spielerbild mit Ring in der Farbe der Position (Farben in global.scss, `--pos-N-rgb`).
 * Ohne Foto, wenn es nicht lädt oder Fotos in den Einstellungen aus sind: die Initialen.
 * Mit `teamId`/`teamName` sitzt unten rechts klein das Vereinswappen, mit `startProbability` unten
 * links die Startelf-Plakette (Lage änderbar über `--avatar-chance-x`/`--avatar-chance-y`).
 */
@Component({
  selector: 'app-player-avatar',
  imports: [StartProbabilityBadgeComponent, TeamCrestComponent],
  template: `
    <span class="frame">
      @if (src() && !failed()) {
        <img [src]="src()" alt="" loading="lazy" decoding="async" referrerpolicy="no-referrer" (error)="failed.set(true)" />
      } @else {
        <span class="initials">{{ initials() }}</span>
      }
    </span>
    @if (chance(); as c) {
      <app-start-probability-badge class="chance" [value]="c.level" [size]="chanceSize()" />
    }
    @if (teamId() || teamName()) {
      <app-team-crest class="crest" [teamId]="teamId()" [name]="teamName()" [size]="crestSize()" />
    }
  `,
  styles: `
    :host {
      position: relative;
      display: inline-flex;
      flex: none;
      width: var(--avatar-size);
      height: var(--avatar-size);
      vertical-align: middle;
    }
    .frame {
      position: relative;
      display: flex;
      align-items: center;
      justify-content: center;
      width: 100%;
      height: 100%;
      overflow: hidden;
      border-radius: 50%;
      background: radial-gradient(circle at 50% 28%, rgba(var(--pos-color), 0.38), #1b2029 72%);
    }
    .frame::after {
      position: absolute;
      inset: 0;
      border-radius: 50%;
      box-shadow: inset 0 0 0 2px rgba(var(--pos-color), 0.8);
      content: '';
    }
    img {
      position: absolute;
      top: 2%;
      left: 50%;
      height: 130%;
      max-width: none;
      transform: translateX(-50%);
    }
    .initials {
      color: rgb(var(--pos-color));
      font-size: calc(var(--avatar-size) * 0.36);
      font-weight: 700;
      letter-spacing: -0.02em;
    }
    .crest {
      position: absolute;
      right: -4%;
      bottom: -4%;
      filter: drop-shadow(0 0 1.5px rgba(0, 0, 0, 0.9));
    }
    /* Ring in der Farbe des Seitenhintergrunds trennt die Plakette vom Foto. */
    .chance {
      position: absolute;
      left: var(--avatar-chance-x, -4%);
      bottom: var(--avatar-chance-y, -4%);
      --sp-ring: 0 0 0 2px var(--ion-background-color, #0f1115);
    }
  `,
  host: {
    role: 'img',
    '[attr.aria-label]': 'label()',
    '[style.--avatar-size.px]': 'size()',
    '[style.--pos-color]': "'var(--pos-' + (position() ?? 0) + '-rgb)'",
  },
})
export class PlayerAvatarComponent {
  private readonly settings = inject(SettingsService);

  readonly playerId = input<string | number | null | undefined>(null);
  readonly name = input<string | null | undefined>(null);
  /** 1 TW, 2 ABW, 3 MF, 4 ST. */
  readonly position = input<number | null | undefined>(null);
  readonly teamId = input<string | number | null | undefined>(null);
  readonly teamName = input<string | null | undefined>(null);
  readonly size = input(40);
  /** Foto auch zeigen, wenn Fotos in Listen ausgeschaltet sind (Spielerseite). */
  readonly alwaysPhoto = input(false);
  /** Startelf-Wahrscheinlichkeit 1–5 (LigaInsider); ohne Wert keine Plakette. */
  readonly startProbability = input<number | null | undefined>(null);

  protected readonly src = computed(() =>
    this.alwaysPhoto() || this.settings.playerPhotos() ? playerPhotoUrl(this.playerId()) : null,
  );
  /** Kein Foto für diesen Spieler; bei neuer Adresse neuer Versuch. */
  protected readonly failed = linkedSignal({ source: this.src, computation: () => false });
  protected readonly initials = computed(() => playerInitials(this.name()));
  protected readonly crestSize = computed(() => Math.round(this.size() * 0.44));

  protected readonly chance = computed(() => startProbabilityInfo(this.startProbability()));
  protected readonly chanceSize = computed(() => Math.max(14, Math.round(this.size() * 0.4)));
  /** Vorgelesen: "Tim Sturm, Startelf sicher". */
  protected readonly label = computed(() => {
    const chance = this.chance()?.label;
    const name = this.name();
    return chance ? (name ? `${name}, ${chance}` : chance) : name;
  });
}
