using Axpo.PowerIntraDayReport.Providers;
using Axpo.PowerIntraDayReport.Services.Helpers;
using Axpo.PowerIntraDayReport.Writers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Axpo.PowerIntraDayReport.Services
{
    public class ReportGeneratorService : IReportGeneratorService
    {

        private readonly IPowerTradeProvider _powerTradeProvider;
        private readonly IReportWriter _reportWriter;
        private readonly ILogger<ReportGeneratorService> _logger;
        private readonly string _reportFilePath;
        private readonly string _tempFilePath;


        public ReportGeneratorService(
            IConfiguration configuration,
            IPowerTradeProvider powerTradeProvider,
            IReportWriter reportWriter,
            ILogger<ReportGeneratorService> logger)
        {
            _powerTradeProvider = powerTradeProvider ?? throw new ArgumentNullException(nameof(powerTradeProvider));
            _reportWriter = reportWriter ?? throw new ArgumentNullException(nameof(reportWriter));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));

            ArgumentNullException.ThrowIfNull(configuration);
#pragma warning disable CS8601 // Possible null reference assignment.
            _reportFilePath = configuration["ReportFilePath"];
            _tempFilePath = configuration["TempFilePath"];
#pragma warning restore CS8601 // Possible null reference assignment.

            if (string.IsNullOrWhiteSpace(_reportFilePath))
            {
                throw new ArgumentException("Report file path is not configured.", "ReportFilePath");
            }

            if (string.IsNullOrWhiteSpace(_tempFilePath))
            {
                throw new ArgumentException("Temporary file path is not configured.", "TempFilePath");
            }   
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

                cancellationToken.ThrowIfCancellationRequested();
                _logger.LogDebug("Writing report for {ReportDate} to {FinalPath}", reportDate, _reportFilePath);
                await _reportWriter.WriteReportAsync(
                    reportDate: tradesToInclude.FirstOrDefault()?.Date ?? reportDate,
                    aggregatedPeriods,
                    _reportFilePath,
                    _tempFilePath,
                    cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();
                _logger.LogInformation("Report generated successfully for {ReportDate} at {FinalPath}", reportDate, _reportFilePath);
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
