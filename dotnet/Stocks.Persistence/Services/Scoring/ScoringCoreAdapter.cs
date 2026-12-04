using System;
using System.Collections.Generic;
using System.Globalization;
using InnoAndLogic.Scoring.Rules.Adapters;
using InnoAndLogic.Scoring.Rules.Input;
using InnoAndLogic.Scoring.Rules.Options;
using Stocks.DataModels.Enums;
using Stocks.DataModels.Scoring;
using FinancialGroup = InnoAndLogic.Scoring.Rules.Common.FinancialGroup;

namespace Stocks.Persistence.Services.Scoring;

/// <summary>A company's input for the shared core, with what the adapter did to its currencies, for the caller's log.</summary>
/// <param name="Input">The core's stage-1 input.</param>
/// <param name="DroppedForeignCurrencyFacts">Facts left out because their currency isn't the reporting currency (they count as missing).</param>
/// <param name="RestatedOpeningYears">
/// The year ends whose economic earnings the LDTI flag made unusable (Q-35): an insurer's 10-K restated its opening
/// equity less AOCI by more than 2%. Empty for every other company.
/// </param>
public sealed record CompanyInputBuild(CompanyInput Input, int DroppedForeignCurrencyFacts, IReadOnlyList<DateOnly> RestatedOpeningYears);

/// <summary>
/// EDGAR's scoring facts → the shared core's <see cref="CompanyInput"/> (Shared Scoring LLD 4, 14.2 E4, E5a). The
/// field rules are today's <see cref="ScoringService"/> resolvers; the core then applies the shared rules (window, capex,
/// OE, NCF, ROE, the financial scorecard). For a financial group the adapter adds the per-year inputs and the guards of
/// the decided V5 prototype (<c>snapshots/m15/proto/v5q26r3.py</c>).
/// </summary>
public static class ScoringCoreAdapter {
    /// <summary>Reported operating cash flow: the total, else continuing operations (V1, V1b).</summary>
    internal static readonly string[] OperatingCashFlowChain = [
        "NetCashProvidedByUsedInOperatingActivities",
        "NetCashProvidedByUsedInOperatingActivitiesContinuingOperations",
    ];

    /// <summary>PP&amp;E sales: the first non-zero of these (the prototype's <c>ProtoSale</c>, <i>EDGAR review</i> 2.9).</summary>
    internal static readonly string[] PpeSalesChain = [
        "ProceedsFromSaleOfPropertyPlantAndEquipment",
        "ProceedsFromSaleOfProductiveAssets",
        "ProceedsFromSaleOfOtherPropertyPlantAndEquipment",
    ];

    /// <summary>Common dividends for the financial scorecard: the first of these, in the prototype's order (not <see cref="ScoringService.DividendsChain"/>'s).</summary>
    internal static readonly string[] CommonDividendsChain = [
        "PaymentsOfDividendsCommonStock", "DividendsCommonStockCash", "PaymentsOfDividends", "Dividends",
    ];

    /// <summary>Gains on businesses sold: the first of these.</summary>
    internal static readonly string[] BusinessSaleGainChain = [
        "GainLossOnSaleOfBusiness", "DisposalGroupNotDiscontinuedOperationGainLossOnDisposal",
    ];

    /// <summary>
    /// Cash received for businesses sold (Q-32): the first non-zero of these, floored at 0. Sales of interests in
    /// consolidated subsidiaries are left out: they recur as routine at some filers (Aaron 2026-11-29).
    /// </summary>
    internal static readonly string[] BusinessSaleProceedsChain = [
        "ProceedsFromDivestitureOfBusinessesNetOfCashDivested",
        "ProceedsFromDivestitureOfBusinesses",
        "ProceedsFromDivestitureOfBusinessesAndInterestsInAffiliates",
    ];

    /// <summary>Gains on PP&amp;E and other assets sold: the first of these.</summary>
    internal static readonly string[] AssetSaleGainChain = [
        "GainLossOnSaleOfPropertyPlantEquipment", "GainLossOnDispositionOfAssets1", "GainLossOnDispositionOfAssets",
    ];

