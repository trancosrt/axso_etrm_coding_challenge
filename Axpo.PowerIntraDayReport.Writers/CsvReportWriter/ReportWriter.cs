using Axpo.PowerIntraDayReport.Core.Helpers;
using Axpo.PowerIntraDayReport.Core.Models;
using Microsoft.Extensions.Logging;
using System.Globalization;

namespace Axpo.PowerIntraDayReport.Writers.CsvReportWriter
{
    /// <summary>
    /// This report writer implementation creates CSV files
    /// </summary>
    public class ReportWriter : IReportWriter
    {
        private const string ReportFileName = "PowerPosition_YYYYMMDD_HHMM.csv";
        
        private readonly IAggregatedPeriodCsvFormatter _formatter;
        private readonly IReportFileSystem _reportFileSystem;
        private readonly TimeProvider _timeProvider;
        private readonly ILogger<ReportWriter> _logger;

        public ReportWriter(
            IAggregatedPeriodCsvFormatter formatter,
            IReportFileSystem fileSystem,
            TimeProvider timeProvider,
            ILogger<ReportWriter> logger)
        {
            _formatter = formatter ?? throw new ArgumentNullException(nameof(formatter));
            _reportFileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
            _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Creates a culture-independent CSV file from the aggregated periods collection.
        /// To ensure safety and IO issues, it creates the files in the temp folder and when completed, copies it to the final folder.
        /// The file name is generated based on London's time zone.
        /// </summary>
        public async Task WriteReportAsync(
            DateTime reportDate,
            IOrderedEnumerable<AggregatedPeriod> aggregatedPeriods,
            string filePath,
            string tempPath,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(aggregatedPeriods);

            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("File path cannot be null or whitespace.", nameof(filePath));

            if (string.IsNullOrWhiteSpace(tempPath))
                throw new ArgumentException("Temp path cannot be null or whitespace.", nameof(tempPath));

            var fileTime = TimeHelper.GetCurrentLondonTime(_timeProvider);
            var fileName = ReportFileName
                .Replace("YYYYMMDD", fileTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture))
                .Replace("HHMM", fileTime.ToString("HHmm", CultureInfo.InvariantCulture));

            cancellationToken.ThrowIfCancellationRequested();
            _logger.LogDebug("Creating report directories {TempPath} and {FinalPath}", tempPath, filePath);
            _reportFileSystem.CreateDirectory(tempPath);
            cancellationToken.ThrowIfCancellationRequested();
            _reportFileSystem.CreateDirectory(filePath);

            cancellationToken.ThrowIfCancellationRequested();
            var tempFilePath = Path.Combine(tempPath, fileName);
            var finalFilePath = Path.Combine(filePath, fileName);

            var fileContent = _formatter.Format(aggregatedPeriods, cancellationToken);
            await _reportFileSystem.CreateFileWithContent(tempFilePath, fileContent, cancellationToken);
             
            cancellationToken.ThrowIfCancellationRequested();
            _logger.LogDebug("Copying report from {TempFilePath} to {FinalFilePath}", tempFilePath, finalFilePath);
            _reportFileSystem.CopyFile(tempFilePath, finalFilePath, overwrite: true);

            cancellationToken.ThrowIfCancellationRequested();
            _reportFileSystem.DeleteFile(tempFilePath);
            _logger.LogInformation("Report CSV written successfully to {FinalFilePath}", finalFilePath);
        }
    }
}
