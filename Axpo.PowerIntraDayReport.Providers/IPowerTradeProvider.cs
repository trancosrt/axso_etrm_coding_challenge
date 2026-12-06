namespace Axpo.PowerIntraDayReport.Providers
{
    public interface IPowerTradeProvider
    {
        Task<IEnumerable<Core.Models.PowerTrade>> GetTradesAsync(
            DateTime date,
            CancellationToken cancellationToken = default);
    }
}
