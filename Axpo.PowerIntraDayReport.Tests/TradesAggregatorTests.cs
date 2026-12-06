using System.Collections;
using Axpo.PowerIntraDayReport.Core.Models;
using Axpo.PowerIntraDayReport.Providers;
using Axpo.PowerIntraDayReport.Services;
using Axpo.PowerIntraDayReport.Writers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;

namespace Axpo.PowerIntraDayReport.Tests
{
    [TestFixture]
    public class TradesAggregatorTests
    {
        [Test]
        public async Task GenerateReport_ReadmeExample_ReturnsExpected24HourlyAggregates()
        {
            var tradeDate = new DateTime(2015, 4, 1);
            var trade1 = CreateTrade("T1", tradeDate, Enumerable.Repeat(100m, 24).ToArray());
            var trade2Volumes = Enumerable.Repeat(50m, 11)
                .Concat(Enumerable.Repeat(-20m, 13))
                .ToArray();
            var trade2 = CreateTrade("T2", tradeDate, trade2Volumes);

            var result = (await GenerateAndCaptureAsync([trade1, trade2])).ToList();

            Assert.That(result, Has.Count.EqualTo(24));
            var expectedStart = new DateTime(2015, 3, 31, 23, 0, 0);
            for (var i = 0; i < 24; i++)
            {
                Assert.That(result[i].Time, Is.EqualTo(expectedStart.AddHours(i)));
                Assert.That(result[i].Volume, Is.EqualTo(i < 11 ? 150m : 80m));
            }
        }

        [Test]
        public async Task GenerateReport_SingleTrade_ReturnsExactPeriodsStartingAt2300PreviousDay()
        {
            var tradeDate = new DateTime(2026, 12, 5);
            var trade = CreateTrade("SINGLE", tradeDate, Enumerable.Range(1, 24).Select(p => p * 10m).ToArray());

            var result = (await GenerateAndCaptureAsync([trade])).ToList();

            Assert.That(result, Has.Count.EqualTo(24));
            var expectedStart = new DateTime(2026, 12, 4, 23, 0, 0);
            for (var i = 0; i < 24; i++)
            {
                Assert.That(result[i].Time, Is.EqualTo(expectedStart.AddHours(i)));
                Assert.That(result[i].Volume, Is.EqualTo((i + 1) * 10m));
            }
        }

        [Test]
        public async Task GenerateReport_NegativeAndNetZeroVolumes_PreservesZeroAndNegativeTotals()
        {
            var tradeDate = new DateTime(2026, 5, 12);
            var trade1 = CreateTrade("T1", tradeDate, Enumerable.Repeat(100m, 24).ToArray());
            var trade2 = CreateTrade("T2", tradeDate,
                Enumerable.Range(1, 24).Select(p => p switch
                {
                    1 => -100m,
                    2 => -145m,
                    _ => 25m
                }).ToArray());

            var result = (await GenerateAndCaptureAsync([trade1, trade2])).ToList();

            Assert.That(result, Has.Count.EqualTo(24));
            Assert.That(result[0].Volume, Is.EqualTo(0m));
            Assert.That(result[1].Volume, Is.EqualTo(-45m));
            Assert.That(result.Skip(2).Select(r => r.Volume), Is.All.EqualTo(125m));
        }

        [Test]
        public async Task GenerateReport_DecimalPrecision_DoesNotLosePrecision()
        {
            var tradeDate = new DateTime(2026, 6, 10);
            var trade1 = CreateTrade("T1", tradeDate, [0.1m, 123456.7891m]);
            var trade2 = CreateTrade("T2", tradeDate, [0.2m, -0.0001m]);

            var result = (await GenerateAndCaptureAsync([trade1, trade2])).ToList();

            Assert.That(result, Has.Count.EqualTo(2));
            Assert.That(result[0].Volume, Is.EqualTo(0.3m));
            Assert.That(result[1].Volume, Is.EqualTo(123456.7890m));
        }

        [Test]
        public async Task GenerateReport_DifferentPeriodLengths_AggregatesAllPeriodsAndTreatsMissingAsZero()
        {
            var tradeDate = new DateTime(2026, 7, 15);
            var fullTrade = CreateTrade("FULL", tradeDate, Enumerable.Repeat(100m, 24).ToArray());
            var mediumTrade = CreateTrade("MED", tradeDate, Enumerable.Repeat(50m, 11).ToArray());
            var shortTrade = CreateTrade("SHORT", tradeDate, Enumerable.Repeat(-25m, 3).ToArray());

            var result = (await GenerateAndCaptureAsync([shortTrade, fullTrade, mediumTrade])).ToList();

            Assert.That(result, Has.Count.EqualTo(24));
            for (var i = 0; i < 24; i++)
            {
                var expected = i switch { < 3 => 125m, < 11 => 150m, _ => 100m };
                Assert.That(result[i].Volume, Is.EqualTo(expected));
            }
        }

