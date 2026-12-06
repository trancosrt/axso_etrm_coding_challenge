using System.Text;

namespace Axpo.PowerIntraDayReport.Writers.CsvReportWriter
{
    /// <inheritdoc/>
    public sealed class ReportFileSystem : IReportFileSystem
    {
        /// <inheritdoc/>
        public void CreateDirectory(string path)
        {
            Directory.CreateDirectory(path);
        }

        /// <inheritdoc/>
        public void CopyFile(string source, string destination, bool overwrite)
        {
            File.Copy(source, destination, overwrite);
        }

        /// <inheritdoc/>
        public void DeleteFile(string path)
        {
            File.Delete(path);
        }

        /// <inheritdoc/>
        public async Task CreateFileWithContent(string filePath, IEnumerable<string> content, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(content);

            await using (var writer = new StreamWriter(filePath, append: false, Encoding.UTF8))
            {
                foreach (var row in content)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await writer.WriteLineAsync(row.AsMemory(), cancellationToken);
                }
            }
        }
    }
}
