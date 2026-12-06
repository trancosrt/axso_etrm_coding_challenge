using System.Globalization;
using Axpo.PowerIntraDayReport.Services;
using Axpo.PowerIntraDayReport.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Axpo.PowerIntraDayReport.Tests
{
    [TestFixture]
    public class SchedulerTests
    {
        [Test]
        public async Task ExecuteAsync_FailureTriggersConfiguredRetries()
        {
            var allAttemptsComplete = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var service = new Mock<IReportGeneratorService>(MockBehavior.Strict);
            var attemptCount = 0;

            service
                .Setup(s => s.GenerateReportAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .Returns<DateTime, CancellationToken>((_, _) =>
                {
                    attemptCount++;
                    if (attemptCount <= 2)
                    {
                        throw new InvalidOperationException("Expected test failure");
                    }

                    allAttemptsComplete.TrySetResult();
                    return Task.CompletedTask;
                });

            var configuration = CreateConfiguration(retryIntervalSeconds: 0.02, retryCount: 2);
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var scheduler = CreateScheduler(configuration, service.Object);

            await scheduler.StartAsync(cancellation.Token);

            await allAttemptsComplete.Task.WaitAsync(cancellation.Token);

            Assert.That(attemptCount, Is.EqualTo(3));

            await scheduler.StopAsync(CancellationToken.None);
        }

        [Test]
        public async Task ExecuteAsync_RunTimeoutIsHandledAndNextScheduledRunStarts()
        {
            var secondRunStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var service = new Mock<IReportGeneratorService>(MockBehavior.Strict);
            var attemptCount = 0;

            service
                .Setup(s => s.GenerateReportAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .Returns<DateTime, CancellationToken>((_, cancellationToken) =>
                {
                    var attempt = Interlocked.Increment(ref attemptCount);
                    if (attempt == 1)
                    {
                        return Task.Delay(Timeout.Infinite, cancellationToken);
                    }

                    secondRunStarted.TrySetResult();
                    return Task.CompletedTask;
                });

            var configuration = CreateConfiguration();
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var scheduler = CreateScheduler(
                configuration,
                service.Object,
                reportingInterval: TimeSpan.FromMilliseconds(50));

            await scheduler.StartAsync(cancellation.Token);
            await secondRunStarted.Task.WaitAsync(cancellation.Token);

            Assert.That(Volatile.Read(ref attemptCount), Is.AtLeast(2));

            await scheduler.StopAsync(CancellationToken.None);
        }

        [Test]
        public async Task ExecuteAsync_SecondFailureStillAllowsPeriodicTicks()
        {
            var callCount = 0;
            var periodicTickReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var service = new Mock<IReportGeneratorService>(MockBehavior.Strict);

            service
                .Setup(s => s.GenerateReportAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .Returns<DateTime, CancellationToken>((_, _) =>
                {
                    var attempt = Interlocked.Increment(ref callCount);
                    if (attempt == 1)
                    {
                        throw new InvalidOperationException("Initial scheduled failure");
                    }

                    if (attempt >= 5)
                    {
                        periodicTickReached.TrySetResult();
                    }

                    return Task.CompletedTask;
                });

            var configuration = CreateConfiguration(retryIntervalSeconds: 0.25, retryCount: 2);
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var scheduler = CreateScheduler(
                configuration,
                service.Object,
                reportingInterval: TimeSpan.FromMilliseconds(40));

            await scheduler.StartAsync(cancellation.Token);

            await periodicTickReached.Task.WaitAsync(cancellation.Token);

            Assert.That(Volatile.Read(ref callCount), Is.AtLeast(5));

            await scheduler.StopAsync(CancellationToken.None);
        }

        [Test]
        public async Task ExecuteAsync_SuccessDoesNotScheduleRetry()
        {
            var callCount = 0;
            var enoughTicksReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var service = new Mock<IReportGeneratorService>(MockBehavior.Strict);

            service
                .Setup(s => s.GenerateReportAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .Returns<DateTime, CancellationToken>((_, _) =>
                {
                    var attempt = Interlocked.Increment(ref callCount);
                    if (attempt >= 3)
                    {
                        enoughTicksReached.TrySetResult();
                    }

                    return Task.CompletedTask;
                });

            var configuration = CreateConfiguration(retryIntervalSeconds: 0.08, retryCount: 3);
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var scheduler = CreateScheduler(
                configuration,
                service.Object,
                reportingInterval: TimeSpan.FromMilliseconds(30));

            await scheduler.StartAsync(cancellation.Token);

            await enoughTicksReached.Task.WaitAsync(cancellation.Token);

            Assert.That(Volatile.Read(ref callCount), Is.AtLeast(3));

            await scheduler.StopAsync(CancellationToken.None);
        }

        [Test]
        public void Constructor_InvalidConfiguredRetryIntervalThrowsInvalidOperationException()
        {
            var configuration = CreateConfiguration(retryIntervalSeconds: 0);
            var service = Mock.Of<IReportGeneratorService>();

            var exception = Assert.Throws<InvalidOperationException>(
                () => CreateScheduler(configuration, service));

            Assert.That(exception!.Message, Does.Contain("RetryIntervalSeconds"));
        }

        [Test]
        public void Constructor_InvalidConfiguredRetryCountThrowsInvalidOperationException()
        {
            var configuration = CreateConfiguration(retryCount: 0);
            var service = Mock.Of<IReportGeneratorService>();

            var exception = Assert.Throws<InvalidOperationException>(
                () => CreateScheduler(configuration, service));

            Assert.That(exception!.Message, Does.Contain("RetryCount"));
        }

        [Test]
        public void Constructor_InvalidRetryIntervalThrowsArgumentOutOfRangeException()
        {
            var configuration = CreateConfiguration();
            var service = Mock.Of<IReportGeneratorService>();

            var exception = Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateScheduler(configuration, service, retryInterval: TimeSpan.Zero));

            Assert.That(exception!.ParamName, Is.EqualTo("retryInterval"));
        }

        [Test]
        public async Task ExecuteAsync_SuccessfulTickCancelsPendingRetry()
        {
            var callCount = 0;
            var retryDelayStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var retryCancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var periodicSuccessReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var service = new Mock<IReportGeneratorService>(MockBehavior.Strict);

            service
                .Setup(s => s.GenerateReportAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .Returns<DateTime, CancellationToken>((_, _) =>
                {
                    var attempt = Interlocked.Increment(ref callCount);

                    if (attempt == 1)
                    {
                        throw new InvalidOperationException("Initial scheduled failure");
                    }

                    periodicSuccessReached.TrySetResult();
                    return Task.CompletedTask;
                });

            var configuration = CreateConfiguration(retryIntervalSeconds: 1, retryCount: 5);
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var scheduler = CreateScheduler(
                configuration,
                service.Object,
                reportingInterval: TimeSpan.FromMilliseconds(50),
                retryInterval: TimeSpan.FromMilliseconds(200),
                retryDelayAsync: async (delay, token) =>
                {
                    retryDelayStarted.TrySetResult();
                    try
                    {
                        await Task.Delay(Timeout.Infinite, token);
                    }
                    catch (OperationCanceledException)
                    {
                        retryCancelled.TrySetResult();
                        throw;
                    }
                });

            await scheduler.StartAsync(cancellation.Token);

            await retryDelayStarted.Task.WaitAsync(cancellation.Token);
            await periodicSuccessReached.Task.WaitAsync(cancellation.Token);
            await retryCancelled.Task.WaitAsync(cancellation.Token);

            Assert.That(Volatile.Read(ref callCount), Is.EqualTo(2),
                "The later successful periodic tick should cancel the stale retry before it can fire again.");

            await scheduler.StopAsync(CancellationToken.None);
        }

        private static Scheduler CreateScheduler(
            IConfigurationManager configuration,
            IReportGeneratorService service,
            TimeProvider? timeProvider = null,
            TimeSpan? reportingInterval = null,
            TimeSpan? retryInterval = null,
            int? retryCount = null,
            Func<TimeSpan, CancellationToken, Task>? retryDelayAsync = null)
        {
            return new Scheduler(
                configuration,
                NullLogger<Scheduler>.Instance,
                service,
                timeProvider: timeProvider,
                reportingInterval: reportingInterval,
                retryInterval: retryInterval,
                retryCount: retryCount,
                retryDelayAsync: retryDelayAsync);
        }

        private static IConfigurationManager CreateConfiguration(
            double retryIntervalSeconds = 30,
            int retryCount = 3)
        {
            var configuration = new Mock<IConfigurationManager>();
            configuration.SetupGet(c => c["ReportingInterval"]).Returns("5");
            configuration.SetupGet(c => c["RetryIntervalSeconds"])
                .Returns(retryIntervalSeconds.ToString(CultureInfo.InvariantCulture));
            configuration.SetupGet(c => c["RetryCount"])
                .Returns(retryCount.ToString(CultureInfo.InvariantCulture));
            return configuration.Object;
        }
    }
}
