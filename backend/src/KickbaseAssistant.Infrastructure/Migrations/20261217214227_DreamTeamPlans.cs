using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace KickbaseAssistant.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DreamTeamPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DreamTeamPlans",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    LeagueId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Formation = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Budget = table.Column<long>(type: "bigint", nullable: true),
                    UseOwnBudget = table.Column<bool>(type: "boolean", nullable: false),
                    IncludeInjured = table.Column<bool>(type: "boolean", nullable: false),
                    SlotPlayerIds = table.Column<string[]>(type: "text[]", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DreamTeamPlans", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DreamTeamPlans_LeagueId_UserId",
                table: "DreamTeamPlans",
                columns: new[] { "LeagueId", "UserId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DreamTeamPlans");
        }
    }
}
