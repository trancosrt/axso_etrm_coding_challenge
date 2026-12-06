using System.Globalization;
using Axpo.PowerIntraDayReport.Core.Models;
using Axpo.PowerIntraDayReport.Writers.CsvReportWriter;

namespace Axpo.PowerIntraDayReport.Tests
{
    [TestFixture]
    public class AggregatedPeriodCsvFormatterTests
    {
        private readonly AggregatedPeriodCsvFormatter _formatter = new();

        [Test]
        public void Format_EmptyPeriods_ReturnsOnlyHeader()
        {
            var result = _formatter.Format(Array.Empty<AggregatedPeriod>().OrderBy(period => period.Time));

            Assert.That(result, Is.EqualTo(new[] { "Local Time,Volume" }));
        }

        [Test]
        public void Format_UsesInvariantTimeAndVolumeFormatsRegardlessOfCurrentCulture()
        {
            var periods = new[]
            {
                new AggregatedPeriod(new DateTime(2026, 12, 5, 17, 45, 0), 1234.5m)
            }.OrderBy(period => period.Time);
            var originalCulture = CultureInfo.CurrentCulture;

            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                var result = _formatter.Format(periods).ToArray();

                Assert.That(result, Is.EqualTo(new[]
                {
                    "Local Time,Volume",
                    "17:45,1234.5"
                }));
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }
        }

        [Test]
        public void Format_MultiplePeriods_ReturnsOneCorrespondingRowForEachInput()
        {
            var periods = new[]
            {
                new AggregatedPeriod(new DateTime(2026, 12, 5, 9, 0, 0), 10m),
                new AggregatedPeriod(new DateTime(2026, 12, 5, 10, 0, 0), -2.5m),
                new AggregatedPeriod(new DateTime(2026, 12, 5, 11, 0, 0), 0m)
            }.OrderBy(period => period.Time);

            var result = _formatter.Format(periods).ToArray();

            Assert.That(result, Has.Length.EqualTo(4));
            Assert.That(result[1..], Is.EqualTo(new[]
            {
                "09:00,10",
                "10:00,-2.5",
                "11:00,0"
            }));
        }

        [Test]
        public void Format_CanceledToken_ThrowsOperationCanceledException()
        {
            var periods = new[]
            {
                new AggregatedPeriod(new DateTime(2026, 12, 5, 17, 45, 0), 1m)
            }.OrderBy(period => period.Time);
            using var cancellationSource = new CancellationTokenSource();
            cancellationSource.Cancel();

            Assert.That(
                () => _formatter.Format(periods, cancellationSource.Token).ToArray(),
                Throws.InstanceOf<OperationCanceledException>());
        }

        [Test]
        public void Format_NullPeriods_ThrowsArgumentNullException()
        {
            Assert.That(
                () => _formatter.Format(null!),
                Throws.ArgumentNullException);
        }
    }
}
