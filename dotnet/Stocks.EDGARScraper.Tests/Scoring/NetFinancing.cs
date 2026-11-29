using System.Collections.Generic;
using Stocks.Persistence.Services;

namespace Stocks.EDGARScraper.Tests.Scoring;

/// <summary>The net financing the core strips from a year's cash change: the adapter's three issuance figures.</summary>
internal static class NetFinancing {
    public static decimal Of(IReadOnlyDictionary<string, decimal> yearData) =>
        ScoringService.ResolveNetDebtIssuance(yearData) + ScoringService.ResolveNetStockIssuance(yearData)
        + ScoringService.ResolveNetPreferredIssuance(yearData);
}
