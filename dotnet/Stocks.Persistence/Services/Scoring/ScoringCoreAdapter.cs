using System;
using System.Collections.Generic;
using System.Globalization;
using InnoAndLogic.Scoring.Rules.Input;
using InnoAndLogic.Scoring.Rules.Options;
using Stocks.DataModels.Enums;
using Stocks.DataModels.Scoring;
using FinancialGroup = InnoAndLogic.Scoring.Rules.Common.FinancialGroup;

namespace Stocks.Persistence.Services.Scoring;

/// <summary>A company's input for the shared core, with what the adapter did to its currencies, for the caller's log.</summary>
/// <param name="Input">The core's stage-1 input.</param>
/// <param name="DroppedForeignCurrencyFacts">Facts left out because their currency isn't the reporting currency (they count as missing).</param>
public sealed record CompanyInputBuild(CompanyInput Input, int DroppedForeignCurrencyFacts);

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

    // ni_common's tolerances: against EPS × shares, against the cash-flow NI, and against EPS × shares without it
    private const decimal EpsTolerance = 0.15m;
    private const decimal CashFlowNetIncomeTolerance = 0.5m;
    private const decimal EpsToleranceWithoutCashFlowNetIncome = 0.25m;

    // The economic-earnings guards: share counts within [0.5, 2] × the market count; a raise is over 10% of opening
    // equity with under 5% more shares; a takeover is over 5% more shares paid for at under 80% of opening book
    private const decimal MinSheetSharesToMarket = 0.5m;
    private const decimal MaxSheetSharesToMarket = 2m;
    private const decimal RaiseShareOfOpeningEquity = 0.10m;
    private const decimal ShareGrowthLimit = 1.05m;
    private const decimal TakeoverPaidShareOfBook = 0.8m;

    // LLD 6.5's opening sheet, as the core finds it: its default rules' window (330 to 400 days before the year end)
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
    public static CompanyInputBuild BuildCompanyInput(
        ulong companyId, IReadOnlyCollection<ScoringConceptValue> values,
        FinancialGroup group = FinancialGroup.None, long? marketShares = null) {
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
            ? BuildFinancialYears(years, sheets, annualData, marketShares)
            : [];
        IReadOnlyDictionary<string, decimal>? newestAnnual = financial && annualData.Count > 0 ? annualData[0] : null;

        DateOnly? newestReportDate = NewestReportDate(kept);
        BalanceSheet latestSheet = ToBalanceSheet(newestReportDate ?? DateOnly.MinValue, grouped.MostRecentSnapshot);

        var input = new CompanyInput(
            companyId.ToString(CultureInfo.InvariantCulture),
            reportingCurrency,
            group,
            ExcludeAociFromEconomicEarnings: false,
            years,
            sheets,
            latestSheet,
            newestReportDate,
            financialYears,
            LatestAnnualTotalAssets: newestAnnual is null ? null : ValueOrNull(newestAnnual, TotalAssetsConcept),
            LatestAnnualSeparateAccountAssets: newestAnnual is null ? null : ValueOrNull(newestAnnual, SeparateAccountAssetsConcept),
            TangibleEquityIntangibles: null);
        return new CompanyInputBuild(input, dropped);
    }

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
    /// preferred dividends, checked against EPS × shares and the cash-flow net income; null when the checks fail.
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
        // A zero cash-flow net income counts as none (the prototype's truthiness)
        decimal? cashFlowNetIncome = ValueOrNull(yearData, ProfitLossConcept) ?? ValueOrNull(yearData, NetIncomeLossConcept);
        if (cashFlowNetIncome == 0m)
            cashFlowNetIncome = null;

        if (!epsTimesShares.HasValue) {
            if (cashFlowNetIncome.HasValue && !IsWithin(candidate, cashFlowNetIncome.Value, CashFlowNetIncomeTolerance))
                return null;
            return candidate;
        }
        if (IsWithin(candidate, epsTimesShares.Value, EpsTolerance))
            return candidate;
        if (cashFlowNetIncome.HasValue) {
            decimal closer = Math.Abs(epsTimesShares.Value - cashFlowNetIncome.Value) < Math.Abs(candidate - cashFlowNetIncome.Value)
                ? epsTimesShares.Value
                : candidate;
            return IsWithin(closer, cashFlowNetIncome.Value, CashFlowNetIncomeTolerance) ? closer : null;
        }
        return IsWithin(candidate, epsTimesShares.Value, EpsToleranceWithoutCashFlowNetIncome) ? candidate : null;
    }

    /// <summary>Common dividends paid, as a positive: the first of <see cref="CommonDividendsChain"/>, else 0.</summary>
    internal static decimal ResolveCommonDividends(IReadOnlyDictionary<string, decimal> yearData) =>
        Math.Abs(ScoringService.ResolveField(yearData, CommonDividendsChain, 0m)!.Value);

    /// <summary>Gains on businesses sold plus gains on assets sold, each the first of its chain and floored at 0 (a gain is positive in us-gaap).</summary>
    internal static decimal ResolveSaleGains(IReadOnlyDictionary<string, decimal> yearData) =>
        Math.Max(0m, ScoringService.ResolveField(yearData, BusinessSaleGainChain, 0m)!.Value)
        + Math.Max(0m, ScoringService.ResolveField(yearData, AssetSaleGainChain, 0m)!.Value);

    private static List<FinancialYear> BuildFinancialYears(
        List<AnnualYear> years, List<BalanceSheet> sheets, List<IReadOnlyDictionary<string, decimal>> annualData, long? marketShares) {
        var financialYears = new List<FinancialYear>(years.Count);
        for (int i = 0; i < years.Count; i++) {
            IReadOnlyDictionary<string, decimal> yearData = annualData[i];
            decimal commonDividends = ResolveCommonDividends(yearData);
            int opening = OpeningSheetIndex(sheets, i);
            EconomicEarningsGuard guard = opening < 0
                ? EconomicEarningsGuard.NotApplied
                : ResolveEconomicEarningsGuard(sheets[opening], annualData[opening], sheets[i], yearData,
                    years[i].NetCommonIssuance, commonDividends, marketShares);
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

    /// <summary>
    /// LLD 6.5's opening sheet of year <paramref name="index"/>: the newest older sheet at least
    /// <see cref="AggregationRules.OpeningMinDays"/> before it, used only within <see cref="AggregationRules.OpeningMaxDays"/>
    /// and with equity (the core's default rules); -1 when none.
    /// </summary>
    private static int OpeningSheetIndex(List<BalanceSheet> sheets, int index) {
        DateOnly yearEnd = sheets[index].ReportDate;
        for (int j = index + 1; j < sheets.Count; j++) {
            int days = yearEnd.DayNumber - sheets[j].ReportDate.DayNumber;
            if (days < DefaultAggregationRules.OpeningMinDays)
                continue;
            return days <= DefaultAggregationRules.OpeningMaxDays && sheets[j].Equity.HasValue ? j : -1;
        }
        return -1;
    }

    /// <summary>
    /// W-14: the prototype's per-share economic earnings for cash raised without new shares, or null for a takeover
    /// year; only when both sheets' share counts are within [0.5, 2] × the market share count.
    /// </summary>
    private static EconomicEarningsGuard ResolveEconomicEarningsGuard(
        BalanceSheet openingSheet, IReadOnlyDictionary<string, decimal> openingData,
        BalanceSheet closingSheet, IReadOnlyDictionary<string, decimal> closingData,
        decimal netCommonIssuance, decimal commonDividends, long? marketShares) {
        if (!openingSheet.Equity.HasValue || !closingSheet.Equity.HasValue || !marketShares.HasValue || marketShares.Value <= 0)
            return EconomicEarningsGuard.NotApplied;
        decimal? openingShares = ScoringService.ResolveField(openingData, SheetSharesChain, null);
        decimal? closingShares = ScoringService.ResolveField(closingData, SheetSharesChain, null);
        if (!openingShares.HasValue || !closingShares.HasValue || openingShares.Value == 0m || closingShares.Value == 0m)
            return EconomicEarningsGuard.NotApplied;
        decimal market = marketShares.Value;
        if (!IsNearMarketCount(openingShares.Value, market) || !IsNearMarketCount(closingShares.Value, market))
            return EconomicEarningsGuard.NotApplied;

        decimal openingEquity = openingSheet.Equity.Value;
        decimal closingEquity = closingSheet.Equity.Value;
        decimal s0 = openingShares.Value;
        decimal s1 = closingShares.Value;
        if (netCommonIssuance > RaiseShareOfOpeningEquity * openingEquity && s1 < ShareGrowthLimit * s0) {
            // Preferred comes out of each side only when both sheets report it
            bool bothPreferred = openingSheet.PreferredValue.HasValue && openingSheet.PreferredValue.Value != 0m
                && closingSheet.PreferredValue.HasValue && closingSheet.PreferredValue.Value != 0m;
            decimal p0 = bothPreferred ? openingSheet.PreferredValue!.Value : 0m;
            decimal p1 = bothPreferred ? closingSheet.PreferredValue!.Value : 0m;
            decimal perShare = ((closingEquity - p1) / s1 - (openingEquity - p0) / s0) * s1 + commonDividends;
            return new EconomicEarningsGuard(true, perShare);
        }
        if (s1 > ShareGrowthLimit * s0 && netCommonIssuance < TakeoverPaidShareOfBook * (s1 - s0) * (openingEquity / s0))
            return new EconomicEarningsGuard(true, null);
        return EconomicEarningsGuard.NotApplied;
    }

    private static bool IsNearMarketCount(decimal sheetShares, decimal marketShares) =>
        sheetShares >= MinSheetSharesToMarket * marketShares && sheetShares <= MaxSheetSharesToMarket * marketShares;

    private static decimal? EpsTimesShares(IReadOnlyDictionary<string, decimal> yearData, string epsConcept, string sharesConcept) {
        decimal? eps = ValueOrNull(yearData, epsConcept);
        decimal? shares = ValueOrNull(yearData, sharesConcept);
        return eps.HasValue && shares.HasValue && shares.Value != 0m ? eps.Value * shares.Value : null;
    }

    /// <summary>|a − b| ≤ tolerance × max(|a|, |b|); true when both are 0 (the prototype's <c>within</c>).</summary>
    private static bool IsWithin(decimal a, decimal b, decimal tolerance) {
        decimal larger = Math.Max(Math.Abs(a), Math.Abs(b));
        return larger == 0m || Math.Abs(a - b) <= tolerance * larger;
    }

    /// <summary>A W-14 guard's outcome for one year.</summary>
    /// <param name="Applied">True when a guard fired, so <paramref name="Value"/> replaces the core's economic earnings.</param>
    /// <param name="Value">The guard's economic earnings; null = no value for the year (a takeover).</param>
    private sealed record EconomicEarningsGuard(bool Applied, decimal? Value) {
        /// <summary>No guard fired: the core computes the year's economic earnings.</summary>
        public static readonly EconomicEarningsGuard NotApplied = new(false, null);
    }

    private static AnnualYear ToAnnualYear(
        DateOnly yearEnd, IReadOnlyDictionary<string, decimal> yearData, IReadOnlyDictionary<string, TaxonomyBalanceTypes> balanceTypes) {
        decimal? capex = ScoringService.ResolveField(yearData, ScoringService.CapExChain, null);
        decimal stockNet = ScoringService.ResolveStockProceeds(yearData)
            - ScoringService.ResolveField(yearData, ScoringService.StockRepurchaseChain, 0m)!.Value;
        decimal preferredNet = ScoringService.ResolveField(yearData, ScoringService.PreferredProceedsChain, 0m)!.Value
            - ScoringService.ResolveField(yearData, ScoringService.PreferredRepurchaseChain, 0m)!.Value;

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
            NetCommonIssuance: stockNet,
            NetPreferredIssuance: preferredNet,
            DividendsPaid: Math.Abs(ScoringService.ResolveField(yearData, ScoringService.DividendsChain, 0m)!.Value));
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
