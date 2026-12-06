using System.Globalization;
using Axpo.PowerIntraDayReport.Core.Models;
using Axpo.PowerIntraDayReport.Writers.CsvReportWriter;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Axpo.PowerIntraDayReport.Tests
{
    [TestFixture]
    public class ReportWriterTests
    {
        [TestCase("formatter")]
        [TestCase("fileSystem")]
        [TestCase("timeProvider")]
        [TestCase("logger")]
        public void Constructor_NullDependency_ThrowsArgumentNullException(string dependency)
        {
            var formatter = new Mock<IAggregatedPeriodCsvFormatter>().Object;
            var fileSystem = new Mock<IReportFileSystem>().Object;
            var timeProvider = Mock.Of<TimeProvider>();

            Assert.That(
                () => new ReportWriter(
                    dependency == "formatter" ? null! : formatter,
                    dependency == "fileSystem" ? null! : fileSystem,
                    dependency == "timeProvider" ? null! : timeProvider,
                    dependency == "logger" ? null! : NullLogger<ReportWriter>.Instance),
                Throws.ArgumentNullException.With.Property("ParamName").EqualTo(dependency));
        }

        [Test]
        public void WriteReportAsync_NullPeriods_ThrowsArgumentNullExceptionAndDoesNoIO()
        {
            var fileSystem = new Mock<IReportFileSystem>(MockBehavior.Strict);
            var writer = CreateWriter(fileSystem.Object);

            Assert.That(
                async () => await writer.WriteReportAsync(DateTime.UtcNow, null!, "final", "temp"),
                Throws.ArgumentNullException);

            fileSystem.VerifyNoOtherCalls();
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase(null)]
        public void WriteReportAsync_BlankFinalPath_ThrowsArgumentException(string? filePath)
        {
            var writer = CreateWriter(new Mock<IReportFileSystem>().Object);

            Assert.That(
                async () => await writer.WriteReportAsync(DateTime.UtcNow, EmptyPeriods(), filePath!, "temp"),
                Throws.ArgumentException.With.Property("ParamName").EqualTo("filePath"));
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase(null)]
        public void WriteReportAsync_BlankTempPath_ThrowsArgumentException(string? tempPath)
        {
            var writer = CreateWriter(new Mock<IReportFileSystem>().Object);

            Assert.That(
                async () => await writer.WriteReportAsync(DateTime.UtcNow, EmptyPeriods(), "final", tempPath!),
                Throws.ArgumentException.With.Property("ParamName").EqualTo("tempPath"));
        }

        [Test]
        public async Task WriteReportAsync_PassesPeriodsAndCancellationToFormatter()
        {
            var periods = new[]
            {
                new AggregatedPeriod(new DateTime(2026, 1, 1, 12, 0, 0), 10m)
            }.OrderBy(period => period.Time);
            using var cancellationSource = new CancellationTokenSource();
            var formatter = new Mock<IAggregatedPeriodCsvFormatter>();
            formatter.Setup(formatter => formatter.Format(periods, cancellationSource.Token))
                .Returns(["header"]);
            var fileSystem = CreateFileSystemMock();
            var writer = CreateWriter(fileSystem.Object, formatter.Object);

            await writer.WriteReportAsync(DateTime.UtcNow, periods, "final", "temp", cancellationSource.Token);

            formatter.Verify(formatter => formatter.Format(periods, cancellationSource.Token), Times.Once);
        }

        [Test]
        public async Task WriteReportAsync_PassesFormatterRowsToReportFileSystem()
        {
            var rows = new[] { "header", "row 1", "row 2" };
            var formatter = new Mock<IAggregatedPeriodCsvFormatter>();
            formatter.Setup(formatter => formatter.Format(
                    It.IsAny<IOrderedEnumerable<AggregatedPeriod>>(),
                    It.IsAny<CancellationToken>()))
                .Returns(rows);
            var fileSystem = CreateFileSystemMock();
            var writer = CreateWriter(fileSystem.Object, formatter.Object);

            await writer.WriteReportAsync(DateTime.UtcNow, EmptyPeriods(), "final", "temp");

            fileSystem.Verify(fileSystem => fileSystem.CreateFileWithContent(
                It.Is<string>(path => path.StartsWith("temp\\")),
                It.Is<IEnumerable<string>>(content => content.SequenceEqual(rows)),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task WriteReportAsync_CreatesDirectoriesCopiesAndDeletesTempFile()
        {
            var operations = new List<string>();
            var fileSystem = CreateFileSystemMock();
            fileSystem.Setup(fileSystem => fileSystem.CreateDirectory(It.IsAny<string>()))
                .Callback<string>(path => operations.Add($"create:{path}"));
            fileSystem.Setup(fileSystem => fileSystem.CreateFileWithContent(
                    It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
                .Callback<string, IEnumerable<string>, CancellationToken>((path, _, _) => operations.Add($"create-file:{path}"))
                .Returns(Task.CompletedTask);
            fileSystem.Setup(fileSystem => fileSystem.CopyFile(It.IsAny<string>(), It.IsAny<string>(), true))
                .Callback<string, string, bool>((source, destination, _) => operations.Add($"copy:{source}->{destination}"));
            fileSystem.Setup(fileSystem => fileSystem.DeleteFile(It.IsAny<string>()))
                .Callback<string>(path => operations.Add($"delete:{path}"));
            var writer = CreateWriter(fileSystem.Object);

            await writer.WriteReportAsync(DateTime.UtcNow, EmptyPeriods(), "final", "temp");

            Assert.That(operations, Does.Contain("create:temp"));
            Assert.That(operations, Does.Contain("create:final"));
            Assert.That(operations.Any(operation => operation.StartsWith("create-file:")), Is.True);
            Assert.That(operations[^1], Does.StartWith("delete:"));
            Assert.That(operations.FindIndex(operation => operation.StartsWith("create-file:")),
                Is.LessThan(operations.FindIndex(operation => operation.StartsWith("copy:"))));
            Assert.That(operations.FindIndex(operation => operation.StartsWith("copy:")),
                Is.LessThan(operations.FindIndex(operation => operation.StartsWith("delete:"))));
        }

        [TestCase("2026-01-15T12:30:00Z", "20260115", "1230")]
        [TestCase("2026-07-15T12:30:00Z", "20260715", "1330")]
        public async Task WriteReportAsync_UsesLondonTimeForFileName(string utcTimestamp, string expectedDate, string expectedTime)
        {
            var utcTime = DateTimeOffset.Parse(utcTimestamp, CultureInfo.InvariantCulture);
            var timeProvider = new Mock<TimeProvider>();
            timeProvider.Setup(provider => provider.GetUtcNow()).Returns(utcTime);
            var fileSystem = CreateFileSystemMock();
            var writer = CreateWriter(fileSystem.Object, timeProvider: timeProvider.Object);

            await writer.WriteReportAsync(DateTime.UtcNow, EmptyPeriods(), "final", "temp");

            var fileName = $"PowerPosition_{expectedDate}_{expectedTime}.csv";
            fileSystem.Verify(fileSystem => fileSystem.CreateFileWithContent(
                It.Is<string>(path => path.EndsWith(fileName, StringComparison.Ordinal)),
                It.IsAny<IEnumerable<string>>(),
                It.IsAny<CancellationToken>()), Times.Once);
            fileSystem.Verify(fileSystem => fileSystem.CopyFile(
                It.IsAny<string>(),
                It.Is<string>(path => path.EndsWith(fileName, StringComparison.Ordinal)),
                true), Times.Once);
        }

        [Test]
        public void WriteReportAsync_PreCanceledToken_DoesNoIO()
        {
            var fileSystem = new Mock<IReportFileSystem>(MockBehavior.Strict);
            var writer = CreateWriter(fileSystem.Object);
            using var cancellationSource = new CancellationTokenSource();
            cancellationSource.Cancel();

            Assert.That(
                async () => await writer.WriteReportAsync(
                    DateTime.UtcNow, EmptyPeriods(), "final", "temp", cancellationSource.Token),
                Throws.InstanceOf<OperationCanceledException>());

            fileSystem.VerifyNoOtherCalls();
        }

        [Test]
        public void WriteReportAsync_FormatterFailure_DoesNotCreateCopyOrDelete()
        {
            var formatter = new Mock<IAggregatedPeriodCsvFormatter>();
            formatter.Setup(formatter => formatter.Format(
                    It.IsAny<IOrderedEnumerable<AggregatedPeriod>>(),
                    It.IsAny<CancellationToken>()))
                .Throws(new InvalidOperationException("formatter failed"));
            var fileSystem = CreateFileSystemMock();
            var writer = CreateWriter(fileSystem.Object, formatter.Object);

            Assert.That(
                async () => await writer.WriteReportAsync(DateTime.UtcNow, EmptyPeriods(), "final", "temp"),
                Throws.InstanceOf<InvalidOperationException>().With.Message.EqualTo("formatter failed"));

            fileSystem.Verify(fileSystem => fileSystem.CreateFileWithContent(It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()), Times.Never);
            fileSystem.Verify(fileSystem => fileSystem.CopyFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
            fileSystem.Verify(fileSystem => fileSystem.DeleteFile(It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void WriteReportAsync_CreateFileFailure_DoesNotCopyOrDelete()
        {
            var fileSystem = CreateFileSystemMock();
            fileSystem.Setup(fileSystem => fileSystem.CreateFileWithContent(
                    It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new IOException("create failed"));
            var writer = CreateWriter(fileSystem.Object);

            Assert.That(
                async () => await writer.WriteReportAsync(DateTime.UtcNow, EmptyPeriods(), "final", "temp"),
                Throws.InstanceOf<IOException>().With.Message.EqualTo("create failed"));

            fileSystem.Verify(fileSystem => fileSystem.CopyFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
            fileSystem.Verify(fileSystem => fileSystem.DeleteFile(It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void WriteReportAsync_CopyFailure_DoesNotDeleteTempFile()
        {
            var fileSystem = CreateFileSystemMock();
            fileSystem.Setup(fileSystem => fileSystem.CopyFile(It.IsAny<string>(), It.IsAny<string>(), true))
                .Throws(new IOException("copy failed"));
            var writer = CreateWriter(fileSystem.Object);

            Assert.That(
                async () => await writer.WriteReportAsync(DateTime.UtcNow, EmptyPeriods(), "final", "temp"),
                Throws.InstanceOf<IOException>().With.Message.EqualTo("copy failed"));

            fileSystem.Verify(fileSystem => fileSystem.DeleteFile(It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void WriteReportAsync_DeleteFailure_PropagatesException()
        {
            var fileSystem = CreateFileSystemMock();
            fileSystem.Setup(fileSystem => fileSystem.DeleteFile(It.IsAny<string>()))
                .Throws(new IOException("delete failed"));
            var writer = CreateWriter(fileSystem.Object);

            Assert.That(
                async () => await writer.WriteReportAsync(DateTime.UtcNow, EmptyPeriods(), "final", "temp"),
                Throws.InstanceOf<IOException>().With.Message.EqualTo("delete failed"));

            fileSystem.Verify(fileSystem => fileSystem.CopyFile(It.IsAny<string>(), It.IsAny<string>(), true), Times.Once);
        }

        private static IOrderedEnumerable<AggregatedPeriod> EmptyPeriods()
        {
            return Array.Empty<AggregatedPeriod>().OrderBy(period => period.Time);
        }

        private static Mock<IReportFileSystem> CreateFileSystemMock()
        {
            var fileSystem = new Mock<IReportFileSystem>(MockBehavior.Strict);
            fileSystem.Setup(fileSystem => fileSystem.CreateDirectory(It.IsAny<string>()));
            fileSystem.Setup(fileSystem => fileSystem.CreateFileWithContent(
                    It.IsAny<string>(),
                    It.IsAny<IEnumerable<string>>(),
                    It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            fileSystem.Setup(fileSystem => fileSystem.CopyFile(It.IsAny<string>(), It.IsAny<string>(), true));
            fileSystem.Setup(fileSystem => fileSystem.DeleteFile(It.IsAny<string>()));
            return fileSystem;
        }

        private static ReportWriter CreateWriter(
            IReportFileSystem fileSystem,
            IAggregatedPeriodCsvFormatter? formatter = null,
            TimeProvider? timeProvider = null)
        {
            var formatterMock = new Mock<IAggregatedPeriodCsvFormatter>();
            formatterMock.Setup(formatter => formatter.Format(
                    It.IsAny<IOrderedEnumerable<AggregatedPeriod>>(),
                    It.IsAny<CancellationToken>()))
                .Returns(["header"]);

            var timeProviderMock = new Mock<TimeProvider>();
            timeProviderMock.Setup(provider => provider.GetUtcNow())
                .Returns(new DateTimeOffset(2026, 1, 15, 12, 30, 0, TimeSpan.Zero));

            return new ReportWriter(
                formatter ?? formatterMock.Object,
                fileSystem,
                timeProvider ?? timeProviderMock.Object,
                NullLogger<ReportWriter>.Instance);
        }
    }
}
