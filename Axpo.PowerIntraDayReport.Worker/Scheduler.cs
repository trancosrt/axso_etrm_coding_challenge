using Axpo.PowerIntraDayReport.Core.Helpers;
using Axpo.PowerIntraDayReport.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Globalization;

namespace Axpo.PowerIntraDayReport.Worker
{
    public class Scheduler : BackgroundService
    {
        private const string ReportingIntervalKey = "ReportingInterval";
        private const string RetryIntervalSecondsKey = "RetryIntervalSeconds";
        private const string RetryCountKey = "RetryCount";

        private readonly IConfiguration _configuration;
        private readonly ILogger<Scheduler> _logger;
        private readonly TimeProvider _timeProvider;
        private readonly TimeSpan _reportingInterval;
        private readonly TimeSpan _retryInterval;
        private readonly int _retryCount;
        private readonly IReportGeneratorService _reportGeneratorService;
        private readonly Func<TimeSpan, CancellationToken, Task> _retryDelayAsync;
        private readonly SemaphoreSlim _executionGate = new(1, 1);
        private readonly object _retryLock = new();
        private Task? _retryTask;
        private CancellationTokenSource? _retryCancellationTokenSource;

        public Scheduler(
            IConfiguration configuration,
            ILogger<Scheduler> logger,
            IReportGeneratorService reportGeneratorService,
            TimeProvider? timeProvider = null,
            TimeSpan? reportingInterval = null,
            TimeSpan? retryInterval = null,
            int? retryCount = null,
            Func<TimeSpan, CancellationToken, Task>? retryDelayAsync = null)
        {
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _reportGeneratorService = reportGeneratorService ?? throw new ArgumentNullException(nameof(reportGeneratorService));
            _timeProvider = timeProvider ?? TimeProvider.System;

            // Use the provided retry delay function or default to Task.Delay with the time provider.
            // This is mainly a unit testing convenience to avoid actual delays during tests.
            _retryDelayAsync = retryDelayAsync ?? ((delay, cancellationToken) => Task.Delay(delay, _timeProvider, cancellationToken));

            _reportingInterval = reportingInterval ?? ResolveReportingInterval(_configuration);
            _retryInterval = retryInterval ?? ResolveRetryInterval(_configuration);
            _retryCount = retryCount ?? ResolveRetryCount(_configuration);
            if (_reportingInterval <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(reportingInterval), "Reporting interval must be positive.");
            }

            if (_retryInterval <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(retryInterval), "Retry interval must be positive.");
            }

