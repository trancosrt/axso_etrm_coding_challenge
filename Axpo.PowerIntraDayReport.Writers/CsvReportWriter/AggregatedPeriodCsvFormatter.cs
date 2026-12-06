using Axpo.PowerIntraDayReport.Core.Models;
using System.Globalization;

namespace Axpo.PowerIntraDayReport.Writers.CsvReportWriter
{
    public sealed class AggregatedPeriodCsvFormatter : IAggregatedPeriodCsvFormatter
    {
        /// <inheritdoc/>
        public IEnumerable<string> Format(
            IOrderedEnumerable<AggregatedPeriod> aggregatedPeriods,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(aggregatedPeriods);

            var rows = new List<string>
            {
                "Local Time,Volume"
            };

            foreach (var period in aggregatedPeriods)
            {
                cancellationToken.ThrowIfCancellationRequested();

                rows.Add($"{period.Time:HH:mm},{period.Volume.ToString(CultureInfo.InvariantCulture)}");
            }

            cancellationToken.ThrowIfCancellationRequested();
            return rows;
        }
    }
}