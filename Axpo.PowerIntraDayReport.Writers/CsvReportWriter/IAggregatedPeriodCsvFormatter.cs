using Axpo.PowerIntraDayReport.Core.Models;

namespace Axpo.PowerIntraDayReport.Writers.CsvReportWriter
{
    public interface IAggregatedPeriodCsvFormatter
    {
        /// <summary>
        /// Formats aggregated periods using culture-independent time and volume values.
        /// This is done under the assumption that the report will be consumed by a culture agnostic system rather than a human reader.
        /// The time is formatted in 24-hour format (HH:mm) and the volume is formatted using the invariant culture to ensure consistent decimal representation.
        /// </summary>
        IEnumerable<string> Format(
            IOrderedEnumerable<AggregatedPeriod> aggregatedPeriods,
            CancellationToken cancellationToken = default);
    }
}
