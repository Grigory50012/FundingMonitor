using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FundingMonitor.CurrentRates.Infrastructure.Persistence.Migrations;

public partial class AddFundingRateLimits : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "FundingRateCap",
            schema: "current_rates",
            table: "CurrentFundingRates",
            type: "numeric(20,12)",
            precision: 20,
            scale: 12,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "FundingRateFloor",
            schema: "current_rates",
            table: "CurrentFundingRates",
            type: "numeric(20,12)",
            precision: 20,
            scale: 12,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "FundingRateCap", schema: "current_rates", table: "CurrentFundingRates");
        migrationBuilder.DropColumn(name: "FundingRateFloor", schema: "current_rates", table: "CurrentFundingRates");
    }
}
