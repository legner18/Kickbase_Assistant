using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace KickbaseAssistant.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MultiUserKickbaseLogin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SquadPlayerScores_LeagueId_OverallScore",
                table: "SquadPlayerScores");

            migrationBuilder.DropIndex(
                name: "IX_SellAlerts_PlayerId_Signal_CreatedAt",
                table: "SellAlerts");

            migrationBuilder.DropIndex(
                name: "IX_PlayerSaleLocks_LeagueId_PlayerId",
                table: "PlayerSaleLocks");

            migrationBuilder.DropIndex(
                name: "IX_PlayerMarkings_LeagueId_PlayerId",
                table: "PlayerMarkings");

            migrationBuilder.DropIndex(
                name: "IX_OwnMarketOffers_LeagueId_PlayerId",
                table: "OwnMarketOffers");

            migrationBuilder.DropIndex(
                name: "IX_LeagueBalanceStatuses_LeagueId",
                table: "LeagueBalanceStatuses");

            migrationBuilder.DropIndex(
                name: "IX_BalanceAlertsSent_LeagueId_MatchdayNumber_Window",
                table: "BalanceAlertsSent");

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "SquadPlayerScores",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "SellAlerts",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "PushDevices",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "PlayerSaleLocks",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "PlayerMarkings",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "OwnMarketOffers",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "LeagueBalanceStatuses",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "BalanceAlertsSent",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "AuthSessions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DeviceName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Client = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastUsedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuthSessions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LeagueMembers",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    LeagueId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    UserId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeagueMembers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EncryptedPassword = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    IsAdmin = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastLoginAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CredentialsRejectedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                });

            // Übernahme aus der Zeit mit einem Konto: Der bisherige Besitzer (Leagues.OwnUserId) wird
            // Mitglied seiner Ligen und Besitzer aller bisherigen Benutzerdaten. Sein Konto selbst
            // (Users) entsteht erst bei der ersten Anmeldung und wird dann Admin.
            migrationBuilder.Sql(@"
                INSERT INTO ""LeagueMembers"" (""LeagueId"", ""UserId"", ""IsActive"")
                SELECT ""Id"", ""OwnUserId"", ""IsActive"" FROM ""Leagues"" WHERE ""OwnUserId"" <> '';

                UPDATE ""SquadPlayerScores"" t SET ""UserId"" = l.""OwnUserId"" FROM ""Leagues"" l WHERE l.""Id"" = t.""LeagueId"";
                UPDATE ""PlayerSaleLocks"" t SET ""UserId"" = l.""OwnUserId"" FROM ""Leagues"" l WHERE l.""Id"" = t.""LeagueId"";
                UPDATE ""PlayerMarkings"" t SET ""UserId"" = l.""OwnUserId"" FROM ""Leagues"" l WHERE l.""Id"" = t.""LeagueId"";
                UPDATE ""OwnMarketOffers"" t SET ""UserId"" = l.""OwnUserId"" FROM ""Leagues"" l WHERE l.""Id"" = t.""LeagueId"";
                UPDATE ""LeagueBalanceStatuses"" t SET ""UserId"" = l.""OwnUserId"" FROM ""Leagues"" l WHERE l.""Id"" = t.""LeagueId"";
                UPDATE ""BalanceAlertsSent"" t SET ""UserId"" = l.""OwnUserId"" FROM ""Leagues"" l WHERE l.""Id"" = t.""LeagueId"";

                -- Ohne Liga-Bezug: gehören dem bisherigen (einzigen) Besitzer.
                UPDATE ""SellAlerts"" SET ""UserId"" = COALESCE((SELECT ""OwnUserId"" FROM ""Leagues"" WHERE ""OwnUserId"" <> '' ORDER BY ""IsActive"" DESC LIMIT 1), '');
                UPDATE ""PushDevices"" SET ""UserId"" = COALESCE((SELECT ""OwnUserId"" FROM ""Leagues"" WHERE ""OwnUserId"" <> '' ORDER BY ""IsActive"" DESC LIMIT 1), '');
            ");

            migrationBuilder.DropColumn(
                name: "OwnUserId",
                table: "Leagues");

            migrationBuilder.CreateIndex(
                name: "IX_SquadPlayerScores_LeagueId_UserId_OverallScore",
                table: "SquadPlayerScores",
                columns: new[] { "LeagueId", "UserId", "OverallScore" });

            migrationBuilder.CreateIndex(
                name: "IX_SellAlerts_PlayerId",
                table: "SellAlerts",
                column: "PlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_SellAlerts_UserId_PlayerId_Signal_CreatedAt",
                table: "SellAlerts",
                columns: new[] { "UserId", "PlayerId", "Signal", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PushDevices_UserId",
                table: "PushDevices",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_PlayerSaleLocks_LeagueId_UserId_PlayerId",
                table: "PlayerSaleLocks",
                columns: new[] { "LeagueId", "UserId", "PlayerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlayerMarkings_LeagueId_UserId_PlayerId",
                table: "PlayerMarkings",
                columns: new[] { "LeagueId", "UserId", "PlayerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OwnMarketOffers_LeagueId_UserId_PlayerId",
                table: "OwnMarketOffers",
                columns: new[] { "LeagueId", "UserId", "PlayerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LeagueBalanceStatuses_LeagueId_UserId",
                table: "LeagueBalanceStatuses",
                columns: new[] { "LeagueId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BalanceAlertsSent_LeagueId_UserId_MatchdayNumber_Window",
                table: "BalanceAlertsSent",
                columns: new[] { "LeagueId", "UserId", "MatchdayNumber", "Window" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuthSessions_TokenHash",
                table: "AuthSessions",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuthSessions_UserId",
                table: "AuthSessions",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_LeagueMembers_LeagueId_UserId",
                table: "LeagueMembers",
                columns: new[] { "LeagueId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LeagueMembers_UserId",
                table: "LeagueMembers",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Users_Email",
                table: "Users",
                column: "Email");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SquadPlayerScores_LeagueId_UserId_OverallScore",
                table: "SquadPlayerScores");

            migrationBuilder.DropIndex(
                name: "IX_SellAlerts_PlayerId",
                table: "SellAlerts");

            migrationBuilder.DropIndex(
                name: "IX_SellAlerts_UserId_PlayerId_Signal_CreatedAt",
                table: "SellAlerts");

            migrationBuilder.DropIndex(
                name: "IX_PushDevices_UserId",
                table: "PushDevices");

            migrationBuilder.DropIndex(
                name: "IX_PlayerSaleLocks_LeagueId_UserId_PlayerId",
                table: "PlayerSaleLocks");

            migrationBuilder.DropIndex(
                name: "IX_PlayerMarkings_LeagueId_UserId_PlayerId",
                table: "PlayerMarkings");

            migrationBuilder.DropIndex(
                name: "IX_OwnMarketOffers_LeagueId_UserId_PlayerId",
                table: "OwnMarketOffers");

            migrationBuilder.DropIndex(
                name: "IX_LeagueBalanceStatuses_LeagueId_UserId",
                table: "LeagueBalanceStatuses");

            migrationBuilder.DropIndex(
                name: "IX_BalanceAlertsSent_LeagueId_UserId_MatchdayNumber_Window",
                table: "BalanceAlertsSent");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "SquadPlayerScores");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "SellAlerts");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "PushDevices");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "PlayerSaleLocks");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "PlayerMarkings");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "OwnMarketOffers");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "LeagueBalanceStatuses");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "BalanceAlertsSent");

            migrationBuilder.AddColumn<string>(
                name: "OwnUserId",
                table: "Leagues",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql(@"
                UPDATE ""Leagues"" l SET ""OwnUserId"" = m.""UserId""
                FROM (SELECT DISTINCT ON (""LeagueId"") ""LeagueId"", ""UserId"" FROM ""LeagueMembers"" ORDER BY ""LeagueId"", ""IsActive"" DESC, ""Id"") m
                WHERE m.""LeagueId"" = l.""Id"";
            ");

            migrationBuilder.DropTable(
                name: "AuthSessions");

            migrationBuilder.DropTable(
                name: "LeagueMembers");

            migrationBuilder.DropTable(
                name: "Users");

            migrationBuilder.CreateIndex(
                name: "IX_SquadPlayerScores_LeagueId_OverallScore",
                table: "SquadPlayerScores",
                columns: new[] { "LeagueId", "OverallScore" });

            migrationBuilder.CreateIndex(
                name: "IX_SellAlerts_PlayerId_Signal_CreatedAt",
                table: "SellAlerts",
                columns: new[] { "PlayerId", "Signal", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PlayerSaleLocks_LeagueId_PlayerId",
                table: "PlayerSaleLocks",
                columns: new[] { "LeagueId", "PlayerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlayerMarkings_LeagueId_PlayerId",
                table: "PlayerMarkings",
                columns: new[] { "LeagueId", "PlayerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OwnMarketOffers_LeagueId_PlayerId",
                table: "OwnMarketOffers",
                columns: new[] { "LeagueId", "PlayerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LeagueBalanceStatuses_LeagueId",
                table: "LeagueBalanceStatuses",
                column: "LeagueId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BalanceAlertsSent_LeagueId_MatchdayNumber_Window",
                table: "BalanceAlertsSent",
                columns: new[] { "LeagueId", "MatchdayNumber", "Window" },
                unique: true);
        }
    }
}
