using System;
using System.Text.Json.Serialization;
using InnoAndLogic.Scoring.Rules.Evaluation;
using DecodeResult = InnoAndLogic.Scoring.Rules.Common.Result<InnoAndLogic.Scoring.Rules.Evaluation.DecodedScore>;
using Scorecard = InnoAndLogic.Scoring.Rules.Common.Scorecard;

namespace Stocks.DataModels.Scoring;

/// <summary>
/// A company's stored value score row. <see cref="CheckResults"/> holds the check results in the core's
/// <see cref="ScoreEncoding"/> (17 letters, or the legacy 15 from before the core); null for rows written before
/// they were stored. <see cref="Shared"/> holds the shared scoring core's extra fields (V025); null for a row from
/// before the core, and on reads that leave them out (the snapshot reads).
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

    /// <summary>
    /// The scorecard the stored checks come from, read from the check string's first letter; null for a legacy
    /// 15-letter string (before the core), a missing one or a malformed one. A badge from it always matches the checks.
    /// Serialized as <c>scorecardName</c>, the page's key, since a page's <c>scorecard</c> is its check list.
    /// </summary>
    [JsonPropertyName("scorecardName")]
    public Scorecard? Scorecard {
        get {
            DecodeResult decoded = ScoreEncoding.Decode(CheckResults);
            return decoded.IsSuccess && !decoded.Value!.IsLegacy ? decoded.Value.Scorecard : null;
        }
    }
}
