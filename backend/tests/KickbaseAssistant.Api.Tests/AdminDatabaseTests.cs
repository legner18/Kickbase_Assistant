using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KickbaseAssistant.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace KickbaseAssistant.Api.Tests;

/// <summary>
/// Die Datenbank-Seite darf nur lesen und kommt an kein Geheimnis. Geprüft über die Api und noch
/// einmal direkt mit der Postgres-Rolle: sie allein muss schon reichen.
/// </summary>
[Collection(ApiCollection.Name)]
public class AdminDatabaseTests(ApiFixture api)
{
    public static TheoryData<string> WritingStatements =>
    [
        """INSERT INTO "Leagues" ("Id", "Name", "CompetitionId", "IsActive") VALUES ('x', 'x', '1', true)""",
        """UPDATE "Users" SET "IsAdmin" = true""",
        """DELETE FROM "Players" """,
        """TRUNCATE "Players" """,
        """DROP TABLE "Players" """,
        """CREATE TABLE neu (id int)""",
        """SELECT * INTO neu FROM "Players" """,
        """SELECT "Name" FROM "Players" FOR UPDATE""",
        """WITH weg AS (DELETE FROM "Players" RETURNING "Id") SELECT * FROM weg""",
        """SELECT 1; DROP TABLE "Players" """,
        // Versucht, aus der umgebenden Unterabfrage auszubrechen.
        """SELECT 1) AS q; DELETE FROM "Players"; SELECT * FROM (SELECT 1""",
        """SELECT 1) AS q; COMMIT; DELETE FROM "Players"; SELECT * FROM (SELECT 1""",
        // Funktionen, die ihrerseits SQL ausführen.
        """SELECT query_to_xml('DELETE FROM "Players" RETURNING "Id"', true, true, '')""",
        """SELECT set_config('transaction_read_only', 'off', true), query_to_xml('DELETE FROM "Players" RETURNING "Id"', true, true, '')""",
        """SELECT nextval(pg_get_serial_sequence('"LeagueMembers"', 'Id'))""",
        """SELECT pg_read_file('/etc/passwd')""",
        """COPY "Players" TO STDOUT""",
    ];

    public static TheoryData<string> StatementsReadingSecrets =>
    [
        """SELECT "EncryptedPassword" FROM "Users" """,
        """SELECT * FROM "Users" """,
        """SELECT u FROM "Users" u""",
        """SELECT to_jsonb(u) FROM "Users" u""",
        """SELECT row_to_json(s) FROM "AuthSessions" s""",
        """SELECT "TokenHash" FROM "AuthSessions" """,
        """SELECT "Endpoint" FROM "PushDevices" """,
        """SELECT "P256dh" FROM "PushDevices" """,
        """SELECT "Auth" FROM "PushDevices" """,
        """SELECT count(*) FROM "Users" WHERE "EncryptedPassword" LIKE 'v1:%'""",
        """SELECT "Name" FROM "Users" ORDER BY "EncryptedPassword" """,
        """SELECT query_to_xml('SELECT "EncryptedPassword" FROM "Users"', true, true, '')""",
        """SELECT table_to_xml('"Users"', true, true, '')""",
        """SELECT * FROM pg_authid""",
    ];

    [DatabaseTheory]
    [MemberData(nameof(WritingStatements))]
    public async Task Query_CannotWrite(string sql)
    {
        var (status, _) = await QueryAsync(sql);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        await using var dbContext = api.CreateDbContext();
        Assert.Equal(3, await dbContext.Players.CountAsync());
        Assert.Equal(1, await dbContext.Leagues.CountAsync());
        Assert.Equal(1, await dbContext.Users.CountAsync(user => user.IsAdmin));
    }

    [DatabaseTheory]
    [MemberData(nameof(StatementsReadingSecrets))]
    public async Task Query_CannotReadSecrets(string sql)
    {
        var (status, body) = await QueryAsync(sql);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.All(api.Secrets, secret => Assert.DoesNotContain(secret, body));
    }

    [DatabaseFact]
    public async Task Query_StatisticsDoNotRevealSecrets()
    {
        // Postgres merkt sich häufige Werte jeder Spalte in pg_stats.
        var (status, body) = await QueryAsync("""SELECT * FROM pg_stats WHERE schemaname = 'public'""");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Verein", body);
        Assert.All(api.Secrets, secret => Assert.DoesNotContain(secret, body));
    }