            if (_retryCount < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(retryCount), "Retry count must be at least one.");
            }
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation(
                "Scheduler started. Reporting interval: {ReportingIntervalMinutes} minute(s). Retry interval: {RetryIntervalSeconds} second(s). Retry count: {RetryCount}.",
                _reportingInterval.TotalMinutes,
                _retryInterval.TotalSeconds,
                _retryCount);

            CancellationTokenSource? currentRunCts = null;

            try
            {
                // Each run gets a timeout linked to host shutdown via the cancellation token.
                using var timer = new PeriodicTimer(_reportingInterval, _timeProvider);

                // Run once immediately, then wait for each timer tick.
                // The timer is used to maintain a consistent reporting cadence, while the cancellation token source 
                // allows each run to be cancelled if it exceeds the reporting interval.
                do
                {
                    currentRunCts?.Cancel();
                    currentRunCts?.Dispose();

                    // Create a new cancellation token source for the current run, linked to the host's stopping token.
                    // This allows the current run to be cancelled if it exceeds the reporting interval or if the host is stopping.
                    var runCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    currentRunCts = runCts;
                    //This gives each scheduled run a timeout equal to the reporting interval, so
                    // it does not block the next scheduled run if it hangs or takes too long.
                    runCts.CancelAfter(_reportingInterval);

                    try
                    {
                        await ExecuteScheduledProcessAsync(runCts.Token);
                    }
                    catch (OperationCanceledException) when (
                        !stoppingToken.IsCancellationRequested &&
                        runCts.IsCancellationRequested)
                    {
                        _logger.LogWarning(
                            "Scheduled report run was cancelled after reaching its {ReportingIntervalMinutes}-minute time limit.",
                            _reportingInterval.TotalMinutes);
                    }
                } while (await timer.WaitForNextTickAsync(stoppingToken));
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                _logger.LogInformation("Scheduler stopping due to cancellation.");
            }
            finally
            {
                currentRunCts?.Dispose();
            }
        }

        /// <summary>
        /// Executes a scheduled process and keeps the normal reporting cadence independent from the retry loop.
        /// A successful run cancels any stale retry chain so recovery does not continue after the system is healthy again.
        /// </summary>
        private async Task ExecuteScheduledProcessAsync(CancellationToken stoppingToken)
        {
            if (!await GenerateReportSafelyAsync(stoppingToken))
            {
                ScheduleReportGenerationRetry(stoppingToken);
                return;
            }

            CancelPendingRetry();
        }

        /// <summary>
        /// Generates the report, waiting for the execution gate to be released.
        /// The current London date is used.
        /// </summary>
        /// <returns>A boolean indicating whether the report was created succesfully.</returns>
        private async Task<bool> GenerateReportSafelyAsync(CancellationToken stoppingToken)
        {
            await _executionGate.WaitAsync(stoppingToken);

            try
            {
                //TODO: FIGURE OUT CORRECT DATE! TODO: Should we use the CURRENT date in London. Should it use TODAY or tomorrow?
                DateTime dateTime = TimeHelper.GetCurrentLondonTime(_timeProvider);
                await _reportGeneratorService.GenerateReportAsync(dateTime, stoppingToken);
                return true;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled error while executing scheduled report process.");
                return false;
            }
            finally
            {
                _executionGate.Release();
            }
        }

        /// <summary>
        /// Schedules a retry loop for a failed report generation while ensuring only one retry chain is active.
        /// The retry loop is linked to the application's main shutdown token so it is cancelled with the host.
        /// </summary>
        private void ScheduleReportGenerationRetry(CancellationToken stoppingToken)
        {
            lock (_retryLock)
            {
                if (_retryTask is { IsCompleted: false })
                {
                    return;
                }

                _logger.LogWarning(
                    "Scheduled report failed. Retrying every {RetryIntervalSeconds} seconds, up to {RetryCount} retries.",
                    _retryInterval.TotalSeconds,
                    _retryCount);

                _retryCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                _retryTask = RetryReportGenerationAsync(_retryCancellationTokenSource.Token);
            }
        }

        /// <summary>
        /// Cancels any retry chain that is still pending once a later scheduled execution succeeds.
        /// This prevents stale retry work from continuing after the scheduler has recovered and the main timer succesfully ticks.
        /// </summary>
        private void CancelPendingRetry()
        {
            CancellationTokenSource? retryCancellationTokenSource;

            lock (_retryLock)
            {
                retryCancellationTokenSource = _retryCancellationTokenSource;
                if (retryCancellationTokenSource is null)
                {
                    return;
                }

                retryCancellationTokenSource.Cancel();
            }
        }

        /// <summary>
        /// Retries a report generation independently from the normal periodic schedule.
        /// This method keeps the timer-driven reporting cadence unchanged while retrying the failed job.
        /// A successful tick cancels any outstanding retry chain, and the linked cancellation token also stops retries during host shutdown.
        /// </summary>
        private async Task RetryReportGenerationAsync(CancellationToken cancellationToken)
        {
            try
            {
                for (var retry = 1; retry <= _retryCount; retry++)
                {
                    //This delay is independent of the main scheduler's periodic timer, so it does not affect the normal reporting cadence.
                    await _retryDelayAsync(_retryInterval, cancellationToken);

                    _logger.LogInformation("Retrying scheduled report. Attempt {RetryNumber} of {RetryCount}.", retry, _retryCount);

                    if (await GenerateReportSafelyAsync(cancellationToken))
                    {
                        _logger.LogInformation("Scheduled report succeeded on retry attempt {RetryNumber}.", retry);
                        return;
                    }

                    _logger.LogWarning("Scheduled report retry attempt {RetryNumber} failed.", retry);
                }

                _logger.LogError("Scheduled report failed after {RetryCount} retries.", _retryCount);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _logger.LogInformation("Scheduled report retry stopped due to cancellation.");
            }
            finally
            {
                //Release the retry task and dispose of the cancellation token source
                lock (_retryLock)
                {
                    _retryTask = null;

                    if (_retryCancellationTokenSource is not null)
                    {
                        _retryCancellationTokenSource.Dispose();
                        _retryCancellationTokenSource = null;
                    }
                }
            }
        }

        #region Configuration getters
        private static TimeSpan ResolveReportingInterval(IConfiguration configuration)
        {
            var rawValue = configuration[ReportingIntervalKey];

            if (string.IsNullOrWhiteSpace(rawValue) ||
                !double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var minutes) || minutes <= 0)
            {
                throw new InvalidOperationException(
                    $"Configuration '{ReportingIntervalKey}' has invalid value '{rawValue}'. Expected a positive number of minutes.");
            }

            return TimeSpan.FromMinutes(minutes);
        }

        private static TimeSpan ResolveRetryInterval(IConfiguration configuration)
        {
            var rawValue = configuration[RetryIntervalSecondsKey];

            if (string.IsNullOrWhiteSpace(rawValue) ||
                !double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
                || seconds <= 0)
            {
                throw new InvalidOperationException(
                    $"Configuration '{RetryIntervalSecondsKey}' has invalid value '{rawValue}'. Expected a positive number of seconds.");
            }

            return TimeSpan.FromSeconds(seconds);
        }

        private static int ResolveRetryCount(IConfiguration configuration)
        {
            var rawValue = configuration[RetryCountKey];

            if (string.IsNullOrWhiteSpace(rawValue) ||
                !int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var retryCount) ||
                retryCount < 1)
            {
                throw new InvalidOperationException(
                    $"Configuration '{RetryCountKey}' has invalid value '{rawValue}'. Expected a positive integer.");
            }

            return retryCount;
        } 
        
        #endregion
    }
}