    /// <summary>A balance sheet's share count for the economic-earnings guards.</summary>
    internal static readonly string[] SheetSharesChain = [
        "CommonStockSharesOutstanding", "WeightedAverageNumberOfSharesOutstandingBasic",
    ];

    internal const string NetIncomeToCommonConcept = "NetIncomeLossAvailableToCommonStockholdersBasic";
    internal const string PreferredDividendsConcept = "PreferredStockDividendsIncomeStatementImpact";
    internal const string DilutedEpsConcept = "EarningsPerShareDiluted";
    internal const string DilutedSharesConcept = "WeightedAverageNumberOfDilutedSharesOutstanding";
    internal const string BasicEpsConcept = "EarningsPerShareBasic";
    internal const string BasicSharesConcept = "WeightedAverageNumberOfSharesOutstandingBasic";
    internal const string ProfitLossConcept = "ProfitLoss";
    internal const string NetIncomeLossConcept = "NetIncomeLoss";
    internal const string TotalAssetsConcept = "Assets";
    internal const string SeparateAccountAssetsConcept = "SeparateAccountAssets";
    internal const string PreferredValueConcept = "PreferredStockValue";
    internal const string AociConcept = "AccumulatedOtherComprehensiveIncomeLossNetOfTax";

    /// <summary>The currency used when no fact has one.</summary>
    internal const string DefaultCurrency = "USD";

    private const string PerShareSuffix = "/shares";

    // The rules whose opening-sheet window (330 to 400 days before the year end) the guards' opening sheet uses: the
    // core's defaults, as given to Aggregate
    private static readonly AggregationRules DefaultAggregationRules = new();

    /// <summary>The concepts whose currencies choose the reporting currency: equity (and what derives it), net income and OCF.</summary>
    private static readonly HashSet<string> CurrencyEvidenceConcepts = BuildCurrencyEvidenceConcepts();

    /// <summary>
    /// Builds the core's input from one company's fetched facts (any order; 10-K and 10-Q). Facts in a currency other
    /// than the reporting currency are dropped first. Every 10-K date left is a year and an annual balance sheet,
    /// newest first; the newest report (10-K or 10-Q), gaps filled from the latest 10-K, is the latest balance sheet.
    /// </summary>
    /// <param name="companyId">The company, as the input's key.</param>
    /// <param name="values">Its fetched facts.</param>
    /// <param name="group">The financial group (E5b's SIC map); <see cref="FinancialGroup.None"/> = the ordinary scorecard, with no financial inputs.</param>
    /// <param name="marketShares">The scoring share count, which the economic-earnings guards compare the sheets' counts with; null or ≤ 0 = the guards don't apply.</param>
    /// <param name="restatedOpenings">
    /// Its opening balance-sheet facts as later 10-Ks restate them, for the LDTI flag (Q-35, insurers only); null or
    /// empty = no year is flagged.
    /// </param>
    public static CompanyInputBuild BuildCompanyInput(
        ulong companyId, IReadOnlyCollection<ScoringConceptValue> values,
        FinancialGroup group = FinancialGroup.None, long? marketShares = null,
        IReadOnlyCollection<RestatedOpeningValue>? restatedOpenings = null) {
        string reportingCurrency = ResolveReportingCurrency(values);
        var kept = new List<ScoringConceptValue>(values.Count);
        int dropped = 0;
        foreach (ScoringConceptValue value in values) {
            string? currency = CurrencyOfUnit(value.Unit);
            if (currency is not null && currency != reportingCurrency)
                dropped++;
            else
                kept.Add(value);
        }

        ScoringService.GroupedScoringData grouped = ScoringService.GroupAndPartitionData(kept);
        Dictionary<DateOnly, int> yearKeys = ScoringService.BuildAnnualYearKeys(kept);
        var annualDates = new List<DateOnly>(yearKeys.Keys);
        annualDates.Sort((a, b) => b.CompareTo(a));

        var years = new List<AnnualYear>(annualDates.Count);
        var sheets = new List<BalanceSheet>(annualDates.Count);
        var annualData = new List<IReadOnlyDictionary<string, decimal>>(annualDates.Count);
        foreach (DateOnly date in annualDates) {
            IReadOnlyDictionary<string, decimal> yearData = grouped.AnnualByYear[yearKeys[date]];
            annualData.Add(yearData);
            years.Add(ToAnnualYear(date, yearData, grouped.BalanceTypes));
            sheets.Add(ToBalanceSheet(date, yearData));
        }

        bool financial = group != FinancialGroup.None;
        IReadOnlyList<FinancialYear> financialYears = financial
            ? BuildFinancialYears(years, sheets, annualData, marketShares, FinancialGroupMap.ExcludesAoci(group))
            : [];
        var restatedOpeningYears = new List<DateOnly>();
        if (group == FinancialGroup.Insurer && restatedOpenings is not null && restatedOpenings.Count > 0) {
            financialYears = FlagRestatedOpenings(financialYears, sheets, annualData,
                RestatedOpeningsByTenK(restatedOpenings, reportingCurrency), restatedOpeningYears);
        }
        IReadOnlyDictionary<string, decimal>? newestAnnual = financial && annualData.Count > 0 ? annualData[0] : null;

        DateOnly? newestReportDate = NewestReportDate(kept);
        BalanceSheet latestSheet = ToBalanceSheet(newestReportDate ?? DateOnly.MinValue, grouped.MostRecentSnapshot);

        var input = new CompanyInput(
            companyId.ToString(CultureInfo.InvariantCulture),
            reportingCurrency,
            group,
            FinancialGroupMap.ExcludesAoci(group),
            years,
            sheets,
            latestSheet,
            newestReportDate,
            financialYears,
            LatestAnnualTotalAssets: newestAnnual is null ? null : ValueOrNull(newestAnnual, TotalAssetsConcept),
            LatestAnnualSeparateAccountAssets: newestAnnual is null ? null : ValueOrNull(newestAnnual, SeparateAccountAssetsConcept),
            TangibleEquityIntangibles: null);
        return new CompanyInputBuild(input, dropped, restatedOpeningYears);
    }

