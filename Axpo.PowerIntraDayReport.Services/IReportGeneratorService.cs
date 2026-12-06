namespace Axpo.PowerIntraDayReport.Services
{
  /// <summary>
  ///Interface for generating reports.
  /// </summary>
  public interface IReportGeneratorService
  {
      ///<summary>
      /// Generates the intra day power position report for a given date.
      ///</summary>
    Task GenerateReportAsync(DateTime reportDate, CancellationToken cancellationToken = default);
  }
}