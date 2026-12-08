using FundingMonitor.CurrentMarketData.CollectCurrentMarketData;
using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.CurrentMarketData.GetCurrentMarketData;
using FundingMonitor.CurrentMarketData.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FundingMonitor.CurrentMarketData;

public static class CurrentMarketDataModule
{
    extension(IServiceCollection services)
    {
        public void AddCurrentMarketDataModule(IConfiguration configuration)
        {
            services.TryAddSingleton(TimeProvider.System);
            services.AddCurrentMarketDataPersistence(configuration);
            services.AddScoped<ICurrentMarketDataRepository, CurrentMarketDataRepository>();

            services.AddScoped<ICurrentMarketDataModule, CurrentMarketDataReader>();
            services.AddControllers().AddApplicationPart(typeof(FundingRatesController).Assembly);

            services.AddOptions<CurrentDataCollectionOptions>()
                .Bind(configuration.GetSection(CurrentDataCollectionOptions.SectionName))
                .Validate(options => options.UpdateIntervalSeconds > 0, "UpdateIntervalSeconds must be positive.")
                .Validate(options => options.DeactivateMissingAfterMinutes > 0, "DeactivateMissingAfterMinutes must be positive.")
                .ValidateOnStart();
            services.AddScoped<CurrentFundingRateCollector>();
            services.AddHostedService<CurrentCollectionBackgroundService>();
        }

        public void AddCurrentMarketDataPersistence(IConfiguration configuration)
        {
            services.AddDbContextFactory<CurrentMarketDataDbContext>(options =>
                options.UseNpgsql(configuration.GetConnectionString("DefaultConnection"), npgsql =>
                    npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "current_rates")));
        }
    }
}