    /// <summary>
    /// The LDTI flag (Q-35): an insurer year's economic earnings are unusable when its own 10-K restated the opening
    /// equity less AOCI by more than this share of the opening as first reported. A reset such as LDTI (2023, or 2025
    /// for smaller filers) otherwise lands in the year's change in equity.
    /// </summary>
    internal const decimal OpeningRestatementThreshold = 0.02m;

    /// <summary>
    /// Each financial year, with <c>EconomicEarningsUsable</c> false where its own 10-K restated its opening sheet
    /// beyond <see cref="OpeningRestatementThreshold"/>; the flagged year ends are added to <paramref name="flaggedYears"/>.
    /// </summary>
    private static IReadOnlyList<FinancialYear> FlagRestatedOpenings(
        IReadOnlyList<FinancialYear> financialYears, List<BalanceSheet> sheets,
        List<IReadOnlyDictionary<string, decimal>> annualData,
        Dictionary<DateOnly, RestatedOpening> restatedByTenK, List<DateOnly> flaggedYears) {
        var result = new List<FinancialYear>(financialYears.Count);
        foreach (FinancialYear year in financialYears) {
            int opening = OpeningSheets.FindIndex(year.YearEnd, sheets, DefaultAggregationRules);
            bool restated = opening >= 0
                && restatedByTenK.TryGetValue(year.YearEnd, out RestatedOpening? restatedOpening)
                && restatedOpening.OpeningDate == sheets[opening].ReportDate
                && IsOpeningRestated(annualData[opening], restatedOpening.Facts);
            if (restated) {
                result.Add(year with { EconomicEarningsUsable = false });
                flaggedYears.Add(year.YearEnd);
            } else {
                result.Add(year);
            }
        }
        return result;
    }

