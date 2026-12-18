import { Component, computed, input, linkedSignal } from '@angular/core';

import { teamCrestUrl } from '../core/images';
import { teamAbbreviation } from '../core/player-detail';

/**
 * Vereinswappen in fester Größe, über die Vereins-Id von Kickbases Bilder-CDN (oder eine
 * mitgegebene Adresse). Ohne Bild oder wenn es nicht lädt, ein neutraler Kreis mit Kürzel (von
 * Kickbase, sonst drei Buchstaben aus dem Namen).
 */
@Component({
  selector: 'app-team-crest',
  template: `
    @if (src() && !failed()) {
      <img
        [src]="src()"
        [alt]="name() ?? ''"
        [title]="name() ?? ''"
        [width]="size()"
        [height]="size()"
        loading="lazy"
        decoding="async"
        referrerpolicy="no-referrer"
        (error)="failed.set(true)"
      />
    } @else {
      <span class="fallback" role="img" [attr.aria-label]="name() ?? abbreviation()" [title]="name() ?? ''">
        {{ abbreviation() }}
      </span>
    }
  `,
  styles: `
    :host {
      display: inline-flex;
      flex: none;
      align-items: center;
      justify-content: center;
      width: var(--crest-size);
      height: var(--crest-size);
      vertical-align: middle;
    }
    img {
      width: 100%;
      height: 100%;
      object-fit: contain;
    }
    .fallback {
      display: flex;
      align-items: center;
      justify-content: center;
      width: 100%;
      height: 100%;
      border-radius: 50%;
      background: rgba(255, 255, 255, 0.08);
      color: var(--ion-color-medium-tint);
      font-size: calc(var(--crest-size) * 0.32);
      font-weight: 700;
      letter-spacing: -0.02em;
    }
  `,
  host: { '[style.--crest-size.px]': 'size()' },
})
export class TeamCrestComponent {
  /** Absolute Bild-Adresse; ohne sie wird das Wappen aus der Vereins-Id gebildet. */
  readonly url = input<string | null | undefined>(null);
  /** Kickbases Vereins-Id ("tid"). */
  readonly teamId = input<string | number | null | undefined>(null);
  readonly name = input<string | null | undefined>(null);
  /** Kürzel wie "BVB"; sonst aus dem Namen. */
  readonly symbol = input<string | null | undefined>(null);
  readonly size = input(24);

  protected readonly src = computed(() => this.url() || teamCrestUrl(this.teamId()));
  /** Bild lädt nicht; bei neuer Adresse neuer Versuch. */
  protected readonly failed = linkedSignal({ source: this.src, computation: () => false });
  protected readonly abbreviation = computed(() => this.symbol()?.trim() || teamAbbreviation(this.name()));
}
