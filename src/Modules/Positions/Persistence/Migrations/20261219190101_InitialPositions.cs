using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FundingMonitor.Positions.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialPositions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "positions");

            migrationBuilder.CreateTable(
                name: "Positions",
                schema: "positions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Symbol = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ShortExchange = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ShortSymbol = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    LongExchange = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    LongSymbol = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ShortQuantity = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    LongQuantity = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    ShortEntryPrice = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    LongEntryPrice = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    OpenedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClosedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Positions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Positions_ClosedAtUtc",
                schema: "positions",
                table: "Positions",
                column: "ClosedAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Positions",
                schema: "positions");
        }
    }
}