    /// <summary>
    /// Whether the opening's equity less AOCI moved by more than <see cref="OpeningRestatementThreshold"/> between the
    /// opening 10-K and the later one. A fact the later 10-K doesn't repeat (often the AOCI or a redeemable minority
    /// interest) is taken to keep its original value; no AOCI at all counts as 0. False without equity or when the
    /// original is 0.
    /// </summary>
    private static bool IsOpeningRestated(IReadOnlyDictionary<string, decimal> original, IReadOnlyDictionary<string, decimal> restatedFacts) {
        var restated = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (string concept in SharedScoringInputs.RestatedOpeningConceptNames) {
            if (restatedFacts.TryGetValue(concept, out decimal value) || original.TryGetValue(concept, out value))
                restated[concept] = value;
        }
        if (ScoringService.ResolveEquity(original) is not decimal originalEquity
            || ScoringService.ResolveEquity(restated) is not decimal restatedEquity)
            return false;
        decimal originalLessAoci = originalEquity - (ValueOrNull(original, AociConcept) ?? 0m);
        decimal restatedLessAoci = restatedEquity - (ValueOrNull(restated, AociConcept) ?? 0m);
        if (originalLessAoci == 0m)
            return false;
        return Math.Abs(restatedLessAoci - originalLessAoci) > OpeningRestatementThreshold * Math.Abs(originalLessAoci);
    }

    /// <summary>A company's restated facts per 10-K date, leaving out facts in a currency other than the reporting currency.</summary>
    private static Dictionary<DateOnly, RestatedOpening> RestatedOpeningsByTenK(
        IReadOnlyCollection<RestatedOpeningValue> values, string reportingCurrency) {
        var byTenK = new Dictionary<DateOnly, RestatedOpening>();
        foreach (RestatedOpeningValue value in values) {
            string? currency = CurrencyOfUnit(value.Unit);
            if (currency is not null && currency != reportingCurrency)
                continue;
            if (!byTenK.TryGetValue(value.ReportDate, out RestatedOpening? opening)) {
                opening = new RestatedOpening(value.OpeningDate, new Dictionary<string, decimal>(StringComparer.Ordinal));
                byTenK[value.ReportDate] = opening;
            }
            opening.Facts[value.ConceptName] = value.Value;
        }
        return byTenK;
    }

    /// <summary>One 10-K's restated opening.</summary>
    /// <param name="OpeningDate">The opening's date (the prior 10-K's report date).</param>
    /// <param name="Facts">The restated balance-sheet facts by concept.</param>
    private sealed record RestatedOpening(DateOnly OpeningDate, Dictionary<string, decimal> Facts);

    /// <summary>
    /// The currency of a stored unit: the unit itself when it is three lower-case letters (<c>usd</c>), or the part
    /// before <c>/shares</c> (<c>cad/shares</c>), upper-cased; null for share counts, ratios and other units.
    /// </summary>
    internal static string? CurrencyOfUnit(string unit) {
        string code = unit.EndsWith(PerShareSuffix, StringComparison.Ordinal) ? unit[..^PerShareSuffix.Length] : unit;
        if (code.Length != 3)
            return null;
        foreach (char letter in code) {
            if (letter < 'a' || letter > 'z')
                return null;
        }
        return code.ToUpperInvariant();
    }

    /// <summary>
    /// The majority currency of the equity, net income and OCF facts, counted per fact (<i>EDGAR review</i> 2.1); without
    /// those, of every fact with a currency; without any, <see cref="DefaultCurrency"/>. A tie goes to USD, else to the
    /// alphabetically first code.
    /// </summary>
    internal static string ResolveReportingCurrency(IReadOnlyCollection<ScoringConceptValue> values) {
        var evidence = new Dictionary<string, int>(StringComparer.Ordinal);
        var all = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (ScoringConceptValue value in values) {
            string? currency = CurrencyOfUnit(value.Unit);
            if (currency is null)
                continue;
            Increment(all, currency);
            if (CurrencyEvidenceConcepts.Contains(value.ConceptName))
                Increment(evidence, currency);
        }
        return MajorityCurrency(evidence.Count > 0 ? evidence : all) ?? DefaultCurrency;
    }

