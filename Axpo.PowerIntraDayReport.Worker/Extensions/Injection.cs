using Axpo.PowerIntraDayReport.Services.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Axpo.PowerIntraDayReport.Worker.Extensions
{
    public static class Injection
    {
        public static IServiceCollection AddWorker(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            services.AddServices(configuration);
            services.AddHostedService<Scheduler>();

            return services;
        }
    }
}
