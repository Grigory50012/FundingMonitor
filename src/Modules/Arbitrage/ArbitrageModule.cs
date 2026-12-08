using FundingMonitor.Arbitrage.FundingHistory;
using FundingMonitor.Arbitrage.GetArbitrageCoins;
using FundingMonitor.Arbitrage.GetFundingArbitrage;
using FundingMonitor.Arbitrage.GetFuturesArbitrage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FundingMonitor.Arbitrage;

public static class ArbitrageModule
{
    public static IServiceCollection AddArbitrageModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<FundingArbitrageOptions>()
            .Bind(configuration.GetSection(FundingArbitrageOptions.SectionName))
            .Validate(options => options.MaxPriceRatio > 1m, "MaxPriceRatio must be greater than 1.")
            .ValidateOnStart();
        services.TryAddSingleton(TimeProvider.System);
        services.AddLogging();
        services.AddScoped<ArbitrageQuotes>();
        services.AddSingleton<FundingHistoryCache>();
        services.AddScoped<FundingArbitrageDetector>();
        services.AddScoped(provider => new GetFuturesArbitrageHandler(provider.GetRequiredService<ArbitrageQuotes>()));
        services.AddScoped(provider => new GetArbitrageCoinsHandler(provider.GetRequiredService<ArbitrageQuotes>()));
        services.AddScoped(provider =>
            new GetFundingArbitrageHandler(
                provider.GetRequiredService<FundingArbitrageDetector>(),
                provider.GetRequiredService<FundingHistoryCache>(),
                provider.GetRequiredService<TimeProvider>()));
        services.AddControllers().AddApplicationPart(typeof(ArbitrageController).Assembly);
        return services;
    }
}
