using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace FundingMonitor.ApiHost.IntegrationTests.Infrastructure;

/// <summary>
/// The development host without background workers, for endpoints that need no database: nothing collects
/// quotes or history, so a test controls everything the endpoint reads.
/// </summary>
public class OfflineApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureServices(services => services.RemoveAll<IHostedService>());
    }
}
