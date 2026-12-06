namespace Axpo.PowerIntraDayReport.Writers.CsvReportWriter
{
    /// <summary>
    /// Interface to a system to interact with the host's file system
    /// </summary>
    public interface IReportFileSystem
    {
        /// <summary>
        /// Creates a physical directory. If it doesn't exist, it's created.
        /// </summary>
        void CreateDirectory(string path);

        /// <summary>
        /// Copies the source file to the indicated destination. 
        /// If the destination file's path doesn't exist, it's created.
        /// </summary>
        void CopyFile(string sourceFilePath, string destinationFilePath, bool overwrite);

        /// <summary>
        /// Physically deletes the file
        /// </summary>
        void DeleteFile(string path);

        /// <summary>
        /// Creates a file with the supplied content in the given file path.
        /// Each item in the content collection is added as a NEW line in the file.
        /// </summary>
        Task CreateFileWithContent(string filePath, IEnumerable<string> content, CancellationToken cancellationToken = default);
    }
}