    /// <summary>
    /// Net income to common, reconciled as the prototype's <c>ni_common</c> (FI-1): the tag, else net income less
    /// preferred dividends, checked against EPS × shares and the cash-flow net income by the core's
    /// <see cref="NetIncomeToCommon.Reconcile"/>; null when the checks fail.
    /// </summary>
    internal static decimal? ReconcileNetIncomeToCommon(IReadOnlyDictionary<string, decimal> yearData) {
        decimal? reported = ValueOrNull(yearData, NetIncomeToCommonConcept);
        decimal candidate;
        if (reported.HasValue) {
            candidate = reported.Value;
        } else {
            decimal? netIncome = ScoringService.ResolveField(yearData, ScoringService.NetIncomeChain, null);
            if (!netIncome.HasValue)
                return null;
            candidate = netIncome.Value - (ValueOrNull(yearData, PreferredDividendsConcept) ?? 0m);
        }

        decimal? epsTimesShares = EpsTimesShares(yearData, DilutedEpsConcept, DilutedSharesConcept)
            ?? EpsTimesShares(yearData, BasicEpsConcept, BasicSharesConcept);
        decimal? cashFlowNetIncome = ValueOrNull(yearData, ProfitLossConcept) ?? ValueOrNull(yearData, NetIncomeLossConcept);
        return NetIncomeToCommon.Reconcile(candidate, epsTimesShares, cashFlowNetIncome);
    }

    /// <summary>Common dividends paid, as a positive: the first of <see cref="CommonDividendsChain"/>, else 0.</summary>
    internal static decimal ResolveCommonDividends(IReadOnlyDictionary<string, decimal> yearData) =>
        Math.Abs(ScoringService.ResolveField(yearData, CommonDividendsChain, 0m)!.Value);

    /// <summary>Gains on businesses sold plus gains on assets sold, each the first of its chain and floored at 0 (a gain is positive in us-gaap).</summary>
    internal static decimal ResolveSaleGains(IReadOnlyDictionary<string, decimal> yearData) =>
        Math.Max(0m, ScoringService.ResolveField(yearData, BusinessSaleGainChain, 0m)!.Value)
        + Math.Max(0m, ScoringService.ResolveField(yearData, AssetSaleGainChain, 0m)!.Value);

    private static List<FinancialYear> BuildFinancialYears(
        List<AnnualYear> years, List<BalanceSheet> sheets, List<IReadOnlyDictionary<string, decimal>> annualData,
        long? marketShares, bool excludeAoci) {
        var financialYears = new List<FinancialYear>(years.Count);
        for (int i = 0; i < years.Count; i++) {
            IReadOnlyDictionary<string, decimal> yearData = annualData[i];
            decimal commonDividends = ResolveCommonDividends(yearData);
            int opening = OpeningSheets.FindIndex(years[i].YearEnd, sheets, DefaultAggregationRules);
            EconomicEarningsGuardResult guard = opening < 0
                ? EconomicEarningsGuardResult.NotApplied
                : EconomicEarningsGuards.Evaluate(new EconomicEarningsGuardInput(
                    sheets[opening],
                    sheets[i],
                    ScoringService.ResolveField(annualData[opening], SheetSharesChain, null),
                    ScoringService.ResolveField(yearData, SheetSharesChain, null),
                    marketShares,
                    years[i].NetCommonIssuance,
                    commonDividends,
                    excludeAoci));
            financialYears.Add(new FinancialYear(
                years[i].YearEnd,
                ReconcileNetIncomeToCommon(yearData),
                commonDividends,
                ResolveSaleGains(yearData),
                EconomicEarningsUsable: true,
                guard.Applied,
                guard.Value));
        }
        return financialYears;
    }

    private static decimal? EpsTimesShares(IReadOnlyDictionary<string, decimal> yearData, string epsConcept, string sharesConcept) {
        decimal? eps = ValueOrNull(yearData, epsConcept);
        decimal? shares = ValueOrNull(yearData, sharesConcept);
        return eps.HasValue && shares.HasValue && shares.Value != 0m ? eps.Value * shares.Value : null;
    }

