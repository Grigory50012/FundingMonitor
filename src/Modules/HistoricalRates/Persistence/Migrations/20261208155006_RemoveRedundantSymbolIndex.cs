using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FundingMonitor.HistoricalRates.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveRedundantSymbolIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_HistoricalFundingRates_Exchange_NormalizedSymbol",
                schema: "historical_rates",
                table: "HistoricalFundingRates");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_HistoricalFundingRates_Exchange_NormalizedSymbol",
                schema: "historical_rates",
                table: "HistoricalFundingRates",
                columns: new[] { "Exchange", "NormalizedSymbol" });
        }
    }
}
