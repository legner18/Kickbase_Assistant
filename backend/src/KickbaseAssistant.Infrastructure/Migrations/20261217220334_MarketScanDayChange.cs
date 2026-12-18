using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KickbaseAssistant.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MarketScanDayChange : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "DayChangeAbs",
                table: "MarketScanResults",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "DayChangePercent",
                table: "MarketScanResults",
                type: "double precision",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DayChangeAbs",
                table: "MarketScanResults");

            migrationBuilder.DropColumn(
                name: "DayChangePercent",
                table: "MarketScanResults");
        }
    }
}
