import { HttpErrorResponse } from '@angular/common/http';
import { Component, ElementRef, computed, inject, input, signal, viewChild, ChangeDetectionStrategy } from '@angular/core';
import { AdminApiService } from '../admin-api.service';
import { DurationPipe, describeError, formatCount } from '../admin-format';
import { DbOverview, DbQueryResult } from '../admin-models';
import { AdminResultTableComponent, ResultColumn } from './admin-result-table.component';
import { DatabaseStateService } from './database-state.service';
import { EXAMPLE_QUERIES, SqlPlace, locate } from './sql-text';

interface QueryError {
  text: string;
  hint: string | null;
  place: SqlPlace | null;
}

function toQueryError(error: unknown, sql: string): QueryError {
  const details = error instanceof HttpErrorResponse ? error.error : null;
  return {
    text: describeError(error),
    hint: typeof details?.hint === 'string' ? details.hint : null,
    place: typeof details?.position === 'number' && details.position > 0 ? locate(sql, details.position) : null,
  };
}

@Component({
  selector: 'app-admin-query',
  imports: [AdminResultTableComponent, DurationPipe],
  templateUrl: './admin-query.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './admin-query.component.css',
})
export class AdminQueryComponent {
  readonly overview = input.required<DbOverview>();

  private readonly api = inject(AdminApiService);
  private readonly editor = viewChild.required<ElementRef<HTMLTextAreaElement>>('editor');
  protected readonly state = inject(DatabaseStateService);

  protected readonly examples = EXAMPLE_QUERIES;
  protected readonly running = signal(false);
  protected readonly result = signal<DbQueryResult | null>(null);
  protected readonly error = signal<QueryError | null>(null);

  protected readonly columns = computed<ResultColumn[]>(
    () => this.result()?.columns.map((column, index) => ({ ...column, index })) ?? [],
  );
  protected readonly rowsLabel = computed(() => formatCount(this.result()?.rows.length ?? 0, 'Zeile', 'Zeilen'));

  protected onSqlInput(event: Event): void {
    this.state.sql.set((event.target as HTMLTextAreaElement).value);
  }

  protected onExampleClick(sql: string): void {
    if (this.state.insertSql(sql)) {
      this.editor().nativeElement.focus();
    }
  }

  protected onShortcut(event: Event): void {
    event.preventDefault();
    void this.run();
  }

  protected async run(): Promise<void> {
    const sql = this.state.sql();
    if (this.running() || sql.trim() === '') {
      return;
    }

    this.running.set(true);
    this.error.set(null);
    try {
      this.result.set(await this.api.runQuery(sql));
    } catch (error) {
      this.result.set(null);
      this.error.set(toQueryError(error, sql));
    } finally {
      this.running.set(false);
    }
  }
}
