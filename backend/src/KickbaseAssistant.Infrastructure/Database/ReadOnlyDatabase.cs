using System.Data;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;

namespace KickbaseAssistant.Infrastructure.Database;

/// <summary>
/// Lesender Blick in die Datenbank für den Admin-Bereich: Tabellen durchblättern und eigene
/// SELECT-Abfragen. Läuft über eine eigene Postgres-Rolle (ConnectionStrings:ReadOnly, angelegt von
/// Database/readonly-role.sql), die nur lesen darf und keine Rechte auf Passwörter, Tokens und
/// Push-Schlüssel hat. Die Grenze zieht also Postgres und nicht eine Prüfung des Abfragetexts.
///
/// Dazu läuft jede Abfrage in einer nur lesenden Transaktion mit Zeitlimit, die am Ende immer
/// zurückgerollt wird, und holt höchstens <see cref="MaxRows"/> Zeilen. Hat der Zugang wider Erwarten
/// mehr Rechte (z. B. weil jemand den normalen Zugang eingetragen hat), bleibt die Seite aus.
/// </summary>
public sealed class ReadOnlyDatabase(IConfiguration configuration, ILogger<ReadOnlyDatabase> logger) : IAsyncDisposable
{
    public const string ConnectionName = "ReadOnly";
    public const int MaxRows = 500;
    public const int MaxPageSize = 200;
    public const int MaxSqlLength = 20_000;

    private const int MaxCellLength = 2000;
    private const int MaxPoolSize = 4;

    /// <summary>Bis hierhin wird exakt gezählt, darüber reicht in der Übersicht die Schätzung.</summary>
    private const long ExactCountUpTo = 50_000;

    private const string SecretColumnPattern =
        "password|passwd|secret|token|hash|credential|api_?key|private_?key|p256dh|endpoint|^auth$";

    private static readonly TimeSpan StatementTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(2);

    private readonly Lock _gate = new();
    private NpgsqlDataSource? _dataSource;
    private bool _verified;

    public async Task<DbOverview> GetOverviewAsync(CancellationToken ct)
    {
        await using var session = await OpenAsync(ct);
        var tables = await session.LoadTablesAsync(ct);
        var countable = tables.Where(table => table.EstimatedRows <= ExactCountUpTo && table.Columns.Any(column => column.Readable)).ToList();
        var counts = await session.CountAsync(countable.Select(table => table.Name).ToList(), ct);
        var databaseBytes = (long)(await session.ScalarAsync("SELECT pg_database_size(current_database())", [], ct))!;

        return new DbOverview(
            databaseBytes,
            MaxRows,
            (int)StatementTimeout.TotalSeconds,
            tables.Select(table => new DbTableInfo(
                    table.Name,
                    counts.TryGetValue(table.Name, out var count) ? count : table.EstimatedRows,
                    counts.ContainsKey(table.Name),
                    table.SizeBytes,
                    table.Columns.Select(column => new DbColumnInfo(column.Name, column.Type, column.Readable, column.PrimaryKey)).ToList()))
                .ToList());
    }

    /// <exception cref="ReadOnlyQueryException">Unbekannte Spalte oder unpassender Filterwert.</exception>
    /// <returns>null, wenn es die Tabelle nicht gibt.</returns>
    public async Task<DbRows?> GetRowsAsync(string tableName, DbRowsRequest request, CancellationToken ct)
    {
        await using var session = await OpenAsync(ct);
        var table = (await session.LoadTablesAsync(ct)).FirstOrDefault(candidate => candidate.Name == tableName);
        if (table is null)
        {
            return null;
        }

        var readable = table.Columns.Where(column => column.Readable).ToList();
        if (readable.Count == 0)
        {
            throw new ReadOnlyQueryException(
                "Für diese Tabelle fehlen die Leserechte.", "Neue Tabellen gibt erst das nächste Deploy frei.");
        }

        var page = Math.Max(request.Page, 1);
        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);
        var primaryKey = readable.Where(column => column.PrimaryKey).ToList();
        // Ohne Vorgabe nach dem Schlüssel, bei fortlaufenden Nummern die neuesten zuerst.
        var sort = request.Sort is null ? primaryKey.FirstOrDefault() ?? readable[0] : Find(request.Sort);
        var descending = request.Sort is null ? primaryKey is [{ IsNumeric: true }] : request.Descending;

