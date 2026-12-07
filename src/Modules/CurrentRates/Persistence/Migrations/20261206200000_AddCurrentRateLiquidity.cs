using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FundingMonitor.CurrentRates.Infrastructure.Persistence.Migrations;

public partial class AddCurrentRateLiquidity : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "Volume24hUsd",
            schema: "current_rates",
            table: "CurrentFundingRates",
            type: "numeric(24,2)",
            precision: 24,
            scale: 2,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "OpenInterestUsd",
            schema: "current_rates",
            table: "CurrentFundingRates",
            type: "numeric(24,2)",
            precision: 24,
            scale: 2,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "Volume24hUsd", schema: "current_rates", table: "CurrentFundingRates");
        migrationBuilder.DropColumn(name: "OpenInterestUsd", schema: "current_rates", table: "CurrentFundingRates");
    }
}
