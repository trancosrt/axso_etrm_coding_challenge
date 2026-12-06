using Axpo.PowerIntraDayReport.Providers;
using Axpo.PowerIntraDayReport.Services.Helpers;
using Axpo.PowerIntraDayReport.Writers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Axpo.PowerIntraDayReport.Services
{
    public class ReportGeneratorService : IReportGeneratorService
    {
        private const string ReportFilePath = "ReportFilePath";
        private const string TempFilePath = "TempFilePath";

        private readonly IConfigurationManager _configurationManager;
        private readonly IPowerTradeProvider _powerTradeProvider;
        private readonly IReportWriter _reportWriter;
        private readonly ILogger<ReportGeneratorService> _logger;

        public ReportGeneratorService(
            IConfigurationManager configurationManager,
            IPowerTradeProvider powerTradeProvider,
            IReportWriter reportWriter,
            ILogger<ReportGeneratorService> logger)
        {
            _configurationManager = configurationManager ?? throw new ArgumentNullException(nameof(configurationManager));
            _powerTradeProvider = powerTradeProvider ?? throw new ArgumentNullException(nameof(powerTradeProvider));
            _reportWriter = reportWriter ?? throw new ArgumentNullException(nameof(reportWriter));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task GenerateReportAsync(DateTime reportDate, CancellationToken cancellationToken = default)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                _logger.LogDebug("Generating report for date {ReportDate}", reportDate);

                _logger.LogDebug("Retrieving power trades for report date {ReportDate}", reportDate);
                var trades = await _powerTradeProvider.GetTradesAsync(reportDate, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                ArgumentNullException.ThrowIfNull(trades);

                var tradesToInclude = new List<Core.Models.PowerTrade>();
                foreach (var trade in trades)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (trade is not null)
                    {
                        tradesToInclude.Add(trade);
                    }
                }

                _logger.LogDebug("Aggregating {TradeCount} trades for report date {ReportDate}", tradesToInclude.Count, reportDate);
                var aggregatedPeriods = TradesAggregatorHelper.AggregateTrades(tradesToInclude, cancellationToken);
                var reportFilePath = _configurationManager[ReportFilePath];
                var tempPath = _configurationManager[TempFilePath];

                cancellationToken.ThrowIfCancellationRequested();
                _logger.LogDebug("Writing report for {ReportDate} to {FinalPath}", reportDate, reportFilePath);
                await _reportWriter.WriteReportAsync(
                    reportDate: tradesToInclude.FirstOrDefault()?.Date ?? DateTime.Now,
                    aggregatedPeriods,
                    reportFilePath,
                    tempPath,
                    cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();
                _logger.LogInformation("Report generated successfully for {ReportDate} at {FinalPath}", reportDate, reportFilePath);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _logger.LogInformation("Report generation cancelled for {ReportDate}", reportDate);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Report generation failed for {ReportDate}", reportDate);
                throw;
            }
        }
    }
}
