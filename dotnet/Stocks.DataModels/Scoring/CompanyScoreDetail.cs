using System.Collections.Generic;
using FinancialFigures = InnoAndLogic.Scoring.Rules.Aggregation.FinancialFigures;

namespace Stocks.DataModels.Scoring;

/// <summary>
/// A company's value score summary together with the individual check results that produced it.
/// Used by the read-only score snapshot command.
/// </summary>
/// <param name="Summary">The stored row.</param>
/// <param name="Checks">The 16 checks, with the core's names.</param>
/// <param name="Financial">The core's financial scorecard figures in the display currency (the snapshot's V5 columns); null on the ordinary scorecard.</param>
public record CompanyScoreDetail(
    CompanyScoreSummary Summary,
    IReadOnlyList<ScoringCheck> Checks,
    FinancialFigures? Financial = null);
