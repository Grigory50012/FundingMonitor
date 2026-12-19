using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FundingMonitor.HistoricalRates.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSpecialRateFlag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsSpecial",
                schema: "historical_rates",
                table: "HistoricalFundingRates",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsSpecial",
                schema: "historical_rates",
                table: "HistoricalFundingRates");
        }
    }
}
