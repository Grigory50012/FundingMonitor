using Microsoft.EntityFrameworkCore;

namespace FundingMonitor.Positions.Persistence;

public sealed class PositionsDbContext(DbContextOptions<PositionsDbContext> options) : DbContext(options)
{
    internal const string Schema = "positions";

    internal DbSet<PositionDb> Positions => Set<PositionDb>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<PositionDb>(entity =>
        {
            entity.ToTable("Positions");
            entity.HasKey(item => item.Id);
            // The page lists open positions: those without a closing time.
            entity.HasIndex(item => item.ClosedAtUtc);
            entity.Property(item => item.Symbol).HasMaxLength(PositionDb.MaxSymbolLength);
            entity.Property(item => item.ShortExchange).HasMaxLength(32);
            entity.Property(item => item.ShortSymbol).HasMaxLength(PositionDb.MaxSymbolLength);
            entity.Property(item => item.LongExchange).HasMaxLength(32);
            entity.Property(item => item.LongSymbol).HasMaxLength(PositionDb.MaxSymbolLength);
            entity.Property(item => item.ShortQuantity).HasPrecision(28, 12);
            entity.Property(item => item.LongQuantity).HasPrecision(28, 12);
            entity.Property(item => item.ShortEntryPrice).HasPrecision(28, 12);
            entity.Property(item => item.LongEntryPrice).HasPrecision(28, 12);
            entity.Property(item => item.Note).HasMaxLength(PositionDb.MaxNoteLength);
        });
    }
}
