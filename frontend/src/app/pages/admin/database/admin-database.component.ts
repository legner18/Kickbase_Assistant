import { HttpErrorResponse } from '@angular/common/http';
import { Component, OnInit, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { AdminApiService } from '../admin-api.service';
import { BytesPipe, describeError } from '../admin-format';
import { AdminLoadErrorComponent } from '../admin-load-error.component';
import { DbOverview } from '../admin-models';
import { AdminQueryComponent } from './admin-query.component';
import { AdminTableBrowserComponent } from './admin-table-browser.component';
import { DatabaseStateService } from './database-state.service';

/** Nur lesender Blick in die Datenbank: Tabellen durchblättern oder eine eigene Abfrage schreiben. */
@Component({
  selector: 'app-admin-database',
  imports: [AdminLoadErrorComponent, AdminQueryComponent, AdminTableBrowserComponent, BytesPipe],
  template: `
    @if (overview(); as data) {
      <div class="admin-bar">
        <div class="segmented" role="group" aria-label="Ansicht">
          <button type="button" [class.segmented-active]="state.view() === 'tables'" [attr.aria-pressed]="state.view() === 'tables'" (click)="state.view.set('tables')">
            Tabellen
          </button>
          <button type="button" [class.segmented-active]="state.view() === 'query'" [attr.aria-pressed]="state.view() === 'query'" (click)="state.view.set('query')">
            Eigene Abfrage
          </button>
        </div>
        <p>{{ data.tables.length }} Tabellen · {{ data.databaseBytes | bytes }} · nur lesend</p>
      </div>

      <!-- Beide bleiben stehen, damit beim Umschalten weder Seite und Filter noch das Ergebnis verloren gehen. -->
      <app-admin-table-browser [overview]="data" [hidden]="state.view() !== 'tables'" />
      <app-admin-query [overview]="data" [hidden]="state.view() !== 'query'" />
    } @else if (unavailable()) {
      <div class="card">
        <h2>Datenbank-Zugang fehlt</h2>
        <p>{{ unavailable() }}</p>
        <p class="muted">
          Der Admin-Bereich liest die Datenbank über einen eigenen Zugang, der nichts ändern und keine Passwörter oder
          Schlüssel sehen kann. Ohne ihn bleibt diese Seite leer, alles andere läuft normal.
        </p>
        <button type="button" (click)="load()">Erneut prüfen</button>
      </div>
    } @else if (loadError()) {
      <app-admin-load-error [message]="loadError()!" (retry)="load()" />
    } @else {
      <div class="card"><div class="skeleton" style="height: 320px"></div></div>
    }
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['../admin-shared.css'],
})
export class AdminDatabaseComponent implements OnInit {
  private readonly api = inject(AdminApiService);
  protected readonly state = inject(DatabaseStateService);

  protected readonly overview = signal<DbOverview | null>(null);
  protected readonly unavailable = signal<string | null>(null);
  protected readonly loadError = signal<string | null>(null);

  ngOnInit(): void {
    void this.load();
  }

  protected async load(): Promise<void> {
    this.unavailable.set(null);
    this.loadError.set(null);
    try {
      this.overview.set(await this.api.getTables());
    } catch (error) {
      console.error('Tabellen konnten nicht geladen werden.', error);
      const target = error instanceof HttpErrorResponse && error.status === 503 ? this.unavailable : this.loadError;
      target.set(describeError(error));
    }
  }
}
