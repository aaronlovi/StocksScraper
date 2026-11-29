using System;

namespace Stocks.DataModels.Scoring;

/// <summary>A stored score's fields from the shared scoring core (stocks-scoring-core; V025, Shared Scoring LLD 7.4, 7.5).</summary>
/// <param name="FinancialFiguresJson">The core's financial-scorecard figures as JSON for a financial group's row; null for an ordinary row and on the score list read, which leaves it out (E11a).</param>
/// <param name="IsStale">True when the newest report is older than the stale limit (W-8); shown, never used to filter (O-14).</param>
/// <param name="FxMissing">True when a rate into the price currency was needed and none was within the lag (W-7).</param>
/// <param name="ReportingCurrency">ISO 4217 code of the reported figures, upper-case.</param>
/// <param name="FxRate">Price-currency (USD) units per one unit of <paramref name="ReportingCurrency"/>; null when the figures are in USD or no rate was found.</param>
/// <param name="FxRateDate">The publication date of <paramref name="FxRate"/>; null with it.</param>
/// <param name="FxRateSource">Where <paramref name="FxRate"/> came from (<c>boc</c>, <c>frankfurter-ecb</c>, or both legs joined); null with it.</param>
public sealed record SharedScoreFields(
    string? FinancialFiguresJson,
    bool IsStale,
    bool FxMissing,
    string ReportingCurrency,
    decimal? FxRate,
    DateOnly? FxRateDate,
    string? FxRateSource);
