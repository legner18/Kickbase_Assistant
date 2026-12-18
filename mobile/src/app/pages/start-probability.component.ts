import { Component, computed, input } from '@angular/core';
import { IonIcon } from '@ionic/angular';
import { addIcons } from 'ionicons';

import {
  START_PROBABILITY_ICONS,
  START_PROBABILITY_LEVELS,
  startProbabilityInfo,
  startProbabilitySource,
} from '../core/start-probability';

/**
 * Startelf-Wahrscheinlichkeit als runde Plakette wie bei Kickbase: weißes Symbol auf der Farbe der
 * Stufe. Nur Schmuck (für Vorleser verborgen), den Text liefert die Umgebung. Ohne gültige Stufe
 * unsichtbar. Einen Ring drumherum setzt die Umgebung über `--sp-ring` (ein box-shadow).
 */
@Component({
  selector: 'app-start-probability-badge',
  imports: [IonIcon],
  template: `
    @if (info(); as i) {
      <ion-icon [name]="i.icon" />
    }
  `,
  styles: `
    :host {
      display: inline-flex;
      flex: none;
      align-items: center;
      justify-content: center;
      width: var(--sp-size);
      height: var(--sp-size);
      border-radius: 50%;
      background: var(--sp-color);
      box-shadow: var(--sp-ring, 0 0 #0000);
      color: #fff;
      font-size: calc(var(--sp-size) * 0.64);
      vertical-align: middle;
      /* Kräftigere Striche für Haken und Ausrufezeichen, damit sie auch klein lesbar bleiben. */
      --ionicon-stroke-width: 48px;
    }
    :host(:not([data-level])) {
      display: none;
    }
    /* Die Sterne füllen ihr Feld ganz aus, die anderen Symbole nur zu etwa zwei Dritteln. */
    :host([data-level='1']) {
      font-size: calc(var(--sp-size) * 0.56);
    }
    /* Der Punkt des Ausrufezeichens ist ein Kreis mit Strich: breiter als 32 wird er hohl. */
    :host([data-level='4']) {
      --ionicon-stroke-width: 32px;
    }
    /* Fast schwarz auf dunklem Grund: ein heller Rand hält die Plakette sichtbar. */
    :host([data-level='5']) {
      box-shadow:
        inset 0 0 0 1px rgba(255, 255, 255, 0.35),
        var(--sp-ring, 0 0 #0000);
    }
  `,
  host: {
    'aria-hidden': 'true',
    '[attr.data-level]': 'info()?.level ?? null',
    '[style.--sp-size.px]': 'size()',
    '[style.--sp-color]': 'info()?.color ?? null',
  },
})
export class StartProbabilityBadgeComponent {
  /** Stufe 1–5; alles andere zeigt nichts. */
  readonly value = input<number | null | undefined>(null);
  /** Durchmesser in px. */
  readonly size = input(16);

  protected readonly info = computed(() => startProbabilityInfo(this.value()));

  constructor() {
    addIcons(START_PROBABILITY_ICONS);
  }
}

/** Legende der fünf Plaketten mit Kurztext, z. B. unter dem Spielfeld. Farbe und Schrift von außen. */
@Component({
  selector: 'app-start-probability-legend',
  imports: [StartProbabilityBadgeComponent],
  template: `
    <span>Startelf-Prognose:</span>
    @for (s of levels; track s.level) {
      <span class="item"><app-start-probability-badge [value]="s.level" [size]="14" />{{ s.short }}</span>
    }
  `,
  styles: `
    :host {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 4px 10px;
    }
    .item {
      display: inline-flex;
      align-items: center;
      gap: 4px;
      white-space: nowrap;
    }
  `,
})
export class StartProbabilityLegendComponent {
  protected readonly levels = START_PROBABILITY_LEVELS;
}

/**
 * Startelf-Prognose auf der Spielerseite: Plakette, Stufe, ihre Bedeutung und Stand der
 * LigaInsider-Daten. Ohne gültige Stufe unsichtbar.
 */
@Component({
  selector: 'app-start-probability-card',
  imports: [StartProbabilityBadgeComponent],
  template: `
    @if (info(); as i) {
      <app-start-probability-badge [value]="i.level" [size]="40" />
      <div class="text">
        <div class="caption">Startelf-Prognose</div>
        <div class="title">{{ i.short }}</div>
        <div class="description">{{ i.description }}</div>
        <div class="source">{{ source() }}</div>
      </div>
    }
  `,
  styles: `
    :host {
      display: flex;
      align-items: flex-start;
      gap: 12px;
      padding: 12px;
      border: 1px solid rgba(255, 255, 255, 0.06);
      border-radius: 12px;
      background: var(--ion-card-background);
      background:
        linear-gradient(120deg, color-mix(in srgb, var(--sp-color) 22%, transparent), transparent 65%),
        var(--ion-card-background);
    }
    :host(:not([data-level])) {
      display: none;
    }
    .text {
      min-width: 0;
    }
    .caption {
      color: var(--ion-color-medium);
      font-size: 11px;
      font-weight: 500;
      letter-spacing: 0.05em;
      text-transform: uppercase;
    }
    .title {
      margin-top: 1px;
      font-size: 17px;
      font-weight: 700;
    }
    .description {
      margin-top: 2px;
      color: var(--ion-color-medium-tint);
      font-size: 13px;
      line-height: 1.35;
    }
    .source {
      margin-top: 6px;
      color: var(--ion-color-medium);
      font-size: 11.5px;
    }
  `,
  host: {
    '[attr.data-level]': 'info()?.level ?? null',
    '[style.--sp-color]': 'info()?.color ?? null',
  },
})
export class StartProbabilityCardComponent {
  /** Stufe 1–5. */
  readonly value = input<number | null | undefined>(null);
  /** Zeitpunkt der LigaInsider-Daten. */
  readonly at = input<string | null | undefined>(null);

  protected readonly info = computed(() => startProbabilityInfo(this.value()));
  protected readonly source = computed(() => startProbabilitySource(this.at()));
}