        var parameters = new List<object>();
        var conditions = (request.Filters ?? []).Select(filter => Condition(Find(filter.Column), filter, parameters)).ToList();
        var source = $"FROM {Quote(table.Name)}{(conditions.Count == 0 ? "" : " WHERE " + string.Join(" AND ", conditions))}";
        // Der Schlüssel dahinter hält die Reihenfolge fest, sonst könnten Zeilen beim Blättern springen.
        var order = string.Join(", ", primaryKey.Where(column => column != sort).Select(column => Quote(column.Name))
            .Prepend($"{Quote(sort.Name)} {(descending ? "DESC NULLS LAST" : "ASC NULLS FIRST")}"));

        var started = Stopwatch.GetTimestamp();
        var total = (long)(await session.ScalarAsync($"SELECT count(*) {source}", parameters, ct))!;
        var columns = readable.Select(column => new DbResultColumn(column.Name, column.Type)).ToList();
        var rows = await session.ReadTextAsync(
            $"SELECT {string.Join(", ", readable.Select(column => AsText(Quote(column.Name))))} {source} " +
            $"ORDER BY {order} LIMIT {pageSize} OFFSET {(page - 1L) * pageSize}",
            parameters, ct);
        return new DbRows(columns, rows, total, page, pageSize, sort.Name, descending, ElapsedMs(started));

