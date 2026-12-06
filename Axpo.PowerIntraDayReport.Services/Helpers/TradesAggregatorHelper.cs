using Axpo.PowerIntraDayReport.Core.Models;

namespace Axpo.PowerIntraDayReport.Services.Helpers
{
    internal static class TradesAggregatorHelper
    {
        private static readonly TimeZoneInfo LondonTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

        /// <summary>
        /// Aggregates power trade volumes by 1-based period and maps each period to its Europe/London wall-clock time.
        /// </summary>       
        /// <remarks>
        /// Each trading day starts at 23:00 Europe/London on the previous calendar day and steps in 1-hour UTC increments,
        /// producing 23 periods on spring-forward days and 25 periods (two 01:00 entries) on fall-back days.
        /// </remarks>
        /// <param name="trades">The collection of power trades to aggregate.
        /// This method makes the assumption that the first period of each trade is for the 23:00 Europe/London period.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        /// <returns>An ordered collection of aggregated periods.</returns>
        public static IOrderedEnumerable<AggregatedPeriod> AggregateTrades(IEnumerable<PowerTrade> trades, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(trades);

            var volumesByPeriod = new Dictionary<int, decimal>();
            DateTime? deliveryDate = null;
            var maxPeriod = 0;

            foreach (var trade in trades)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (trade is null)
                {
                    throw new ArgumentException("Trades collection cannot contain null entries.", nameof(trades));
                }

                var currentTradeDate = trade.Date.Date;
                if (deliveryDate is null)
                {
                    deliveryDate = currentTradeDate;
                }
                else if (deliveryDate.Value != currentTradeDate)
                {
                    throw new ArgumentException(
                        $"All trades must belong to the same delivery date. Expected {deliveryDate.Value:yyyy-MM-dd}, found {currentTradeDate:yyyy-MM-dd}.",
                        nameof(trades));
                }

                if (trade.Periods is not { Length: > 0 })
                {
                    continue;
                }

                foreach (var period in trade.Periods)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (period.Period <= 0)
                    {
                        throw new ArgumentOutOfRangeException(
                            nameof(trades),
                            period.Period,
                            "Period number must be greater than zero.");
                    }

                    volumesByPeriod[period.Period] = volumesByPeriod.GetValueOrDefault(period.Period) + period.Volume;
                    if (period.Period > maxPeriod)
                    {
                        maxPeriod = period.Period;
                    }
                }
            }

            if (deliveryDate is null || maxPeriod == 0)
            {
                return Array.Empty<AggregatedPeriod>().OrderBy(p => p.Time);
            }

            var localDayStart = DateTime.SpecifyKind(
                deliveryDate.Value.AddDays(-1).AddHours(23),
                DateTimeKind.Unspecified);
            var utcDayStart = TimeZoneInfo.ConvertTimeToUtc(localDayStart, LondonTimeZone);

            var aggregated = new List<AggregatedPeriod>(maxPeriod);
            for (var periodNumber = 1; periodNumber <= maxPeriod; periodNumber++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                volumesByPeriod.TryGetValue(periodNumber, out var volume);

                var periodUtc = utcDayStart.AddHours(periodNumber - 1);
                var periodLocal = DateTime.SpecifyKind(
                    TimeZoneInfo.ConvertTimeFromUtc(periodUtc, LondonTimeZone),
                    DateTimeKind.Unspecified);

                aggregated.Add(new AggregatedPeriod(periodLocal, volume));
            }

            // OrderBy is stable, so on fall-back DST days 01:00 BST stays ordered before 01:00 GMT.
            return aggregated.OrderBy(p => p.Time);
        }
    }
}
