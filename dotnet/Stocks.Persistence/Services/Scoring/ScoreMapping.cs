using System;
using System.Collections.Generic;
using System.Text.Json;
using InnoAndLogic.Scoring.Rules.Aggregation;
using InnoAndLogic.Scoring.Rules.Common;
using InnoAndLogic.Scoring.Rules.Evaluation;
using Stocks.DataModels.Scoring;

namespace Stocks.Persistence.Services.Scoring;

/// <summary>
/// The shared core's score → EDGAR's stored row, checks and page metrics (Shared Scoring LLD 14.2, E6a). Amounts come
/// from <see cref="ScoreResult.DisplayFigures"/>, the figures in the price currency (or unconverted without a rate).
/// </summary>
public static class ScoreMapping {
    /// <summary>The stored row of one scored company.</summary>
    public static CompanyScoreSummary ToSummary(
        ulong companyId, string cik, string? companyName, string? ticker, string? exchange,
        decimal? pricePerShare, DateOnly? priceDate, long? sharesOutstanding, DateTime computedAt, CoreScore core) {
        ScoreResult score = core.Score;
        CompanyFigures figures = score.DisplayFigures;
        return new CompanyScoreSummary(
            companyId, cik, companyName, ticker, exchange,
            score.Score, score.ComputableChecks, figures.HistoryYears,
            figures.BookValue, score.MarketCap,
            score.DebtToEquity, score.PriceToBook, score.DebtToBook,
            figures.AdjustedRetainedEarnings, figures.AverageNetCashFlow,
            figures.AverageOwnerEarnings, figures.RoeCashFlow.Value, figures.RoeOwnerEarnings.Value,
            score.EstimatedReturnCashFlow, score.EstimatedReturnOwnerEarnings,
            pricePerShare, priceDate, sharesOutstanding,
            figures.LatestDividendsPaid, score.MaxPrice, score.PercentageUpside, computedAt,
            ScoreEncoding.Encode(score),
            Shared: ToSharedFields(core));
    }

    /// <summary>The 16 checks as EDGAR's <see cref="ScoringCheck"/>s, one to one.</summary>
    public static IReadOnlyList<ScoringCheck> ToChecks(ScoreResult score) {
        var checks = new List<ScoringCheck>(score.Checks.Count);
        foreach (CheckResult check in score.Checks)
            checks.Add(new ScoringCheck(check.Number, check.Name, check.Figure, check.Threshold, ToResult(check.Outcome)));
        return checks;
    }

    /// <summary>The core's outcome as EDGAR's result.</summary>
    public static ScoringCheckResult ToResult(CheckOutcome outcome) => outcome switch {
        CheckOutcome.Pass => ScoringCheckResult.Pass,
        CheckOutcome.Fail => ScoringCheckResult.Fail,
        _ => ScoringCheckResult.NotAvailable,
    };

    /// <summary>The one-company page's metrics from the same score (E11a reshapes the page's DTOs).</summary>
    public static DerivedMetrics ToDerivedMetrics(ScoreResult score) {
        CompanyFigures figures = score.DisplayFigures;
        return new DerivedMetrics(
            figures.BookValue, score.MarketCap,
            score.DebtToEquity, score.PriceToBook, score.DebtToBook,
            figures.AdjustedRetainedEarnings, figures.OldestRetainedEarnings,
            figures.AverageNetCashFlow, figures.AverageOwnerEarnings,
            figures.RoeCashFlow.Value, figures.RoeOwnerEarnings.Value,
            score.EstimatedReturnCashFlow, score.EstimatedReturnOwnerEarnings,
            figures.LatestDividendsPaid,
            figures.Equity,
            figures.RoeCashFlow.SignFail,
            figures.RoeOwnerEarnings.SignFail);
    }

    /// <summary>The core's extra row fields (V025): the financial figures as JSON, stale, FX and the rate used.</summary>
    public static SharedScoreFields ToSharedFields(CoreScore core) {
        ScoreResult score = core.Score;
        string? financialJson = score.DisplayFigures.Financial is null
            ? null
            : JsonSerializer.Serialize(score.DisplayFigures.Financial);
        return new SharedScoreFields(
            financialJson,
            score.IsStale,
            score.FxMissing,
            core.Build.Input.ReportingCurrency,
            score.ReportingToPriceUsed?.Rate,
            score.ReportingToPriceUsed?.RateDate,
            score.ReportingToPriceUsed?.Source);
    }
}