        TableColumn Find(string name) =>
            readable.FirstOrDefault(column => column.Name == name)
            ?? throw new ReadOnlyQueryException($"Die Spalte „{name}“ gibt es nicht oder sie ist geheim.");
    }

    /// <exception cref="ReadOnlyQueryException">Postgres lehnt die Abfrage ab oder sie dauert zu lange.</exception>
    public async Task<DbQueryResult> QueryAsync(string sql, CancellationToken ct)
    {
        var trimmedStart = sql.TrimStart();
        var query = trimmedStart.TrimEnd().TrimEnd(';').TrimEnd();
        if (query.Length == 0)
        {
            throw new ReadOnlyQueryException("Bitte eine Abfrage eingeben.");
        }

        if (sql.Length > MaxSqlLength)
        {
            throw new ReadOnlyQueryException($"Die Abfrage ist zu lang (höchstens {MaxSqlLength} Zeichen).");
        }

        await using var session = await OpenAsync(ct);
        var started = Stopwatch.GetTimestamp();

        // Die Abfrage läuft als Unterabfrage: so lassen sich die Zeilen begrenzen und alle Werte als
        // Text holen, und INSERT, UPDATE oder DROP sind dort schon syntaktisch nicht möglich. Der
        // Zeilenumbruch davor und dahinter hält einen Kommentar am Ende (-- …) in Schach.
        const string Opening = "SELECT * FROM (\n";
        var skipped = sql.Length - trimmedStart.Length;
        var columns = await session.DescribeAsync($"{Opening}{query}\n) AS q LIMIT $1", [0], ct, position =>
            position > Opening.Length && position <= Opening.Length + query.Length ? position - Opening.Length + skipped : null);
        if (columns.Count == 0)
        {
            return new DbQueryResult([], [], false, ElapsedMs(started));
        }

        // Eigene Namen für die Spalten, denn eine Abfrage darf zwei gleich benannte liefern.
        var names = columns.Select((_, index) => $"c{index}").ToList();
        var rows = await session.ReadTextAsync(
            $"SELECT {string.Join(", ", names.Select(AsText))} FROM (\n{query}\n) AS q({string.Join(", ", names)}) LIMIT $1",
            [MaxRows + 1], ct);
        var truncated = rows.Count > MaxRows;
        return new DbQueryResult(columns, truncated ? rows.Take(MaxRows).ToList() : rows, truncated, ElapsedMs(started));
    }

    public async ValueTask DisposeAsync()
    {
        if (_dataSource is not null)
        {
            await _dataSource.DisposeAsync();
        }
    }

    private static long ElapsedMs(long started) => (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;

    private static string Quote(string identifier) => $"\"{identifier.Replace("\"", "\"\"")}\"";

    /// <summary>Ein Zeichen mehr als erlaubt, damit sich ein gekürzter Wert erkennen lässt.</summary>
    private static string AsText(string column) => $"left({column}::text, {MaxCellLength + 1})";

    private static string Condition(TableColumn column, DbFilter filter, List<object> parameters)
    {
        var name = Quote(column.Name);
        switch (filter.Operator)
        {
            case DbFilterOperator.Empty:
                return $"({name} IS NULL OR {name}::text = '')";
            case DbFilterOperator.NotEmpty:
                return $"({name} IS NOT NULL AND {name}::text <> '')";
        }

        parameters.Add(filter.Value ?? string.Empty);
        var parameter = $"${parameters.Count}";
        return filter.Operator switch
        {
            DbFilterOperator.Contains => $"strpos(lower({name}::text), lower({parameter})) > 0",
            DbFilterOperator.Equals => $"{name} = {parameter}::{column.BaseType}",
            DbFilterOperator.NotEquals => $"{name} IS DISTINCT FROM {parameter}::{column.BaseType}",
            DbFilterOperator.Greater => $"{name} > {parameter}::{column.BaseType}",
            DbFilterOperator.Less => $"{name} < {parameter}::{column.BaseType}",
            _ => throw new ReadOnlyQueryException("Unbekannter Filter."),
        };
    }

    private async Task<Session> OpenAsync(CancellationToken ct)
    {
        var dataSource = GetDataSource();
        Session? session = null;
        try
        {
            session = new Session(await dataSource.OpenConnectionAsync(ct));
            await session.BeginAsync(ct);
            if (!_verified)
            {
                if (await session.HasTooManyRightsAsync(ct))
                {
                    logger.LogError(
                        "ConnectionStrings:{Name} darf mehr als lesen oder kommt an geheime Spalten - die Datenbank-Seite bleibt aus. Rolle mit Database/readonly-role.sql einrichten.",
                        ConnectionName);
                    throw new ReadOnlyDatabaseUnavailableException(
                        "Der eingetragene Zugang darf mehr als nur lesen und wird deshalb nicht benutzt.");
                }

                _verified = true;
            }

            return session;
        }
        catch (Exception ex)
        {
            if (session is not null)
            {
                await session.DisposeAsync();
            }

            // Nach einem Neustart von Postgres fällt eine tote Verbindung aus dem Vorrat erst beim ersten Befehl auf.
            if (ex is NpgsqlException or TimeoutException)
            {
                logger.LogWarning(ex, "Nur-Lese-Zugang zur Datenbank: Verbindung fehlgeschlagen.");
                throw new ReadOnlyDatabaseUnavailableException("Der Nur-Lese-Zugang zur Datenbank antwortet nicht.");
            }

            throw;
        }
    }

    private NpgsqlDataSource GetDataSource()
    {
        lock (_gate)
        {
            if (_dataSource is not null)
            {
                return _dataSource;
            }

            var connectionString = configuration.GetConnectionString(ConnectionName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new ReadOnlyDatabaseUnavailableException("Der Nur-Lese-Zugang zur Datenbank ist nicht eingerichtet.");
            }

            var settings = new NpgsqlConnectionStringBuilder(connectionString)
            {
                MaxPoolSize = MaxPoolSize,
                ApplicationName = "Kickbase Assistant Admin",
                Timezone = "Europe/Berlin",
                // Nur für den Fall, dass Postgres das eigene Zeitlimit nicht einhält.
                CommandTimeout = (int)StatementTimeout.TotalSeconds + 5,
            };
            return _dataSource = NpgsqlDataSource.Create(settings);
        }
    }

    private sealed record TableColumn(string Name, string Type, string BaseType, bool Readable, bool PrimaryKey, bool IsNumeric);

    private sealed record TableEntry(string Name, long EstimatedRows, long SizeBytes, IReadOnlyList<TableColumn> Columns);

    /// <summary>Eine Verbindung mit laufender Nur-Lese-Transaktion; am Ende wird immer zurückgerollt.</summary>
    private sealed class Session(NpgsqlConnection connection) : IAsyncDisposable
    {
        private NpgsqlTransaction? _transaction;

        public async Task BeginAsync(CancellationToken ct)
        {
            _transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            await using var command = new NpgsqlCommand(
                "SET TRANSACTION READ ONLY; " +
                $"SET LOCAL statement_timeout = '{(int)StatementTimeout.TotalMilliseconds}'; " +
                $"SET LOCAL lock_timeout = '{(int)LockTimeout.TotalMilliseconds}'",
                connection, _transaction);
            await command.ExecuteNonQueryAsync(ct);
        }

        /// <summary>Superuser, Schreibrechte oder lesbare Geheimnisse: dann ist es nicht die vorgesehene Rolle.</summary>
        public async Task<bool> HasTooManyRightsAsync(CancellationToken ct) =>
            (bool)(await ScalarAsync(
                """
                SELECT EXISTS (
                        SELECT FROM pg_roles
                        WHERE rolname = current_user AND (rolsuper OR rolcreaterole OR rolcreatedb OR rolbypassrls OR rolreplication))
                    OR EXISTS (
                        SELECT FROM pg_class class
                        WHERE class.relnamespace = 'public'::regnamespace AND class.relkind IN ('r', 'p')
                          AND has_table_privilege(class.oid, 'INSERT, UPDATE, DELETE, TRUNCATE'))
                    OR EXISTS (
                        SELECT FROM pg_attribute attribute
                        JOIN pg_class class ON class.oid = attribute.attrelid
                        JOIN pg_type type ON type.oid = attribute.atttypid
                        WHERE class.relnamespace = 'public'::regnamespace AND class.relkind IN ('r', 'p')
                          AND attribute.attnum > 0 AND NOT attribute.attisdropped
                          AND type.typcategory NOT IN ('B', 'D', 'N') AND attribute.attname ~* $1
                          AND has_column_privilege(class.oid, attribute.attnum, 'SELECT'))
                """,
                [SecretColumnPattern], ct))!;

        public async Task<IReadOnlyList<TableEntry>> LoadTablesAsync(CancellationToken ct)
        {
            var columns = new Dictionary<string, List<TableColumn>>();
            await using (var command = Command(
                """
                SELECT class.relname::text, attribute.attname::text,
                       format_type(attribute.atttypid, attribute.atttypmod), format_type(attribute.atttypid, NULL),
                       has_column_privilege(class.oid, attribute.attnum, 'SELECT'),
                       COALESCE(attribute.attnum = ANY (key.indkey), false),
                       type.typcategory = 'N'
                FROM pg_class class
                JOIN pg_attribute attribute ON attribute.attrelid = class.oid AND attribute.attnum > 0 AND NOT attribute.attisdropped
                JOIN pg_type type ON type.oid = attribute.atttypid
                LEFT JOIN pg_index key ON key.indrelid = class.oid AND key.indisprimary
                WHERE class.relnamespace = 'public'::regnamespace AND class.relkind IN ('r', 'p')
                ORDER BY class.relname, attribute.attnum
                """, []))
            await using (var reader = await command.ExecuteReaderAsync(ct))
            {
                while (await reader.ReadAsync(ct))
                {
                    var table = reader.GetString(0);
                    if (!columns.TryGetValue(table, out var list))
                    {
                        columns[table] = list = [];
                    }

                    list.Add(new TableColumn(
                        reader.GetString(1), reader.GetString(2), reader.GetString(3),
                        reader.GetBoolean(4), reader.GetBoolean(5), reader.GetBoolean(6)));
                }
            }

            var tables = new List<TableEntry>();
            await using (var command = Command(
                """
                SELECT class.relname::text, GREATEST(class.reltuples, 0)::bigint, pg_total_relation_size(class.oid)
                FROM pg_class class
                WHERE class.relnamespace = 'public'::regnamespace AND class.relkind IN ('r', 'p')
                """, []))
            await using (var reader = await command.ExecuteReaderAsync(ct))
            {
                while (await reader.ReadAsync(ct))
                {
                    var name = reader.GetString(0);
                    tables.Add(new TableEntry(name, reader.GetInt64(1), reader.GetInt64(2), columns.GetValueOrDefault(name) ?? []));
                }
            }

            return tables.OrderBy(table => table.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public async Task<IReadOnlyDictionary<string, long>> CountAsync(IReadOnlyList<string> tables, CancellationToken ct)
        {
            var counts = new Dictionary<string, long>();
            if (tables.Count == 0)
            {
                return counts;
            }

            var sql = string.Join(" UNION ALL ", tables.Select((table, index) => $"SELECT {index}, count(*) FROM {Quote(table)}"));
            await using var command = Command(sql, []);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                counts[tables[reader.GetInt32(0)]] = reader.GetInt64(1);
            }

            return counts;
        }

        public async Task<object?> ScalarAsync(string sql, IReadOnlyList<object> parameters, CancellationToken ct)
        {
            try
            {
                await using var command = Command(sql, parameters);
                return await command.ExecuteScalarAsync(ct);
            }
            catch (PostgresException ex)
            {
                throw Translate(ex, null);
            }
        }

        /// <summary>Spalten des Ergebnisses, ohne die Abfrage auszuführen.</summary>
        public async Task<IReadOnlyList<DbResultColumn>> DescribeAsync(
            string sql, IReadOnlyList<object> parameters, CancellationToken ct, Func<int, int?> mapPosition)
        {
            try
            {
                await using var command = Command(sql, parameters);
                await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SchemaOnly, ct);
                return Enumerable.Range(0, reader.FieldCount)
                    .Select(index => new DbResultColumn(reader.GetName(index), reader.GetDataTypeName(index)))
                    .ToList();
            }
            catch (PostgresException ex)
            {
                throw Translate(ex, mapPosition(ex.Position));
            }
        }

        public async Task<IReadOnlyList<string?[]>> ReadTextAsync(string sql, IReadOnlyList<object> parameters, CancellationToken ct)
        {
            try
            {
                await using var command = Command(sql, parameters);
                await using var reader = await command.ExecuteReaderAsync(ct);
                var rows = new List<string?[]>();
                while (await reader.ReadAsync(ct))
                {
                    var row = new string?[reader.FieldCount];
                    for (var index = 0; index < row.Length; index++)
                    {
                        row[index] = reader.IsDBNull(index) ? null : Shorten(reader.GetString(index));
                    }

                    rows.Add(row);
                }

                return rows;
            }
            catch (PostgresException ex)
            {
                throw Translate(ex, null);
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_transaction is not null)
            {
                // Dispose rollt zurück, auch nach einem Fehler.
                await _transaction.DisposeAsync();
            }

            await connection.DisposeAsync();
        }

        /// <summary>
        /// Immer mit $1-Parametern oder als einzelner Befehl: nur ohne Parameter zerlegt Npgsql einen Text
        /// an Strichpunkten in mehrere Befehle. Mit ihnen lehnt schon Postgres einen zweiten Befehl ab.
        /// </summary>
        private NpgsqlCommand Command(string sql, IReadOnlyList<object> parameters)
        {
            var command = new NpgsqlCommand(sql, connection, _transaction);
            foreach (var value in parameters)
            {
                command.Parameters.Add(new NpgsqlParameter
                {
                    Value = value,
                    NpgsqlDbType = value is int ? NpgsqlDbType.Integer : NpgsqlDbType.Text,
                });
            }

            return command;
        }

        private static string Shorten(string text) => text.Length <= MaxCellLength ? text : text[..MaxCellLength] + " … (gekürzt)";

        private static ReadOnlyQueryException Translate(PostgresException ex, int? position)
        {
            var text = ex.MessageText;
            return ex.SqlState switch
            {
                PostgresErrorCodes.InsufficientPrivilege => new ReadOnlyQueryException(
                    $"Kein Leserecht: {text}",
                    "Passwörter, Tokens und Push-Schlüssel sind gesperrt, SELECT * geht bei diesen Tabellen deshalb nicht. Nenne die übrigen Spalten einzeln, z. B. über „Als Abfrage öffnen“ bei der Tabelle.",
                    position),
                PostgresErrorCodes.QueryCanceled => new ReadOnlyQueryException(
                    string.Create(CultureInfo.InvariantCulture, $"Nach {StatementTimeout.TotalSeconds:0} Sekunden abgebrochen."),
                    "Grenze die Abfrage mit WHERE ein."),
                PostgresErrorCodes.LockNotAvailable => new ReadOnlyQueryException(
                    "Die Tabelle ist gerade gesperrt.", "Versuche es gleich noch einmal."),
                PostgresErrorCodes.ReadOnlySqlTransaction => new ReadOnlyQueryException("Hier geht nur Lesen.", null, position),
                PostgresErrorCodes.UndefinedTable or PostgresErrorCodes.UndefinedColumn => new ReadOnlyQueryException(
                    text, "Namen mit Großbuchstaben brauchen doppelte Anführungszeichen, z. B. \"Players\".\"TeamId\".", position),
                PostgresErrorCodes.SyntaxError => new ReadOnlyQueryException(
                    text, "Es geht genau eine SELECT-Abfrage.", position),
                _ => new ReadOnlyQueryException(text, ex.Hint, position),
            };
        }
    }
}
