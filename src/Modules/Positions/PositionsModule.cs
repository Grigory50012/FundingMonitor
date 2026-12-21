using FundingMonitor.Positions.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FundingMonitor.Positions;

/// <summary>Arbitrage positions entered by the user (ADR 0018). Depends on no other module.</summary>
public static class PositionsModule
{
    extension(IServiceCollection services)
    {
        public void AddPositionsModule(IConfiguration configuration)
        {
            services.TryAddSingleton(TimeProvider.System);
            services.AddPositionsPersistence(configuration);
            services.AddControllers().AddApplicationPart(typeof(PositionsController).Assembly);
        }

        public void AddPositionsPersistence(IConfiguration configuration)
        {
            services.AddDbContextFactory<PositionsDbContext>(options =>
                options.UseNpgsql(configuration.GetConnectionString("DefaultConnection"), npgsql =>
                    npgsql.MigrationsHistoryTable("__EFMigrationsHistory", PositionsDbContext.Schema)));
        }
    }
}
