using Microsoft.Extensions.DependencyInjection;

namespace Axpo.PowerIntraDayReport.Writers.Extensions
{
    public static class Injection
    {
        public static void AddCSVWriter(this IServiceCollection services)
        {
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton<CsvReportWriter.IReportFileSystem, CsvReportWriter.ReportFileSystem>();
            services.AddSingleton<IReportWriter, CsvReportWriter.ReportWriter>();
            services.AddSingleton<CsvReportWriter.IAggregatedPeriodCsvFormatter, CsvReportWriter.AggregatedPeriodCsvFormatter>();
        }
    }
}
