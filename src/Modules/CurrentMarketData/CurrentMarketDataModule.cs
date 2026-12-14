using FundingMonitor.CurrentMarketData.CheckHealth;
using FundingMonitor.CurrentMarketData.CollectCurrentMarketData;
using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.CurrentMarketData.GetCurrentMarketData;
using FundingMonitor.CurrentMarketData.GetOrderBook;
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
            services.AddSingleton<CurrentMarketDataStore>();

            services.AddScoped<ICurrentMarketDataModule, CurrentMarketDataReader>();
            services.AddSingleton<OrderBookCache>();
            services.AddControllers().AddApplicationPart(typeof(OrderBookController).Assembly);
            services.AddHealthChecks().AddCheck<CurrentQuotesHealthCheck>(CurrentQuotesHealthCheck.Name);

            services.AddOptions<CurrentDataCollectionOptions>()
                .Bind(configuration.GetSection(CurrentDataCollectionOptions.SectionName))
                .Validate(options => options.UpdateIntervalSeconds > 0, "UpdateIntervalSeconds must be positive.")
                .Validate(options => options.DeactivateMissingAfterMinutes > 0, "DeactivateMissingAfterMinutes must be positive.")
                .ValidateOnStart();
            services.AddScoped<CurrentFundingRateCollector>();
            services.AddHostedService<CurrentCollectionBackgroundService>();
        }
    }
}
