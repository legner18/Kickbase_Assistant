using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KickbaseAssistant.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class LineupStartProbability : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "StartProbability",
                table: "LineupPredictions",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_LineupPredictions_PlayerId_ScrapedAt",
                table: "LineupPredictions",
                columns: new[] { "PlayerId", "ScrapedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LineupPredictions_PlayerId_ScrapedAt",
                table: "LineupPredictions");

            migrationBuilder.DropColumn(
                name: "StartProbability",
                table: "LineupPredictions");
        }
    }
}
