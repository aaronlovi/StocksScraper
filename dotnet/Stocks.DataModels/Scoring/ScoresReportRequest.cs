using Scorecard = InnoAndLogic.Scoring.Rules.Common.Scorecard;

namespace Stocks.DataModels.Scoring;

public enum ScoresSortBy {
    OverallScore,
    BookValue,
    MarketCap,
    EstimatedReturnCF,
    EstimatedReturnOE,
    DebtToEquityRatio,
    PriceToBookRatio,
    MaxBuyPrice,
    PercentageUpside,
    AverageRoeCF,
    AverageRoeOE
}

public enum SortDirection {
    Ascending,
    Descending
}

/// <summary>
/// Score report filter. <see cref="Financials"/> applies to the value and moat score reports
/// (and the backtest); the Graham snapshot report ignores it.
/// </summary>
/// <param name="Scorecard">The value score list only (E11b): rows scored on this scorecard, read from the stored check
/// string's letter; a legacy row (before the core) matches none. Null = every row.</param>
public record ScoresFilter(int? MinScore, int? MaxScore, string? Exchange,
    FinancialsFilter Financials = FinancialsFilter.All, Scorecard? Scorecard = null);
