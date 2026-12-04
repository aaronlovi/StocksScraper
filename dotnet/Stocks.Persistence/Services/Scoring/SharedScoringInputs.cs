using Stocks.DataModels.Scoring;

namespace Stocks.Persistence.Services.Scoring;

/// <summary>
/// What EDGAR fetches for the shared scoring core (stocks-scoring-core; Shared Scoring LLD 14.2, E3a): today's scoring
/// concepts plus the core's new inputs, over up to six 10-K dates. Today's <see cref="ScoringService"/> keeps its own
/// list and limit until the switch (E6a), since adding concepts changes which 10-K dates qualify.
/// </summary>
public static class SharedScoringInputs {
    /// <summary>
    /// The newest 10-K dates fetched per company: the core's five-year window plus one older sheet for the oldest
    /// year's opening equity (W-1; LLD 6.1, 6.5).
    /// </summary>
    public const int AnnualReportLimit = 6;

    /// <summary>
    /// The newest 10-K dates the moat fetches per company: its eight-year window (<see cref="ScoringCoreRunner.MoatWindowYears"/>)
    /// plus one older sheet for the oldest year's opening equity (Shared Scoring LLD 14.2, E7).
    /// </summary>
    public const int MoatAnnualReportLimit = 9;

    /// <summary>The concepts the core reads that today's scoring doesn't fetch.</summary>
    internal static readonly string[] NewConceptNames = [
        // Reported operating cash flow (V1): the total, else continuing operations (V1b)
        "NetCashProvidedByUsedInOperatingActivities",
        "NetCashProvidedByUsedInOperatingActivitiesContinuingOperations",
        // PP&E sales, the first non-zero of the three (the prototype's ProtoSale)
        "ProceedsFromSaleOfPropertyPlantAndEquipment",
        "ProceedsFromSaleOfProductiveAssets",
        "ProceedsFromSaleOfOtherPropertyPlantAndEquipment",
        // V5 financial scorecard (v5q26r3.py): NI to common and its checks
        "NetIncomeLossAvailableToCommonStockholdersBasic",
        "PreferredStockDividendsIncomeStatementImpact",
        "EarningsPerShareDiluted",
        "EarningsPerShareBasic",
        "WeightedAverageNumberOfDilutedSharesOutstanding",
        // V5: preferred value and separate-account assets (FI-5, FI-6)
        "PreferredStockValue",
        "SeparateAccountAssets",
        // V5: gains on businesses and assets sold
        "GainLossOnSaleOfBusiness",
        "DisposalGroupNotDiscontinuedOperationGainLossOnDisposal",
        "GainLossOnSaleOfPropertyPlantEquipment",
        "GainLossOnDispositionOfAssets1",
        "GainLossOnDispositionOfAssets",
        // Accumulated OCI, excluded from economic earnings for some financial groups (Q-16)
        "AccumulatedOtherComprehensiveIncomeLossNetOfTax",
        // Business-sale proceeds, left out of net cash flow (Q-32, core v1.3.0)
        "ProceedsFromDivestitureOfBusinessesNetOfCashDivested",
        "ProceedsFromDivestitureOfBusinesses",
        "ProceedsFromDivestitureOfBusinessesAndInterestsInAffiliates",
    ];

    /// <summary>
    /// Every concept the core path fetches: today's <see cref="ScoringService.AllConceptNames"/>, then
    /// <see cref="NewConceptNames"/> (the two don't overlap; a test checks it).
    /// </summary>
    public static readonly string[] ConceptNames = ScoringService.Concat(ScoringService.AllConceptNames, NewConceptNames);

    /// <summary>The concepts the LDTI flag reads at each restated opening (Q-35): those that derive equity, and AOCI.</summary>
    public static readonly string[] RestatedOpeningConceptNames =
        ScoringService.Concat(ScoringService.EquityGroupConcepts, [ScoringCoreAdapter.AociConcept]);

    /// <summary>
    /// The restated-openings fetch for the LDTI flag (Q-35): the insurers, the scoring fetch's 10-K dates and limit, and
    /// the core's opening window.
    /// </summary>
    public static readonly RestatedOpeningsRequest RestatedOpenings = new(
        FinancialGroupMap.InsurerSics, ConceptNames, RestatedOpeningConceptNames, AnnualReportLimit,
        ScoringCoreRunner.AggregationRules.OpeningMinDays, ScoringCoreRunner.AggregationRules.OpeningMaxDays);
}
