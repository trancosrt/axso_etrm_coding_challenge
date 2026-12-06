using Axpo.PowerIntraDayReport.Services.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Axpo.PowerIntraDayReport.Worker.Extensions
{
    public static class Injection
    {
        public static IServiceCollection AddWorker(
            this IServiceCollection services,
            IConfigurationManager configuration)
        {
            services.AddServices(configuration);

            services.AddSingleton<Scheduler>();
            services.AddHostedService<Scheduler>();
            services.AddSingleton<IHostedService>(services => services.GetRequiredService<Scheduler>());

            return services;
        }
    }
}
