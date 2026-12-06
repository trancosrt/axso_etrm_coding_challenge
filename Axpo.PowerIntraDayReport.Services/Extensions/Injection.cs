using Axpo.PowerIntraDayReport.Providers.Extensions;
using Axpo.PowerIntraDayReport.Writers.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Axpo.PowerIntraDayReport.Services.Extensions
{
    public static class Injection
    {
        public static IServiceCollection AddServices(
            this IServiceCollection services,
            IConfigurationManager configuration)
        {
            services.AddSingleton(configuration);
            services.AddSingleton(TimeProvider.System);
            services.AddPowerTradeProvider();
            services.AddCSVWriter();
            services.AddSingleton<IReportGeneratorService, ReportGeneratorService>();

            return services;
        }
    }
}
