using Axpo.PowerIntraDayReport.Writers.CsvReportWriter;

namespace Axpo.PowerIntraDayReport.Tests
{
    [TestFixture]
    public class ReportFileSystemTests
    {
        private string _tempDirectory = null!;

        [SetUp]
        public void SetUp()
        {
            _tempDirectory = Path.Combine(Path.GetTempPath(), $"AxpoReportTests-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_tempDirectory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempDirectory))
                Directory.Delete(_tempDirectory, recursive: true);
        }

        [Test]
        public async Task CreateFileWithContent_WritesAllRowsWithLineEndings()
        {
            var fileSystem = new ReportFileSystem();
            var filePath = Path.Combine(_tempDirectory, "report.csv");

            await fileSystem.CreateFileWithContent(filePath, ["header", "row 1", "row 2"]);

            Assert.That(File.ReadAllLines(filePath), Is.EqualTo(new[] { "header", "row 1", "row 2" }));
        }

        [Test]
        public void CreateFileWithContent_PreCanceledToken_DoesNotCreateFile()
        {
            var fileSystem = new ReportFileSystem();
            var filePath = Path.Combine(_tempDirectory, "report.csv");
            using var cancellationSource = new CancellationTokenSource();
            cancellationSource.Cancel();

            Assert.That(
                async () => await fileSystem.CreateFileWithContent(filePath, ["header"], cancellationSource.Token),
                Throws.InstanceOf<OperationCanceledException>());

            Assert.That(File.Exists(filePath), Is.False);
        }

        [Test]
        public async Task CreateFileWithContent_EmptyContent_CreatesEmptyFile()
        {
            var fileSystem = new ReportFileSystem();
            var filePath = Path.Combine(_tempDirectory, "report.csv");

            await fileSystem.CreateFileWithContent(filePath, []);

            Assert.That(File.Exists(filePath), Is.True);
            Assert.That(File.ReadAllText(filePath), Is.Empty);
        }

        [Test]
        public void CreateFileWithContent_NullContent_ThrowsArgumentNullException()
        {
            var fileSystem = new ReportFileSystem();
            var filePath = Path.Combine(_tempDirectory, "report.csv");

            Assert.That(
                async () => await fileSystem.CreateFileWithContent(filePath, null!),
                Throws.ArgumentNullException);
        }

        [Test]
        public void CopyFile_CopiesSourceToDestinationAndCanOverwrite()
        {
            var fileSystem = new ReportFileSystem();
            var sourcePath = Path.Combine(_tempDirectory, "source.csv");
            var destinationPath = Path.Combine(_tempDirectory, "destination.csv");
            File.WriteAllText(sourcePath, "source");
            File.WriteAllText(destinationPath, "old");

            fileSystem.CopyFile(sourcePath, destinationPath, overwrite: true);

            Assert.That(File.ReadAllText(destinationPath), Is.EqualTo("source"));
        }

        [Test]
        public void DeleteFile_RemovesFile()
        {
            var fileSystem = new ReportFileSystem();
            var filePath = Path.Combine(_tempDirectory, "report.csv");
            File.WriteAllText(filePath, "content");

            fileSystem.DeleteFile(filePath);

            Assert.That(File.Exists(filePath), Is.False);
        }

        [Test]
        public void CreateDirectory_CreatesDirectory()
        {
            var fileSystem = new ReportFileSystem();
            var directoryPath = Path.Combine(_tempDirectory, "nested", "reports");

            fileSystem.CreateDirectory(directoryPath);

            Assert.That(Directory.Exists(directoryPath), Is.True);
        }
    }
}
