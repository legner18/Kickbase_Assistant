using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KickbaseAssistant.Infrastructure.Migrations
{
    /// <summary>
    /// Phase 4: drei neue Alarm-Arten (OfferReceived, TransferResult, LeagueTransfer). Ohne Migration
    /// wären sie für bestehende Geräte an. Liga-Transfers muss man selbst einschalten; Geräte, die
    /// bisher alle Alarme aus hatten, bekommen auch die beiden anderen neuen Arten stummgeschaltet.
    /// Nur Daten, keine Schemaänderung.
    /// </summary>
    public partial class Phase4MarketAlerts : Migration
    {
        // Die bisherigen sechs AlertKind-Bits (Lineup bis DailySummary).
        private const int OldAlertKindsMuted = 0b11_1111;

        // OfferReceived (Bit 6) und TransferResult (Bit 7).
        private const int MarketResultKinds = 0b1100_0000;

        // LeagueTransfer (Bit 8) - entspricht PushDevice.DefaultMutedAlerts.
        private const int LeagueTransferKind = 0b1_0000_0000;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"UPDATE \"PushDevices\" SET \"MutedAlerts\" = \"MutedAlerts\" | {MarketResultKinds} " +
                $"WHERE \"MutedAlerts\" & {OldAlertKindsMuted} = {OldAlertKindsMuted};");
            migrationBuilder.Sql(
                $"UPDATE \"PushDevices\" SET \"MutedAlerts\" = \"MutedAlerts\" | {LeagueTransferKind};");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"UPDATE \"PushDevices\" SET \"MutedAlerts\" = \"MutedAlerts\" & {OldAlertKindsMuted};");
        }
    }
}
