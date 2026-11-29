using System;

namespace Stocks.DataModels.Scoring;

/// <summary>
/// A company's stored value score row. <see cref="CheckResults"/> holds the check results
/// in the core's <see cref="InnoAndLogic.Scoring.Rules.Evaluation.ScoreEncoding"/> (17 letters,
/// or the legacy 15 from before the core); null for rows written before they were stored. <see cref="Shared"/> holds the shared scoring core's extra fields (V025); null for today's
/// scoring, written as nulls.
/// </summary>
public record CompanyScoreSummary(
    ulong CompanyId,
    string Cik,
    string? CompanyName,
    string? Ticker,
    string? Exchange,
    int OverallScore,
    int ComputableChecks,
    int YearsOfData,
    decimal? BookValue,
    decimal? MarketCap,
    decimal? DebtToEquityRatio,
    decimal? PriceToBookRatio,
    decimal? DebtToBookRatio,
    decimal? AdjustedRetainedEarnings,
    decimal? AverageNetCashFlow,
    decimal? AverageOwnerEarnings,
    decimal? AverageRoeCF,
    decimal? AverageRoeOE,
    decimal? EstimatedReturnCF,
    decimal? EstimatedReturnOE,
    decimal? PricePerShare,
    DateOnly? PriceDate,
    long? SharesOutstanding,
    decimal? CurrentDividendsPaid,
    decimal? MaxBuyPrice,
    decimal? PercentageUpside,
    DateTime ComputedAt,
    string? CheckResults = null,
    int? SicCode = null,
    string? SicDescription = null,
    SharedScoreFields? Shared = null) {
    /// <summary>A SIC in the financial group map (<see cref="FinancialGroupMap.IsFinancial"/>). Report reads fill the SIC; scoring does not.</summary>
    public bool IsFinancial => FinancialGroupMap.IsFinancial(SicCode);
}
