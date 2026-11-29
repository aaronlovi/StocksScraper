using System;
using System.Collections.Generic;
using InnoAndLogic.Scoring.Rules.Aggregation;
using InnoAndLogic.Scoring.Rules.Evaluation;
using InnoAndLogic.Scoring.Rules.Input;
using InnoAndLogic.Scoring.Rules.Options;
using Stocks.DataModels.Scoring;
using CoreResult = InnoAndLogic.Scoring.Rules.Common.Result<Stocks.Persistence.Services.Scoring.CoreScore>;

namespace Stocks.Persistence.Services.Scoring;

/// <summary>One company scored on the shared core.</summary>
/// <param name="Build">The adapter's input and what it dropped for another currency.</param>
/// <param name="Figures">Stage 1's figures, in the reporting currency.</param>
/// <param name="Score">Stage 2's score at the price and scoring date.</param>
public sealed record CoreScore(CompanyInputBuild Build, CompanyFigures Figures, ScoreResult Score);

/// <summary>
/// Scores one company on the shared scoring core (Shared Scoring LLD 14.2, E6a): EDGAR's facts through the adapter, then
/// the core's <see cref="Aggregator.Aggregate"/> and <see cref="Evaluator.Evaluate"/> with the core's default rules.
/// </summary>
public static class ScoringCoreRunner {
    /// <summary>EDGAR's prices are US listings' closes, in US dollars.</summary>
    public const string PriceCurrency = "USD";

    private static readonly AggregationRules AggregationRules = new();
    private static readonly EvaluationRules EvaluationRules = new();

    /// <summary>
    /// Scores a company from its fetched facts. The group comes from <paramref name="sicCode"/>; the share count is also
    /// the economic-earnings guards' market count. No FX rate is passed yet (E6b), so figures in another currency than
    /// USD leave the price- and floor-based checks N/A with <see cref="ScoreResult.FxMissing"/>. A failure is the core's
    /// (an input that breaks its contract), for the caller to log and count.
    /// </summary>
    public static CoreResult Score(
        ulong companyId, IReadOnlyCollection<ScoringConceptValue> values, int? sicCode,
        decimal? pricePerShare, DateOnly? priceDate, long? sharesOutstanding, DateOnly scoringDate) {
        CompanyInputBuild build = ScoringCoreAdapter.BuildCompanyInput(
            companyId, values, FinancialGroupMap.ForSic(sicCode), sharesOutstanding);

        InnoAndLogic.Scoring.Rules.Common.Result<CompanyFigures> figures = Aggregator.Aggregate(build.Input, AggregationRules);
        if (figures.IsFailure)
            return CoreResult.Failure(figures.ErrorCode, figures.ErrorMessage);

        var market = new MarketInput(pricePerShare, priceDate, PriceCurrency, sharesOutstanding,
            ReportingToPrice: null, UsdToPrice: null, ReportingCurrencyOverride: null, scoringDate);
        InnoAndLogic.Scoring.Rules.Common.Result<ScoreResult> score = Evaluator.Evaluate(figures.Value!, market, EvaluationRules);
        if (score.IsFailure)
            return CoreResult.Failure(score.ErrorCode, score.ErrorMessage);

        return CoreResult.Success(new CoreScore(build, figures.Value!, score.Value!));
    }
}
