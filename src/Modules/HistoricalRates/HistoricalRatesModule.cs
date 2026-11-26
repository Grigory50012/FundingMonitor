using FundingMonitor.HistoricalRates.CleanupHistoricalRates;
using FundingMonitor.HistoricalRates.CollectHistoricalRates;
using FundingMonitor.HistoricalRates.GetAprStats;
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
            services.AddScoped<IHistoricalRatesRepository, HistoricalRatesRepository>();

            services.AddOptions<AprStatsOptions>()
                .Bind(configuration.GetSection(AprStatsOptions.SectionName));
            services.AddMemoryCache(options => options.SizeLimit = 1000);
            services.AddSingleton<AprStatsCacheInvalidation>();
            services.AddScoped<AprStatsService>();
            services.AddControllers().AddApplicationPart(typeof(HistoryController).Assembly);

            services.AddOptions<HistoricalDataCollectionOptions>()
                .Bind(configuration.GetSection(HistoricalDataCollectionOptions.SectionName))
                .Validate(options => options.DefaultConcurrencyPerExchange >= 0)
                .Validate(options => options.ExchangeConcurrency.Values.All(value => value >= 0))
                .Validate(options => options.ApiPageSize > 0)
                .Validate(options => options.MaxHistoryMonths > 0)
                .Validate(options => options.MaxRetries >= 0)
                .Validate(options => options.RetryDelaySeconds > 0)
                .ValidateOnStart();
            services.AddScoped<HistoricalRatesCollector>();
            services.AddSingleton<RabbitMqTopologyInitializer>();
            services.AddScoped<HistoricalMessageProcessor>();
            services.AddHostedService<RabbitMqTopologyHostedService>();
            services.AddHostedService<HistoricalCollectionBackgroundService>();
            services.AddHealthChecks().AddCheck<RabbitMqTopologyHealthCheck>("rabbitmq-topology");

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