        [Test]
        public async Task GenerateReport_SparseAndOutOfOrderPeriods_AggregatesByPeriodNumberNotArrayIndex()
        {
            var tradeDate = new DateTime(2026, 8, 20);
            var sparseTrade = new PowerTrade("SPARSE", tradeDate,
                [new PowerPeriod(24, 300m), new PowerPeriod(1, 50m), new PowerPeriod(12, -10m)]);
            var fullTrade = CreateTrade("FULL", tradeDate, Enumerable.Repeat(100m, 24).ToArray());

            var result = (await GenerateAndCaptureAsync([sparseTrade, fullTrade])).ToList();

            Assert.That(result, Has.Count.EqualTo(24));
            Assert.That(result[0].Volume, Is.EqualTo(150m));
            Assert.That(result[11].Volume, Is.EqualTo(90m));
            Assert.That(result[23].Volume, Is.EqualTo(400m));
            Assert.That(result[1].Volume, Is.EqualTo(100m));
        }

        [Test]
        public async Task GenerateReport_SpringForwardDay_Returns23PeriodsSkipping0100()
        {
            var springDstDate = new DateTime(2026, 3, 29);
            var trade1 = CreateTrade("T1", springDstDate, Enumerable.Repeat(100m, 23).ToArray());
            var trade2 = CreateTrade("T2", springDstDate, Enumerable.Range(1, 23).Select(p => (decimal)p).ToArray());

            var result = (await GenerateAndCaptureAsync([trade1, trade2])).ToList();

            Assert.That(result, Has.Count.EqualTo(23));
            var expectedTimes = new[]
            {
                new DateTime(2026, 3, 28, 23, 0, 0), new DateTime(2026, 3, 29, 0, 0, 0),
                new DateTime(2026, 3, 29, 2, 0, 0), new DateTime(2026, 3, 29, 3, 0, 0),
                new DateTime(2026, 3, 29, 4, 0, 0), new DateTime(2026, 3, 29, 5, 0, 0),
                new DateTime(2026, 3, 29, 6, 0, 0), new DateTime(2026, 3, 29, 7, 0, 0),
                new DateTime(2026, 3, 29, 8, 0, 0), new DateTime(2026, 3, 29, 9, 0, 0),
                new DateTime(2026, 3, 29, 10, 0, 0), new DateTime(2026, 3, 29, 11, 0, 0),
                new DateTime(2026, 3, 29, 12, 0, 0), new DateTime(2026, 3, 29, 13, 0, 0),
                new DateTime(2026, 3, 29, 14, 0, 0), new DateTime(2026, 3, 29, 15, 0, 0),
                new DateTime(2026, 3, 29, 16, 0, 0), new DateTime(2026, 3, 29, 17, 0, 0),
                new DateTime(2026, 3, 29, 18, 0, 0), new DateTime(2026, 3, 29, 19, 0, 0),
                new DateTime(2026, 3, 29, 20, 0, 0), new DateTime(2026, 3, 29, 21, 0, 0),
                new DateTime(2026, 3, 29, 22, 0, 0)
            };
            Assert.That(result.Select(r => r.Time), Is.EqualTo(expectedTimes));
            for (var i = 0; i < 23; i++)
                Assert.That(result[i].Volume, Is.EqualTo(100m + (i + 1)));
        }

        [Test]
        public async Task GenerateReport_FallBackDay_Returns25PeriodsWithDistinct0100EntriesInChronologicalOrder()
        {
            var fallDstDate = new DateTime(2026, 10, 25);
            var t1Volumes = Enumerable.Repeat(100m, 25).ToArray();
            var t2Volumes = Enumerable.Repeat(10m, 25).ToArray();
            t2Volumes[2] = 200m;
            t2Volumes[3] = 400m;

            var result = (await GenerateAndCaptureAsync([
                CreateTrade("T1", fallDstDate, t1Volumes),
                CreateTrade("T2", fallDstDate, t2Volumes)
            ])).ToList();

            Assert.That(result, Has.Count.EqualTo(25));
            Assert.That(result[0].Time, Is.EqualTo(new DateTime(2026, 10, 24, 23, 0, 0)));
            Assert.That(result[1].Time, Is.EqualTo(new DateTime(2026, 10, 25, 0, 0, 0)));
            Assert.That(result[2].Time, Is.EqualTo(new DateTime(2026, 10, 25, 1, 0, 0)));
            Assert.That(result[2].Volume, Is.EqualTo(300m));
            Assert.That(result[3].Time, Is.EqualTo(new DateTime(2026, 10, 25, 1, 0, 0)));
            Assert.That(result[3].Volume, Is.EqualTo(500m));
            Assert.That(result[4].Time, Is.EqualTo(new DateTime(2026, 10, 25, 2, 0, 0)));
            Assert.That(result[24].Time, Is.EqualTo(new DateTime(2026, 10, 25, 22, 0, 0)));
        }

        [Test]
        public async Task GenerateReport_TradeDateWithTimeComponent_NormalizesToDateMidnightBeforeComputing2300Start()
        {
            var tradeDateWithTime = new DateTime(2026, 6, 15, 14, 37, 45);
            var trade = CreateTrade("T1", tradeDateWithTime, Enumerable.Repeat(42m, 24).ToArray());

            var result = (await GenerateAndCaptureAsync([trade])).ToList();

            Assert.That(result, Has.Count.EqualTo(24));
            Assert.That(result[0].Time, Is.EqualTo(new DateTime(2026, 6, 14, 23, 0, 0)));
            Assert.That(result[23].Time, Is.EqualTo(new DateTime(2026, 6, 15, 22, 0, 0)));
        }

