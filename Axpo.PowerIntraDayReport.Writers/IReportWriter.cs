using Axpo.PowerIntraDayReport.Core.Models;

namespace Axpo.PowerIntraDayReport.Writers
{
    public interface IReportWriter
    {
        Task WriteReportAsync(DateTime reportDate, IOrderedEnumerable<AggregatedPeriod> aggregatedPeriods, string filePath, string tempPath, CancellationToken cancellationToken = default);
    }
}
