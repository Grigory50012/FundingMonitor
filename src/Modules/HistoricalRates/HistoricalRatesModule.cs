using FundingMonitor.HistoricalRates.CheckHealth;
using FundingMonitor.HistoricalRates.CleanupHistoricalRates;
using FundingMonitor.HistoricalRates.CollectHistoricalRates;
using FundingMonitor.HistoricalRates.Contracts;
using FundingMonitor.HistoricalRates.GetFundingPayments;
using FundingMonitor.HistoricalRates.GetHistory;
using FundingMonitor.HistoricalRates.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FundingMonitor.HistoricalRates;

public static class HistoricalRatesModule
{
    extension(IServiceCollection services)
    {
        public void AddHistoricalRatesModule(IConfiguration configuration)
        {
            services.TryAddSingleton(TimeProvider.System);
            services.AddHistoricalRatesPersistence(configuration);
            services.AddSingleton<HistoryVersion>();
            services.AddScoped<IHistoricalRatesRepository, HistoricalRatesRepository>();
            services.AddScoped<IHistoricalRatesModule, HistoricalRatesReader>();
            services.AddHealthChecks().AddCheck<HistoryDatabaseHealthCheck>(HistoryDatabaseHealthCheck.Name);

            services.AddControllers().AddApplicationPart(typeof(HistoryController).Assembly);

            services.AddOptions<HistoricalDataCollectionOptions>()
                .Bind(configuration.GetSection(HistoricalDataCollectionOptions.SectionName))
                // Zero would stop history collection without any error.
                .Validate(options => options.DefaultConcurrencyPerExchange > 0, "DefaultConcurrencyPerExchange must be positive.")
                .ValidateOnStart();
            services.AddScoped<HistoricalRatesCollector>();
            services.AddScoped<BulkPaymentsCollector>();
            services.AddSingleton<HistoryCollectionSchedule>();
            services.AddHostedService<HistoryCollectionBackgroundService>();

            services.AddOptions<HistoricalRatesCleanupOptions>()
                .BindConfiguration(HistoricalRatesCleanupOptions.SectionName)
                .Validate(options => options.RetentionDays > 0, "RetentionDays must be positive.")
                .ValidateOnStart();
            services.AddHostedService<HistoricalRatesCleanupService>();
        }

        public void AddHistoricalRatesPersistence(IConfiguration configuration)
        {
            services.AddDbContextFactory<HistoricalRatesDbContext>(options =>
                options.UseNpgsql(configuration.GetConnectionString("DefaultConnection"), npgsql =>
                    npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "historical_rates")));
        }
    }
}
