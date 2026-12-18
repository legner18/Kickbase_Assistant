import { DbTable } from '../admin-models';
import { buildSelect, locate, quoteIdentifier } from './sql-text';

describe('sql-text', () => {
  const table: DbTable = {
    name: 'Users',
    rowCount: 2,
    rowCountExact: true,
    sizeBytes: 8192,
    columns: [
      { name: 'Id', type: 'text', readable: true, primaryKey: true },
      { name: 'EncryptedPassword', type: 'text', readable: false, primaryKey: false },
      { name: 'Name', type: 'text', readable: true, primaryKey: false },
    ],
  };

  it('verdoppelt Anführungszeichen in Namen', () => {
    expect(quoteIdentifier('a"b')).toBe('"a""b"');
  });

  it('nimmt nur lesbare Spalten', () => {
    expect(buildSelect(table, null, false)).toBe('SELECT "Id", "Name"\nFROM "Users"\nLIMIT 100');
  });

  it('übernimmt die Sortierung', () => {
    expect(buildSelect(table, 'Name', true)).toContain('ORDER BY "Name" DESC');
  });

  it('findet Zeile und Zeichen einer Fehlerstelle', () => {
    const sql = 'SELECT 1\nFRO "Users"';

    expect(locate(sql, 1)).toEqual({ line: 1, column: 1, marked: 'SELECT 1\n^' });
    expect(locate(sql, 10)).toEqual({ line: 2, column: 1, marked: 'FRO "Users"\n^' });
    expect(locate(sql, 14)).toEqual({ line: 2, column: 5, marked: 'FRO "Users"\n    ^' });
  });
});
