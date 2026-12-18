namespace KickbaseAssistant.Infrastructure.Database;

/// <param name="Readable">false: geheime Spalte, Postgres verweigert das Lesen.</param>
public record DbColumnInfo(string Name, string Type, bool Readable, bool PrimaryKey);

/// <param name="RowCountExact">false bei großen Tabellen: dann ist es die Schätzung von Postgres.</param>
public record DbTableInfo(string Name, long RowCount, bool RowCountExact, long SizeBytes, IReadOnlyList<DbColumnInfo> Columns);

public record DbOverview(long DatabaseBytes, int MaxRows, int TimeoutSeconds, IReadOnlyList<DbTableInfo> Tables);

public record DbResultColumn(string Name, string Type);

public enum DbFilterOperator
{
    Contains,
    Equals,
    NotEquals,
    Greater,
    Less,
    Empty,
    NotEmpty,
}

public record DbFilter(string Column, DbFilterOperator Operator, string? Value);

public record DbRowsRequest(int Page, int PageSize, string? Sort, bool Descending, IReadOnlyList<DbFilter>? Filters);

public record DbRows(
    IReadOnlyList<DbResultColumn> Columns, IReadOnlyList<string?[]> Rows, long Total,
    int Page, int PageSize, string? Sort, bool Descending, long DurationMs);

/// <param name="Truncated">Es gab mehr als <see cref="ReadOnlyDatabase.MaxRows"/> Zeilen.</param>
public record DbQueryResult(IReadOnlyList<DbResultColumn> Columns, IReadOnlyList<string?[]> Rows, bool Truncated, long DurationMs);

/// <summary>Der Nur-Lese-Zugang fehlt oder darf mehr, als er soll.</summary>
public class ReadOnlyDatabaseUnavailableException(string message) : Exception(message);

/// <summary>Die Abfrage geht so nicht; Text und Hinweis sind für den Benutzer bestimmt.</summary>
/// <param name="position">Stelle in der eingegebenen Abfrage, ab 1 gezählt.</param>
public class ReadOnlyQueryException(string message, string? hint = null, int? position = null) : Exception(message)
{
    public string? Hint => hint;
    public int? Position => position;
}
