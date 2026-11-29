using System.Collections.Generic;
using Stocks.Persistence.Services.Scoring;

namespace Stocks.EDGARScraper.Tests.Scoring;

/// <summary>Core figures for the moat metrics' unit tests, which test EDGAR's own metrics apart from the core.</summary>
internal static class MoatTestCore {
    /// <summary>No owner earnings or ROE: those metrics are N/A; a USD filer.</summary>
    public static readonly MoatCoreFigures None = new(
        [], null, false, null, false, new Dictionary<int, decimal>(), new Dictionary<int, decimal>(), 0, 0, null, null, 1m);

    /// <summary>Owner earnings figures only, for the capex ratio, check 6 and the estimated return.</summary>
    public static MoatCoreFigures WithOwnerEarnings(
        decimal? averageOwnerEarnings, decimal? averageCapexPurchases = null, int ownerEarningsYears = 0,
        int positiveYears = 0, decimal? rate = 1m) =>
        None with {
            AverageOwnerEarnings = averageOwnerEarnings,
            AverageCapexPurchases = averageCapexPurchases,
            OwnerEarningsYears = ownerEarningsYears,
            PositiveOwnerEarningsYears = positiveYears,
            OwnerEarningsToPriceRate = rate,
        };
}
