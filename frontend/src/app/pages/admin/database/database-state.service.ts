import { Injectable, signal } from '@angular/core';

/** Ansicht und Abfragetext überstehen den Wechsel in einen anderen Reiter des Admin-Bereichs. */
@Injectable({ providedIn: 'root' })
export class DatabaseStateService {
  readonly view = signal<'tables' | 'query'>('tables');
  readonly sql = signal('');

  private lastInserted = '';

  /** Legt eine fertige Abfrage ins Feld. Selbst Getipptes geht dabei nur nach Rückfrage verloren. */
  insertSql(sql: string): boolean {
    const current = this.sql();
    const typed = current.trim() !== '' && current !== this.lastInserted;
    if (typed && !confirm('Deine Abfrage im Feld ersetzen?')) {
      return false;
    }
    this.lastInserted = sql;
    this.sql.set(sql);
    return true;
  }
}