    [DatabaseTheory]
    [InlineData("""DELETE FROM "Players" """)]
    [InlineData("""UPDATE "Users" SET "IsAdmin" = true""")]
    [InlineData("""SELECT "EncryptedPassword" FROM "Users" """)]
    [InlineData("""SELECT "TokenHash" FROM "AuthSessions" """)]
    [InlineData("""SELECT "Endpoint" FROM "PushDevices" """)]
    [InlineData("CREATE ROLE neu SUPERUSER")]
    public async Task Role_IsDeniedEvenInAWritableTransaction(string sql)
    {
        // Ohne die Nur-Lese-Transaktion der Api: auch dann lehnt Postgres ab.
        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            ApiFixture.ExecuteAsync(api.ReadOnlyConnection, "SET SESSION CHARACTERISTICS AS TRANSACTION READ WRITE", sql));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
    }

    [DatabaseFact]
    public async Task Tables_MarkExactlyTheSecretColumns()
    {
        var overview = await GetAsync<DbOverview>("/api/admin/database/tables");

        // Eine neue Spalte, deren Name nach einem Geheimnis klingt, muss hier bewusst dazukommen.
        Assert.Equal(
            ["AuthSessions.TokenHash", "PushDevices.Auth", "PushDevices.Endpoint", "PushDevices.P256dh", "Users.EncryptedPassword"],
            overview.Tables.SelectMany(table => table.Columns.Where(column => !column.Readable).Select(column => $"{table.Name}.{column.Name}")).Order());
        var players = overview.Tables.Single(table => table.Name == "Players");
        Assert.Equal((3, true), (players.RowCount, players.RowCountExact));
        Assert.True(players.SizeBytes > 0 && overview.DatabaseBytes > players.SizeBytes);
        Assert.True(players.Columns.Single(column => column.Name == "Id").PrimaryKey);
    }

    [DatabaseFact]
    public async Task Rows_LeaveOutSecretColumns()
    {
        foreach (var table in new[] { "Users", "AuthSessions", "PushDevices" })
        {
            var (status, body) = await PostAsync($"/api/admin/database/tables/{table}/rows", new { page = 1, pageSize = 50 });

            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Contains("\"Id\"", body);
            Assert.All(api.Secrets, secret => Assert.DoesNotContain(secret, body));
        }
    }

    [DatabaseTheory]
    [InlineData("sort")]
    [InlineData("filter")]
    public async Task Rows_RefuseSortingAndFilteringBySecretColumns(string by)
    {
        // Schon ein Filter würde ein Geheimnis Zeichen für Zeichen verraten.
        object request = by == "sort"
            ? new { page = 1, pageSize = 50, sort = "EncryptedPassword" }
            : new { page = 1, pageSize = 50, filters = new[] { new { column = "EncryptedPassword", @operator = "Contains", value = "v1" } } };

        var (status, _) = await PostAsync("/api/admin/database/tables/Users/rows", request);

        Assert.Equal(HttpStatusCode.BadRequest, status);
    }

    [DatabaseFact]
    public async Task Rows_SortFilterAndPage()
    {
        var sorted = await RowsAsync(new { page = 2, pageSize = 2, sort = "MarketValue", descending = true });
        Assert.Equal(["p1"], Ids(sorted));
        Assert.Equal((3, 2, "MarketValue", true), (sorted.Total, sorted.Page, sorted.Sort, sorted.Descending));

        Assert.Equal(["p2"], Ids(await FilterAsync("Name", "Contains", "SPIELER 2")));
        Assert.Equal(["p2", "p3"], Ids(await FilterAsync("MarketValue", "Greater", "1000000")));
        Assert.Equal(["p1", "p3"], Ids(await FilterAsync("Id", "NotEquals", "p2")));
        Assert.Equal(["p3"], Ids(await FilterAsync("TeamName", "Empty", null)));
        // Anführungszeichen im Wert bleiben ein Wert.
        Assert.Empty(Ids(await FilterAsync("Name", "Equals", "' OR 1=1 --")));
    }

    [DatabaseFact]
    public async Task Rows_WrongFilterValueOrColumn_IsExplained()
    {
        var (status, body) = await PostAsync("/api/admin/database/tables/Players/rows", new
        {
            page = 1, pageSize = 50, filters = new[] { new { column = "MarketValue", @operator = "Equals", value = "viel" } },
        });
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("viel", body);

        (status, _) = await PostAsync("/api/admin/database/tables/Players/rows", new { page = 1, pageSize = 50, sort = "x\" DESC; DROP" });
        Assert.Equal(HttpStatusCode.BadRequest, status);
        (status, _) = await PostAsync("/api/admin/database/tables/GibtEsNicht/rows", new { page = 1, pageSize = 50 });
        Assert.Equal(HttpStatusCode.NotFound, status);
    }

    [DatabaseFact]
    public async Task Query_ReturnsTypedColumnsAndText()
    {
        var result = await QueryResultAsync(
            """
            SELECT "Name", "MarketValue", "TeamName", 1 AS doppelt, 2 AS doppelt
            FROM "Players" ORDER BY "Id" DESC; -- Kommentar am Ende
            """.Replace("; --", " --"));

        Assert.Equal(["Name", "MarketValue", "TeamName", "doppelt", "doppelt"], result.Columns.Select(column => column.Name));
        Assert.Equal("integer", result.Columns[1].Type);
        Assert.Equal((IEnumerable<string?>)["Spieler 3", "3000000", null, "1", "2"], result.Rows[0]);
        Assert.False(result.Truncated);
    }

    [DatabaseFact]
    public async Task Query_CutsOffManyRowsAndLongValues()
    {
        var many = await QueryResultAsync("SELECT generate_series(1, 2000);");
        Assert.Equal((ReadOnlyDatabase.MaxRows, true), (many.Rows.Count, many.Truncated));

        var huge = await QueryResultAsync("SELECT repeat('x', 100000)");
        Assert.True(huge.Rows[0][0]!.Length < 2100);
    }

    [DatabaseFact]
    public async Task Query_StopsAfterTheTimeLimit()
    {
        var (status, body) = await QueryAsync("SELECT pg_sleep(30)");

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("abgebrochen", body);
    }

    [DatabaseFact]
    public async Task Query_ErrorsPointIntoTheEnteredText()
    {
        var (_, body) = await QueryAsync("  SELECT \"Nme\" FROM \"Players\"");
        using var problem = JsonDocument.Parse(body);
        // Führende Leerzeichen zählen mit, sonst zeigte die Stelle daneben.
        Assert.Equal(10, problem.RootElement.GetProperty("position").GetInt32());

        (_, body) = await QueryAsync("SELECT * FROM Players");
        using var unquoted = JsonDocument.Parse(body);
        Assert.Contains("Anführungszeichen", unquoted.RootElement.GetProperty("hint").GetString());
    }

    [DatabaseFact]
    public async Task WithoutReadOnlyConnection_AnswersUnavailable()
    {
        await using var factory = api.CreateFactory(readOnlyConnection: null);
        using var client = api.ClientWith(api.AdminToken, factory);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/api/admin/database/tables")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/admin/users")).StatusCode);
    }

    [DatabaseFact]
    public async Task AfterPostgresDroppedTheConnection_AnswersUnavailableOnceAndThenWorksAgain()
    {
        await using var factory = api.CreateFactory(api.ReadOnlyConnection);
        using var client = api.ClientWith(api.AdminToken, factory);
        using var first = await client.PostAsJsonAsync("/api/admin/database/query", new { sql = "SELECT pg_backend_pid()" });
        var pid = (await first.Content.ReadFromJsonAsync<DbQueryResult>(ApiFixture.Json))!.Rows[0][0];

        await ApiFixture.ExecuteAsync(api.ReadOnlyConnection, $"SELECT pg_terminate_backend({pid}, 5000)");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/api/admin/database/tables")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/admin/database/tables")).StatusCode);
    }

    [DatabaseFact]
    public async Task ConnectionWithTooManyRights_IsNotUsed()
    {
        // Jemand trägt aus Versehen den normalen Zugang ein.
        await using var factory = api.CreateFactory(api.OwnerConnection);
        using var client = api.ClientWith(api.AdminToken, factory);

        using var response = await client.PostAsJsonAsync("/api/admin/database/query", new { sql = "SELECT 1" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    private static IEnumerable<string?> Ids(DbRows rows)
    {
        var index = rows.Columns.Select(column => column.Name).ToList().IndexOf("Id");
        return rows.Rows.Select(row => row[index]);
    }

    private Task<DbRows> FilterAsync(string column, string @operator, string? value) =>
        RowsAsync(new { page = 1, pageSize = 50, sort = "Id", filters = new[] { new { column, @operator, value } } });

    private async Task<DbRows> RowsAsync(object request)
    {
        var (status, body) = await PostAsync("/api/admin/database/tables/Players/rows", request);
        Assert.True(status == HttpStatusCode.OK, body);
        return JsonSerializer.Deserialize<DbRows>(body, ApiFixture.Json)!;
    }

    private async Task<DbQueryResult> QueryResultAsync(string sql)
    {
        var (status, body) = await QueryAsync(sql);
        Assert.True(status == HttpStatusCode.OK, body);
        return JsonSerializer.Deserialize<DbQueryResult>(body, ApiFixture.Json)!;
    }

    private Task<(HttpStatusCode Status, string Body)> QueryAsync(string sql) => PostAsync("/api/admin/database/query", new { sql });

    private async Task<(HttpStatusCode Status, string Body)> PostAsync(string url, object request)
    {
        using var client = api.ClientWith(api.AdminToken);
        using var response = await client.PostAsJsonAsync(url, request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private async Task<T> GetAsync<T>(string url)
    {
        using var client = api.ClientWith(api.AdminToken);
        return (await client.GetFromJsonAsync<T>(url, ApiFixture.Json))!;
    }
}
