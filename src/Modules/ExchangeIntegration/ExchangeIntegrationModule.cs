using Binance.Net;
using Binance.Net.Clients;
using Binance.Net.Objects.Options;
using Bybit.Net;
using Bybit.Net.Clients;
using Bybit.Net.Objects.Options;
using CryptoExchange.Net.Objects.Options;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.ExchangeIntegration.Gateways;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OKX.Net;
using OKX.Net.Clients;
using OKX.Net.Objects.Options;

namespace FundingMonitor.ExchangeIntegration;

public static class ExchangeIntegrationModule
{
    public static void AddExchangeIntegrationModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(_ => new BinanceRestClient(
            null,
            null,
            CreateRestOptions(new BinanceRestOptions { Environment = BinanceEnvironment.Live })));
        services.AddSingleton(_ => new BybitRestClient(
            null,
            null,
            CreateRestOptions(new BybitRestOptions { Environment = BybitEnvironment.Live })));
        services.AddSingleton(_ => new OKXRestClient(
            null,
            null,
            CreateRestOptions(new OKXRestOptions { Environment = OKXEnvironment.Live })));

        services.AddSingleton<BinanceMarketDataCache>();
        services.AddSingleton<InstrumentCatalogCache>();
        services.AddSingleton<BybitForecastHold>();
        services.AddScoped<IExchangeGateway, BinanceExchangeGateway>();
        services.AddScoped<IExchangeGateway, BybitExchangeGateway>();
        services.AddScoped<IExchangeGateway, OkxExchangeGateway>();
        services.AddScoped<ExchangeMarketDataModule>();
        services.AddScoped<IExchangeMarketDataModule>(provider => provider.GetRequiredService<ExchangeMarketDataModule>());
        services.AddScoped<IExchangeBulkHistoryModule>(provider => provider.GetRequiredService<ExchangeMarketDataModule>());
        services.AddScoped<IExchangeOrderBookModule>(provider => provider.GetRequiredService<ExchangeMarketDataModule>());
    }

    private static IOptions<TOptions> CreateRestOptions<TOptions>(TOptions options)
        where TOptions : RestExchangeOptions
    {
        options.AutoTimestamp = true;
        options.TimestampRecalculationInterval = TimeSpan.FromHours(1);
        options.HttpVersion = new Version(2, 0);
        options.HttpKeepAliveInterval = TimeSpan.FromSeconds(15);
        options.RateLimiterEnabled = true;
        options.OutputOriginalData = true;
        options.CachingEnabled = false;
        return Options.Create(options);
    }
}
