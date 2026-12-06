namespace Axpo.PowerIntraDayReport.Core.Models
{
    public record PowerTrade(string TradeId, DateTime Date, PowerPeriod[] Periods);
}
