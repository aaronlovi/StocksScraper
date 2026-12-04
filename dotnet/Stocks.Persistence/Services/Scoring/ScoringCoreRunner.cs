using System;
using System.Collections.Generic;
using InnoAndLogic.Scoring.Data.Fx;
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

/// <summary>One company's moat aggregation on the shared core.</summary>
/// <param name="Build">The adapter's input and what it dropped for another currency.</param>
/// <param name="Figures">Stage 1's figures over the moat's eight-year window, in the reporting currency.</param>
public sealed record MoatAggregation(CompanyInputBuild Build, CompanyFigures Figures);

/// <summary>
/// Scores one company on the shared scoring core (Shared Scoring LLD 14.2, E6a): EDGAR's facts through the adapter, then
/// the core's <see cref="Aggregator.Aggregate"/> and <see cref="Evaluator.Evaluate"/> with the core's default rules.
/// </summary>
public static class ScoringCoreRunner {
    /// <summary>EDGAR's prices are US listings' closes, in US dollars.</summary>
    public const string PriceCurrency = "USD";

    /// <summary>The moat's window: eight annual years (Q-18; the moat's history check asks for seven).</summary>
    public const int MoatWindowYears = 8;

    internal static readonly AggregationRules AggregationRules = new();

    private static readonly AggregationRules MoatAggregationRules = new() { WindowYears = MoatWindowYears };

    /// <summary>The core's default evaluation rules; their <see cref="EvaluationRules.MaxFxRateLagDays"/> also sets the rate reader's lag.</summary>
    public static readonly EvaluationRules EvaluationRules = new();

    /// <summary>
    /// Scores a company from its fetched facts. The group comes from <paramref name="sicCode"/>; the share count is also
    /// the economic-earnings guards' market count. Figures in another currency than USD are converted at
    /// <paramref name="rates"/>' rate for the scoring date (W-7); without one (no snapshot, or no rate within the lag)
    /// the price- and floor-based checks are N/A with <see cref="ScoreResult.FxMissing"/>. An insurer's
    /// <paramref name="restatedOpenings"/> feed the LDTI flag (Q-35). A failure is the core's (an input that breaks its
    /// contract), for the caller to log and count.
    /// </summary>
    public static CoreResult Score(
        ulong companyId, IReadOnlyCollection<ScoringConceptValue> values, int? sicCode,
        decimal? pricePerShare, DateOnly? priceDate, long? sharesOutstanding, DateOnly scoringDate,
        IFxRateSnapshot? rates, IReadOnlyCollection<RestatedOpeningValue>? restatedOpenings = null) {
        CompanyInputBuild build = ScoringCoreAdapter.BuildCompanyInput(
            companyId, values, FinancialGroupMap.ForSic(sicCode), sharesOutstanding, restatedOpenings);

        InnoAndLogic.Scoring.Rules.Common.Result<CompanyFigures> figures = Aggregator.Aggregate(build.Input, AggregationRules);
        if (figures.IsFailure)
            return CoreResult.Failure(figures.ErrorCode, figures.ErrorMessage);

        FxConversion? reportingToPrice = ReportingToPrice(build.Input.ReportingCurrency, rates);
        var market = new MarketInput(pricePerShare, priceDate, PriceCurrency, sharesOutstanding,
            reportingToPrice, UsdToPrice: null, ReportingCurrencyOverride: null, scoringDate);
        InnoAndLogic.Scoring.Rules.Common.Result<ScoreResult> score = Evaluator.Evaluate(figures.Value!, market, EvaluationRules);
        if (score.IsFailure)
            return CoreResult.Failure(score.ErrorCode, score.ErrorMessage);

        return CoreResult.Success(new CoreScore(build, figures.Value!, score.Value!));
    }

    /// <summary>
    /// The moat's stage 1 (E7): the facts through the adapter with no financial group (the moat reads only the ordinary
    /// figures), then <see cref="Aggregator.Aggregate"/> over <see cref="MoatWindowYears"/> years; a ninth 10-K, when
    /// fetched, is only the oldest year's opening sheet. A failure is the core's, for the caller to log and count.
    /// </summary>
    public static InnoAndLogic.Scoring.Rules.Common.Result<MoatAggregation> AggregateMoat(
        ulong companyId, IReadOnlyCollection<ScoringConceptValue> values, long? sharesOutstanding) {
        CompanyInputBuild build = ScoringCoreAdapter.BuildCompanyInput(
            companyId, values, InnoAndLogic.Scoring.Rules.Common.FinancialGroup.None, sharesOutstanding);
        InnoAndLogic.Scoring.Rules.Common.Result<CompanyFigures> figures = Aggregator.Aggregate(build.Input, MoatAggregationRules);
        if (figures.IsFailure)
            return InnoAndLogic.Scoring.Rules.Common.Result<MoatAggregation>.Failure(figures.ErrorCode, figures.ErrorMessage);
        return InnoAndLogic.Scoring.Rules.Common.Result<MoatAggregation>.Success(new MoatAggregation(build, figures.Value!));
    }

    /// <summary>
    /// The rate from the reporting currency into the price currency (W-7): null when they are the same (no conversion)
    /// and when <paramref name="rates"/> has none within the lag, or there is no snapshot.
    /// </summary>
    public static FxConversion? ReportingToPrice(string reportingCurrency, IFxRateSnapshot? rates) =>
        reportingCurrency == PriceCurrency ? null : rates?.Get(reportingCurrency, PriceCurrency);
}
