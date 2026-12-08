using Microsoft.EntityFrameworkCore;

namespace FundingMonitor.HistoricalRates.Persistence;

public sealed class HistoricalRatesDbContext(
    DbContextOptions<HistoricalRatesDbContext> options) : DbContext(options)
{
    internal DbSet<HistoricalFundingRateDb> HistoricalFundingRates => Set<HistoricalFundingRateDb>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("historical_rates");
        modelBuilder.Entity<HistoricalFundingRateDb>(entity =>
        {
            entity.ToTable("HistoricalFundingRates");
            // The key also serves lookups by exchange and symbol: they are its leading columns.
            entity.HasKey(item => new { item.Exchange, item.NormalizedSymbol, item.FundingTime });
            entity.HasIndex(item => item.FundingTime);
            entity.Property(item => item.Exchange).HasMaxLength(32);
            entity.Property(item => item.NormalizedSymbol).HasMaxLength(64);
            entity.Property(item => item.FundingRate).HasPrecision(20, 12);
        });
    }
}
