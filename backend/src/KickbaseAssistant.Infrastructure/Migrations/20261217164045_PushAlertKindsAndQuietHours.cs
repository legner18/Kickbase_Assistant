using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KickbaseAssistant.Infrastructure.Migrations
{
    /// <summary>
    /// Ersetzt den einen Schalter "AlertsEnabled" durch eine Bitmaske je Alarm-Art und ergänzt Ruhezeiten.
    /// Geräte, die bisher alle Alarme aus hatten, bekommen alle Arten stummgeschaltet.
    /// </summary>
    public partial class PushAlertKindsAndQuietHours : Migration
    {
        // Alle sechs AlertKind-Bits (Lineup, SellAlert, Balance, LiveEvent, LiveLead, DailySummary).
        private const int AllAlertKindsMuted = 0b11_1111;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MutedAlerts",
                table: "PushDevices",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql(
                $"UPDATE \"PushDevices\" SET \"MutedAlerts\" = {AllAlertKindsMuted} WHERE NOT \"AlertsEnabled\";");

            migrationBuilder.DropColumn(
                name: "AlertsEnabled",
                table: "PushDevices");

            migrationBuilder.AddColumn<bool>(
                name: "QuietHoursEnabled",
                table: "PushDevices",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "QuietFromHour",
                table: "PushDevices",
                type: "integer",
                nullable: false,
                defaultValue: 23);

            migrationBuilder.AddColumn<int>(
                name: "QuietToHour",
                table: "PushDevices",
                type: "integer",
                nullable: false,
                defaultValue: 7);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AlertsEnabled",
                table: "PushDevices",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.Sql(
                $"UPDATE \"PushDevices\" SET \"AlertsEnabled\" = FALSE WHERE \"MutedAlerts\" = {AllAlertKindsMuted};");

            migrationBuilder.DropColumn(
                name: "MutedAlerts",
                table: "PushDevices");

            migrationBuilder.DropColumn(
                name: "QuietHoursEnabled",
                table: "PushDevices");

            migrationBuilder.DropColumn(
                name: "QuietFromHour",
                table: "PushDevices");

            migrationBuilder.DropColumn(
                name: "QuietToHour",
                table: "PushDevices");
        }
    }
}
