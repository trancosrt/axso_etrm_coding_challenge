namespace Axpo.PowerIntraDayReport.Core.Models
{
    /// <summary>
    /// Record used to track power periods
    /// </summary>
    /// <param name="Period">The period id</param>
    /// <param name="Volume">The period volume. It is a decimal to prevent data loss during operations.</param>
    public record PowerPeriod(int Period, decimal Volume);
}
