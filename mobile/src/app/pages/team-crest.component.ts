import { Component, computed, input, linkedSignal } from '@angular/core';

import { teamAbbreviation } from '../core/player-detail';

/**
 * Vereinswappen in fester Größe. Ohne Bild-Adresse oder wenn das Bild nicht lädt, ein neutraler
 * Kreis mit Kürzel (von Kickbase, sonst drei Buchstaben aus dem Namen).
 */
@Component({
  selector: 'app-team-crest',
  template: `
    @if (url() && !failed()) {
      <img
        [src]="url()"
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
  /** Absolute Bild-Adresse oder null. */
  readonly url = input<string | null | undefined>(null);
  readonly name = input<string | null | undefined>(null);
  /** Kürzel wie "BVB"; sonst aus dem Namen. */
  readonly symbol = input<string | null | undefined>(null);
  readonly size = input(24);

  /** Bild lädt nicht; bei neuer Adresse neuer Versuch. */
  protected readonly failed = linkedSignal({ source: this.url, computation: () => false });
  protected readonly abbreviation = computed(() => this.symbol()?.trim() || teamAbbreviation(this.name()));
}
