import { DecimalPipe } from '@angular/common';
import { Component, ElementRef, computed, effect, inject, input, signal, untracked, ChangeDetectionStrategy } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { AdminApiService } from '../admin-api.service';
import { BytesPipe, describeError, formatCount } from '../admin-format';
import { DbFilter, DbFilterOperator, DbOverview, DbRows, DbTable } from '../admin-models';
import { AdminResultTableComponent, ResultColumn } from './admin-result-table.component';
import { DatabaseStateService } from './database-state.service';
import { buildSelect } from './sql-text';

const PAGE_SIZE = 50;

const OPERATORS: { value: DbFilterOperator; label: string }[] = [
  { value: 'Contains', label: 'enthält' },
  { value: 'Equals', label: 'ist gleich' },
  { value: 'NotEquals', label: 'ist nicht gleich' },
  { value: 'Greater', label: 'größer als' },
  { value: 'Less', label: 'kleiner als' },
  { value: 'Empty', label: 'ist leer' },
  { value: 'NotEmpty', label: 'ist nicht leer' },
];

/** Tabellenliste und Inhalt. Die gewählte Tabelle steht in der Adresse, damit „Zurück“ am Handy zur Liste führt. */
@Component({
  selector: 'app-admin-table-browser',
  imports: [AdminResultTableComponent, BytesPipe, DecimalPipe, FormsModule, RouterLink],
  templateUrl: './admin-table-browser.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './admin-table-browser.component.css',
})
export class AdminTableBrowserComponent {
  readonly overview = input.required<DbOverview>();

  private readonly api = inject(AdminApiService);
  private readonly state = inject(DatabaseStateService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly tableName = toSignal(inject(ActivatedRoute).queryParamMap.pipe(map((params) => params.get('tabelle'))), {
    initialValue: null,
  });

  protected readonly operators = OPERATORS;
  protected readonly search = signal('');
  protected readonly filters = signal<DbFilter[]>([]);
  protected readonly result = signal<DbRows | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  private sort: string | null = null;
  private descending = false;
  private appliedFilters: DbFilter[] = [];
  private requestNumber = 0;

  protected readonly matchingTables = computed(() => {
    const term = this.search().trim().toLowerCase();
    return this.overview().tables.filter((table) => table.name.toLowerCase().includes(term));
  });

  protected readonly table = computed(() => this.overview().tables.find((table) => table.name === this.tableName()) ?? null);
  protected readonly readableColumns = computed(() => this.table()?.columns.filter((column) => column.readable) ?? []);

  /** Reihenfolge der Tabelle, damit geheime Spalten an ihrer Stelle stehen. */
  protected readonly columns = computed<ResultColumn[]>(() => {
    const delivered = this.result()?.columns.map((column) => column.name) ?? [];
    return (this.table()?.columns ?? []).map((column) => {
      const index = column.readable ? delivered.indexOf(column.name) : -1;
      return { name: column.name, type: column.type, index: index < 0 ? null : index };
    });
  });

  protected readonly pager = computed(() => {
    const result = this.result();
    if (!result || result.rows.length === 0) {
      return null;
    }
    const before = (result.page - 1) * result.pageSize;
    return {
      page: result.page,
      from: before + 1,
      to: before + result.rows.length,
      total: result.total,
      hasNext: result.total === null ? result.rows.length === result.pageSize : before + result.rows.length < result.total,
    };
  });

  constructor() {
    const selected = computed(() => this.table()?.name ?? null);
    effect(() => {
      const name = selected();
      untracked(() => this.open(name));
    });
  }

  protected rowsLabel(table: DbTable): string {
    return formatCount(table.rowCount, 'Zeile', 'Zeilen');
  }

  protected onSearchInput(event: Event): void {
    this.search.set((event.target as HTMLInputElement).value);
  }

  protected onAddFilterClick(): void {
    const column = this.readableColumns()[0]?.name;
    if (column) {
      this.filters.update((filters) => [...filters, { column, operator: 'Contains', value: '' }]);
    }
  }

  protected onRemoveFilterClick(filter: DbFilter): void {
    this.filters.update((filters) => filters.filter((other) => other !== filter));
    this.onFilterSubmit();
  }

  protected onFilterSubmit(): void {
    this.appliedFilters = this.filters().map((filter) => ({ ...filter, value: this.needsValue(filter) ? (filter.value ?? '') : null }));
    void this.load(1);
  }

  protected needsValue(filter: DbFilter): boolean {
    return filter.operator !== 'Empty' && filter.operator !== 'NotEmpty';
  }

  protected onSortChange(column: string): void {
    const current = this.result();
    this.descending = current?.sort === column && !current.descending;
    this.sort = column;
    void this.load(1);
  }

  protected onPageClick(page: number): void {
    void this.load(page);
  }

  protected onReloadClick(): void {
    void this.load(this.result()?.page ?? 1);
  }

  protected onOpenAsQueryClick(): void {
    const table = this.table();
    if (table && this.state.insertSql(buildSelect(table, this.sort, this.descending))) {
      this.state.view.set('query');
    }
  }

  private open(name: string | null): void {
    this.requestNumber++;
    this.sort = null;
    this.descending = false;
    this.appliedFilters = [];
    this.filters.set([]);
    this.result.set(null);
    this.error.set(null);
    this.loading.set(false);
    if (name) {
      // Aus einer langen Liste heraus geöffnet, stünde man sonst mitten im Inhalt.
      if (this.host.getBoundingClientRect().top < 0) {
        this.host.scrollIntoView();
      }
      void this.load(1);
    }
  }

  private async load(page: number): Promise<void> {
    const table = this.table();
    if (!table) {
      return;
    }

    const request = ++this.requestNumber;
    this.loading.set(true);
    this.error.set(null);
    try {
      const result = await this.api.getRows(table.name, {
        page,
        pageSize: PAGE_SIZE,
        sort: this.sort,
        descending: this.descending,
        filters: this.appliedFilters,
      });
      if (request === this.requestNumber) {
        this.result.set(result);
      }
    } catch (error) {
      console.error('Zeilen konnten nicht geladen werden.', error);
      if (request === this.requestNumber) {
        this.result.set(null);
        this.error.set(describeError(error));
      }
    } finally {
      if (request === this.requestNumber) {
        this.loading.set(false);
      }
    }
  }
}
