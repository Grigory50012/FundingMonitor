using Microsoft.EntityFrameworkCore;

namespace FundingMonitor.CurrentMarketData.Persistence;

public sealed class CurrentMarketDataDbContext(
    DbContextOptions<CurrentMarketDataDbContext> options) : DbContext(options)
{
    internal DbSet<CurrentFundingRateDb> CurrentFundingRates => Set<CurrentFundingRateDb>();
    internal DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // The schema keeps the module's former name (CurrentRates): renaming it would need a data migration.
        modelBuilder.HasDefaultSchema("current_rates");

        modelBuilder.Entity<CurrentFundingRateDb>(entity =>
        {
            entity.ToTable("CurrentFundingRates");
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.NormalizedSymbol, item.Exchange }).IsUnique();
            entity.HasIndex(item => new { item.IsActive, item.BaseAsset });
            entity.Property(item => item.Exchange).HasMaxLength(32);
            entity.Property(item => item.NormalizedSymbol).HasMaxLength(64);
            entity.Property(item => item.BaseAsset).HasMaxLength(32);
            entity.Property(item => item.QuoteAsset).HasMaxLength(32);
            entity.Property(item => item.BidPrice).HasPrecision(28, 12);
            entity.Property(item => item.AskPrice).HasPrecision(28, 12);
            entity.Property(item => item.Volume24hUsd).HasPrecision(24, 2);
            entity.Property(item => item.OpenInterestUsd).HasPrecision(24, 2);
            entity.Property(item => item.FundingRateCap).HasPrecision(20, 12);
            entity.Property(item => item.FundingRateFloor).HasPrecision(20, 12);
            entity.Property(item => item.MarkPrice).HasPrecision(28, 12);
            entity.Property(item => item.IndexPrice).HasPrecision(28, 12);
            entity.Property(item => item.FundingRate).HasPrecision(20, 12);
        });

        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable("OutboxMessages");
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.ProcessedOnUtc, item.OccurredOnUtc });
            entity.Property(item => item.Error).HasMaxLength(1000);
            entity.Property(item => item.Exchange).HasMaxLength(32);
            entity.Property(item => item.Symbol).HasMaxLength(64);
        });
    }
}
