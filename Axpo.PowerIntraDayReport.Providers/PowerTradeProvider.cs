using Axpo;
using Microsoft.Extensions.Logging;

namespace Axpo.PowerIntraDayReport.Providers
{
    public class PowerTradeProvider : IPowerTradeProvider
    {
        private readonly IPowerService _powerService;
        private readonly ILogger<PowerTradeProvider> _logger;

        public PowerTradeProvider(IPowerService powerService, ILogger<PowerTradeProvider> logger)
        {
            _powerService = powerService ?? throw new ArgumentNullException(nameof(powerService));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<IEnumerable<Core.Models.PowerTrade>> GetTradesAsync(
            DateTime date,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _logger.LogDebug("Fetching power trades for {TradeDate:yyyy-MM-dd}.", date);

            try
            {
                var trades = await _powerService.GetTradesAsync(date);
                cancellationToken.ThrowIfCancellationRequested();

                var mappedTrades = new List<Core.Models.PowerTrade>();
                foreach (var trade in trades)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    mappedTrades.Add(MapTrade(trade));
                }

                return mappedTrades;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _logger.LogInformation("Power trade retrieval cancelled for {TradeDate:yyyy-MM-dd}.", date);
                throw;
            }
            catch (PowerServiceException ex)
            {
                _logger.LogError(ex, "PowerService failed to retrieve trades for {TradeDate:yyyy-MM-dd}.", date);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error retrieving power trades for {TradeDate:yyyy-MM-dd}.", date);
                throw;
            }
        }

        private Core.Models.PowerTrade MapTrade(PowerTrade trade)
        {
            var periods = trade.Periods
                .Select(period => new Core.Models.PowerPeriod (period.Period, (decimal)period.Volume))
                .ToArray();
            return new Core.Models.PowerTrade(trade.TradeId, trade.Date, periods);
        }
    }
}
