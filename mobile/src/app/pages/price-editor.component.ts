import { Component, computed, input, linkedSignal, output } from '@angular/core';
import { IonButton, IonChip, IonInput, IonItem, IonLabel, IonList, IonNote, IonSpinner } from '@ionic/angular';

import { money } from '../core/format';
import type { PricePreset } from '../core/market-actions';
import { euros } from '../core/market-actions';

/**
 * Betrag eingeben (Gebot, Angebot, vorgemerktes Gebot) mit Vorschlägen und dem Kontostand danach.
 * Schickt nichts selbst ab: "submitted" geht an die Seite, die dann noch einmal nachfragt.
 */
@Component({
  selector: 'app-price-editor',
  template: `
    <ion-list class="editor">
      <ion-item>
        <ion-input
          [label]="label()"
          labelPlacement="stacked"
          type="number"
          inputmode="numeric"
          min="1"
          step="1000"
          [value]="price()"
          (ionInput)="setPrice($event.detail.value)"
        ></ion-input>
      </ion-item>
      @if (presets().length) {
        <div class="presets">
          @for (p of presets(); track p.label) {
            <ion-chip [outline]="p.value !== price()" (click)="price.set(p.value)">
              <ion-label>{{ p.label }} · {{ money(p.value) }}</ion-label>
            </ion-chip>
          }
        </div>
      }
      <div class="preview">
        <div class="num">{{ valid() ? euros(price()!) : 'Bitte einen Betrag eingeben.' }}</div>
        @if (balanceAfter() !== null) {
          <div>
            Kontostand danach:
            <span class="num" [class.trend-down]="balanceAfter()! < 0">{{ euros(balanceAfter()!) }}</span>
          </div>
          @if (belowFloor()) {
            <ion-note color="danger" class="warn">
              Unter der 33-%-Grenze von {{ euros(floor()!) }} – Kickbase lässt das nicht zu.
            </ion-note>
          } @else if (balanceAfter()! < 0) {
            <ion-note color="warning" class="warn">Im Minus – vor dem Spieltag wieder ausgleichen.</ion-note>
          }
        }
        @if (hint()) {
          <ion-note class="hint">{{ hint() }}</ion-note>
        }
      </div>
      <div class="buttons">
        <ion-button fill="clear" color="medium" [disabled]="busy()" (click)="cancelled.emit()">Abbrechen</ion-button>
        <ion-button [disabled]="!canSubmit() || busy()" (click)="submit()">
          @if (busy()) {
            <ion-spinner name="crescent"></ion-spinner>
          } @else {
            {{ submitLabel() }}
          }
        </ion-button>
      </div>
    </ion-list>
  `,
  styles: `
    .editor {
      margin: 8px 12px 0;
      padding: 0 0 8px;
      overflow: hidden;
      border: 1px solid rgba(var(--ion-color-primary-rgb), 0.35);
      border-radius: 14px;
    }
    .presets {
      display: flex;
      flex-wrap: wrap;
      gap: 2px;
      padding: 6px 12px 0;
    }
    ion-chip {
      font-size: 13px;
    }
    .preview {
      display: grid;
      gap: 4px;
      padding: 8px 16px 0;
      font-size: 14px;
    }
    .preview .num:first-child {
      font-size: 17px;
      font-weight: 700;
    }
    .warn,
    .hint {
      font-size: 13px;
    }
    .warn {
      font-weight: 600;
    }
    .buttons {
      display: flex;
      justify-content: flex-end;
      gap: 8px;
      padding: 4px 8px 0;
    }
  `,
  imports: [IonList, IonItem, IonInput, IonChip, IonLabel, IonNote, IonButton, IonSpinner],
})
export class PriceEditorComponent {
  /** Vorbelegter Betrag in Euro. */
  readonly initial = input.required<number>();
  readonly label = input('Betrag in €');
  readonly submitLabel = input('Weiter');
  readonly presets = input<PricePreset[]>([]);
  /** Kontostand, von dem der Betrag abgeht; null = keine Vorschau (z. B. beim Anbieten). */
  readonly balanceBefore = input<number | null>(null);
  /** Tiefster erlaubter Kontostand (negativ). */
  readonly floor = input<number | null>(null);
  /** Bei einem echten Gebot: unter der Grenze lehnt die Api ohnehin ab, also gar nicht erst anbieten. */
  readonly blockBelowFloor = input(false);
  readonly hint = input<string | null>(null);
  readonly busy = input(false);

  readonly submitted = output<number>();
  readonly cancelled = output<void>();

  protected readonly price = linkedSignal<number | null>(() => this.initial());
  protected readonly valid = computed(() => {
    const price = this.price();
    return price !== null && Number.isInteger(price) && price > 0;
  });
  protected readonly balanceAfter = computed(() => {
    const before = this.balanceBefore();
    return before === null || !this.valid() ? null : before - this.price()!;
  });
  protected readonly belowFloor = computed(() => {
    const after = this.balanceAfter();
    const floor = this.floor();
    return after !== null && floor !== null && after < floor;
  });
  protected readonly canSubmit = computed(() => this.valid() && !(this.blockBelowFloor() && this.belowFloor()));

  protected readonly money = money;
  protected readonly euros = euros;

  protected setPrice(value: string | null | undefined): void {
    const parsed = Math.round(Number(value));
    this.price.set(value && Number.isFinite(parsed) && parsed > 0 ? parsed : null);
  }

  protected submit(): void {
    if (this.canSubmit()) {
      this.submitted.emit(this.price()!);
    }
  }
}
