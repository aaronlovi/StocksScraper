using System;
using System.Collections.Generic;
using FinancialFigures = InnoAndLogic.Scoring.Rules.Aggregation.FinancialFigures;
using Scorecard = InnoAndLogic.Scoring.Rules.Common.Scorecard;

namespace Stocks.DataModels.Scoring;

/// <summary>One company's value score for its page, computed on request on the shared core.</summary>
/// <param name="RawDataByYear">The fetched facts by annual year key, then concept name; amounts as reported.</param>
/// <param name="Metrics">The page's metrics from the same score, amounts in <paramref name="DisplayCurrency"/>.</param>
/// <param name="Checks">The 16 checks, with the core's names and thresholds for <paramref name="Scorecard"/>.</param>
/// <param name="OverallScore">The number of checks passed.</param>
/// <param name="ComputableChecks">The number of checks passed or failed.</param>
/// <param name="YearsOfData">The history years the core counted (its window's annual years).</param>
/// <param name="PricePerShare">The latest close in USD; null without a price.</param>
/// <param name="PriceDate">The date of <paramref name="PricePerShare"/>; null with it.</param>
/// <param name="SharesOutstanding">The newest shares outstanding; null when no filing reports them.</param>
/// <param name="MaxBuyPrice">The highest price per share the rules accept, in USD; null when it can't be computed or is ≤ 0.</param>
/// <param name="PercentageUpside">(max price − price) ÷ price × 100; null without both.</param>
/// <param name="Scorecard">The scorecard the checks come from (the company's financial group, or ordinary).</param>
/// <param name="Shared">The core's stale and FX fields, as a stored row holds them.</param>
/// <param name="DisplayCurrency">ISO 4217 code of the amounts shown: the price currency, or the reporting currency without a rate.</param>
/// <param name="FinancialFigures">The financial scorecard's figures in <paramref name="DisplayCurrency"/>; null on the ordinary scorecard.</param>
public record ScoringResult(
    IReadOnlyDictionary<int, IReadOnlyDictionary<string, decimal>> RawDataByYear,
    DerivedMetrics Metrics,
    IReadOnlyList<ScoringCheck> Checks,
    int OverallScore,
    int ComputableChecks,
    int YearsOfData,
    decimal? PricePerShare,
    DateOnly? PriceDate,
    long? SharesOutstanding,
    decimal? MaxBuyPrice,
    decimal? PercentageUpside,
    Scorecard Scorecard,
    SharedScoreFields Shared,
    string DisplayCurrency,
    FinancialFigures? FinancialFigures);
