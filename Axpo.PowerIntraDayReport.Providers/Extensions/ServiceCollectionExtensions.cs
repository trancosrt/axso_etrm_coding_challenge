using Axpo;
using Microsoft.Extensions.DependencyInjection;

namespace Axpo.PowerIntraDayReport.Providers.Extensions
{
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddPowerTradeProvider(this IServiceCollection services)
        {
            services.AddSingleton<IPowerService, PowerService>();
            services.AddSingleton<IPowerTradeProvider, PowerTradeProvider>();

            return services;
        }
    }
}