    private static AnnualYear ToAnnualYear(
        DateOnly yearEnd, IReadOnlyDictionary<string, decimal> yearData, IReadOnlyDictionary<string, TaxonomyBalanceTypes> balanceTypes) {
        decimal? capex = ScoringService.ResolveField(yearData, ScoringService.CapExChain, null);

        return new AnnualYear(
            yearEnd,
            ValidForNetCashFlow: true,
            ValidForOwnerEarnings: true,
            NetIncome: ScoringService.ResolveField(yearData, ScoringService.NetIncomeChain, null),
            ReportedOperatingCashFlow: ScoringService.ResolveField(yearData, OperatingCashFlowChain, null),
            DepreciationAndAmortization: ScoringService.ResolveTotalDa(yearData),
            Depletion: 0m,
            DeferredTax: ScoringService.ResolveDeferredTax(yearData),
            OtherNonCash: ScoringService.ResolveOtherNonCash(yearData),
            WorkingCapitalChange: ScoringService.ResolveWorkingCapitalChange(yearData, balanceTypes),
            CapexPurchases: capex.HasValue ? Math.Abs(capex.Value) : null,
            CapexIsNetOfSales: false,
            PpeSales: Math.Abs(FirstNonZero(yearData, PpeSalesChain)),
            ChangeInCash: ScoringService.ResolveField(yearData, ScoringService.CashChangeChain, null),
            NetDebtIssuance: ScoringService.ResolveNetDebtIssuance(yearData),
            NetCommonIssuance: ScoringService.ResolveNetStockIssuance(yearData),
            NetPreferredIssuance: ScoringService.ResolveNetPreferredIssuance(yearData),
            DividendsPaid: Math.Abs(ScoringService.ResolveField(yearData, ScoringService.DividendsChain, 0m)!.Value)) {
            BusinessSaleProceeds = Math.Max(0m, FirstNonZero(yearData, BusinessSaleProceedsChain)),
        };
    }

    private static BalanceSheet ToBalanceSheet(DateOnly reportDate, IReadOnlyDictionary<string, decimal> sheetData) =>
        new(
            reportDate,
            Equity: ScoringService.ResolveEquity(sheetData),
            Goodwill: ScoringService.ResolveField(sheetData, ScoringService.GoodwillChain, 0m)!.Value,
            Intangibles: ScoringService.ResolveField(sheetData, ScoringService.IntangiblesChain, 0m)!.Value,
            LongTermDebt: ScoringService.ResolveTotalDebt(sheetData),
            CurrentDebt: 0m,
            RetainedEarnings: ScoringService.ResolveField(sheetData, ScoringService.RetainedEarningsChain, null),
            RetainedEarningsEstimated: false,
            PreferredValue: ValueOrNull(sheetData, PreferredValueConcept),
            Aoci: ValueOrNull(sheetData, AociConcept));

    private static decimal FirstNonZero(IReadOnlyDictionary<string, decimal> yearData, string[] chain) {
        foreach (string concept in chain) {
            if (yearData.TryGetValue(concept, out decimal value) && value != 0m)
                return value;
        }
        return 0m;
    }

    private static decimal? ValueOrNull(IReadOnlyDictionary<string, decimal> data, string concept) =>
        data.TryGetValue(concept, out decimal value) ? value : null;

    /// <summary>The newest report date of the kept facts (the fetch returns only 10-K and 10-Q facts); the latest sheet's date too.</summary>
    private static DateOnly? NewestReportDate(List<ScoringConceptValue> values) {
        DateOnly? newest = null;
        foreach (ScoringConceptValue value in values) {
            if (!newest.HasValue || value.ReportDate > newest.Value)
                newest = value.ReportDate;
        }
        return newest;
    }

    private static void Increment(Dictionary<string, int> counts, string currency) =>
        counts[currency] = counts.TryGetValue(currency, out int count) ? count + 1 : 1;

    private static string? MajorityCurrency(Dictionary<string, int> counts) {
        string? best = null;
        int bestCount = 0;
        foreach ((string currency, int count) in counts) {
            if (best is null || count > bestCount || (count == bestCount && IsPreferredOnTie(currency, best))) {
                best = currency;
                bestCount = count;
            }
        }
        return best;
    }

    private static bool IsPreferredOnTie(string candidate, string current) {
        if (current == DefaultCurrency)
            return false;
        if (candidate == DefaultCurrency)
            return true;
        return string.CompareOrdinal(candidate, current) < 0;
    }

    private static HashSet<string> BuildCurrencyEvidenceConcepts() {
        var concepts = new HashSet<string>(StringComparer.Ordinal);
        foreach (string concept in ScoringService.EquityGroupConcepts)
            concepts.Add(concept);
        foreach (string concept in ScoringService.NetIncomeChain)
            concepts.Add(concept);
        foreach (string concept in OperatingCashFlowChain)
            concepts.Add(concept);
        return concepts;
    }
}