        [Test]
        public async Task GenerateReport_EmptyTradesCollection_ReturnsEmptyResult()
        {
            var result = (await GenerateAndCaptureAsync([])).ToList();

            Assert.That(result, Is.Empty);
        }

        [Test]
        public async Task GenerateReport_TradesWithEmptyPeriods_ReturnsEmptyResult()
        {
            var trade = new PowerTrade("EMPTY", new DateTime(2026, 5, 1), []);

            var result = (await GenerateAndCaptureAsync([trade])).ToList();

            Assert.That(result, Is.Empty);
        }

        [Test]
        public void GenerateReport_NullTrades_ThrowsArgumentNullException()
        {
            Assert.That(async () => await GenerateAndCaptureAsync(null!), Throws.ArgumentNullException);
        }

        [TestCase(0)]
        [TestCase(-1)]
        public void GenerateReport_InvalidPeriodNumber_ThrowsArgumentOutOfRangeException(int invalidPeriod)
        {
            var trade = new PowerTrade("BAD_PERIOD", new DateTime(2026, 5, 1),
                [new PowerPeriod(invalidPeriod, 10m)]);

            Assert.That(async () => await GenerateAndCaptureAsync([trade]), Throws.InstanceOf<ArgumentOutOfRangeException>());
        }

        [Test]
        public void GenerateReport_TradesWithDifferentDates_ThrowsArgumentException()
        {
            var trade1 = CreateTrade("T1", new DateTime(2026, 5, 1), Enumerable.Repeat(10m, 24).ToArray());
            var trade2 = CreateTrade("T2", new DateTime(2026, 5, 2), Enumerable.Repeat(20m, 24).ToArray());

            Assert.That(async () => await GenerateAndCaptureAsync([trade1, trade2]), Throws.ArgumentException);
        }

        [Test]
        public async Task GenerateReport_SinglePassEnumerable_EnumeratesTradesOnlyOnce()
        {
            var tradeDate = new DateTime(2026, 5, 1);
            var singlePass = new SinglePassEnumerable<PowerTrade>(
                [CreateTrade("T1", tradeDate, Enumerable.Repeat(10m, 24).ToArray()),
                 CreateTrade("T2", tradeDate, Enumerable.Repeat(5m, 24).ToArray())]);

            var result = (await GenerateAndCaptureAsync(singlePass)).ToList();

            Assert.That(singlePass.EnumerationCount, Is.EqualTo(1));
            Assert.That(result, Has.Count.EqualTo(24));
            Assert.That(result.Select(r => r.Volume), Is.All.EqualTo(15m));
        }

        private static PowerTrade CreateTrade(string tradeId, DateTime date, decimal[] volumes)
        {
            var periods = volumes
                .Select((volume, index) => new PowerPeriod(index + 1, volume))
                .ToArray();

            return new PowerTrade(tradeId, date, periods);
        }

        private static async Task<IOrderedEnumerable<AggregatedPeriod>> GenerateAndCaptureAsync(
            IEnumerable<PowerTrade>? trades,
            CancellationToken cancellationToken = default)
        {
            var reportDate = new DateTime(2026, 5, 1);
            var configuration = new Mock<IConfigurationManager>();
            configuration.SetupGet(config => config["ReportFilePath"]).Returns("report.csv");
            configuration.SetupGet(config => config["TempFilePath"]).Returns("report.tmp");

            var provider = new Mock<IPowerTradeProvider>();
            provider.Setup(p => p.GetTradesAsync(reportDate)).ReturnsAsync(trades!);

            IOrderedEnumerable<AggregatedPeriod>? capturedPeriods = null;
            var writer = new Mock<IReportWriter>();
            writer.Setup(w => w.WriteReportAsync(
                    It.IsAny<DateTime>(),
                    It.IsAny<IOrderedEnumerable<AggregatedPeriod>>(),
                    "report.csv",
                    "report.tmp",
                    cancellationToken))
                .Callback<DateTime, IOrderedEnumerable<AggregatedPeriod>, string, string, CancellationToken>(
                    (callbackReportDate, periods, callbackFilePath, callbackTempPath, callbackCancellationToken) =>
                        capturedPeriods = periods)
                .Returns(Task.CompletedTask);

            var service = new ReportGeneratorService(
                configuration.Object,
                provider.Object,
                writer.Object,
                Mock.Of<ILogger<ReportGeneratorService>>());

            await service.GenerateReportAsync(reportDate, cancellationToken);

            return capturedPeriods!;
        }

        private sealed class SinglePassEnumerable<T>(IReadOnlyList<T> items) : IEnumerable<T>
        {
            public int EnumerationCount { get; private set; }

            public IEnumerator<T> GetEnumerator()
            {
                EnumerationCount++;
                return items.GetEnumerator();
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }
}
