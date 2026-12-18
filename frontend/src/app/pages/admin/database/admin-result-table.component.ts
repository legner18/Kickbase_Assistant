import { ChangeDetectionStrategy, Component, ElementRef, computed, input, output, signal, viewChild } from '@angular/core';

export interface ResultColumn {
  name: string;
  type: string;
  /** Stelle des Werts in jeder Zeile; null bei geheimen Spalten, deren Werte die Api nicht liefert. */
  index: number | null;
}

interface ResultCell {
  kind: 'null' | 'empty' | 'secret' | 'text' | 'long';
  text: string;
}

const MAX_CELL_LENGTH = 80;
const NUMERIC_TYPE = /^(smallint|integer|bigint|numeric|decimal|real|double precision|int\d|float\d)/;

function toCell(value: string | null): ResultCell {
  if (value === null) {
    return { kind: 'null', text: 'NULL' };
  }
  if (value === '') {
    return { kind: 'empty', text: 'leer' };
  }
  return value.length > MAX_CELL_LENGTH || value.includes('\n')
    ? { kind: 'long', text: `${value.slice(0, MAX_CELL_LENGTH)}…` }
    : { kind: 'text', text: value };
}

/** Zeilen aus der Datenbank. Lange Werte stehen gekürzt da und öffnen sich im Ganzen in einem Dialog. */
@Component({
  selector: 'app-admin-result-table',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './admin-result-table.component.html',
  styleUrl: './admin-result-table.component.css',
})
export class AdminResultTableComponent {
  readonly label = input.required<string>();
  readonly columns = input.required<ResultColumn[]>();
  readonly rows = input.required<(string | null)[][]>();
  readonly sortable = input(false);
  readonly sort = input<string | null>(null);
  readonly descending = input(false);
  readonly sortChange = output<string>();

  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');

  protected readonly opened = signal<{ column: string; value: string } | null>(null);
  protected readonly copied = signal(false);

  protected readonly headers = computed(() =>
    this.columns().map((column) => ({
      ...column,
      numeric: NUMERIC_TYPE.test(column.type) && !column.type.endsWith('[]'),
      direction: this.sort() === column.name ? (this.descending() ? ('descending' as const) : ('ascending' as const)) : null,
    })),
  );

  protected readonly cells = computed(() => {
    const columns = this.columns();
    return this.rows().map((row) =>
      columns.map((column): ResultCell => (column.index === null ? { kind: 'secret', text: 'geheim' } : toCell(row[column.index]))),
    );
  });

  protected onLongValueClick(rowIndex: number, column: ResultColumn): void {
    const value = column.index === null ? null : this.rows()[rowIndex][column.index];
    this.opened.set({ column: column.name, value: value ?? '' });
    this.copied.set(false);
    this.dialog().nativeElement.showModal();
  }

  protected onDialogClick(event: MouseEvent): void {
    // Der Dialog selbst hat keinen Innenabstand: Ein Klick direkt auf ihn trifft also den Hintergrund.
    if (event.target === this.dialog().nativeElement) {
      this.closeDialog();
    }
  }

  protected closeDialog(): void {
    this.dialog().nativeElement.close();
  }

  protected async onCopyClick(value: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(value);
      this.copied.set(true);
    } catch (error) {
      console.error('Kopieren hat nicht geklappt.', error);
    }
  }
}
