using System;
using System.Collections.Generic;
using System.Globalization;
using InnoAndLogic.Scoring.Rules.Input;
using Stocks.DataModels.Enums;
using Stocks.DataModels.Scoring;
using FinancialGroup = InnoAndLogic.Scoring.Rules.Common.FinancialGroup;

namespace Stocks.Persistence.Services.Scoring;

/// <summary>A company's input for the shared core, with what the adapter did to its currencies, for the caller's log.</summary>
/// <param name="Input">The core's stage-1 input.</param>
/// <param name="DroppedForeignCurrencyFacts">Facts left out because their currency isn't the reporting currency (they count as missing).</param>
public sealed record CompanyInputBuild(CompanyInput Input, int DroppedForeignCurrencyFacts);

/// <summary>
/// EDGAR's scoring facts → the shared core's <see cref="CompanyInput"/> (Shared Scoring LLD 4, 14.2 E4). The field
/// rules are today's <see cref="ScoringService"/> resolvers; the core then applies the shared rules (window, capex,
/// OE, NCF, ROE). Ordinary fields only: the financial group and its inputs come with E5a and E5b.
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

    internal const string PreferredValueConcept = "PreferredStockValue";
    internal const string AociConcept = "AccumulatedOtherComprehensiveIncomeLossNetOfTax";

    /// <summary>The currency used when no fact has one.</summary>
    internal const string DefaultCurrency = "USD";

    private const string PerShareSuffix = "/shares";

    /// <summary>The concepts whose currencies choose the reporting currency: equity (and what derives it), net income and OCF.</summary>
    private static readonly HashSet<string> CurrencyEvidenceConcepts = BuildCurrencyEvidenceConcepts();

    /// <summary>
    /// Builds the core's input from one company's fetched facts (any order; 10-K and 10-Q). Facts in a currency other
    /// than the reporting currency are dropped first. Every 10-K date left is a year and an annual balance sheet,
    /// newest first; the newest report (10-K or 10-Q), gaps filled from the latest 10-K, is the latest balance sheet.
    /// </summary>
    public static CompanyInputBuild BuildCompanyInput(ulong companyId, IReadOnlyCollection<ScoringConceptValue> values) {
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
        foreach (DateOnly date in annualDates) {
            IReadOnlyDictionary<string, decimal> yearData = grouped.AnnualByYear[yearKeys[date]];
            years.Add(ToAnnualYear(date, yearData, grouped.BalanceTypes));
            sheets.Add(ToBalanceSheet(date, yearData));
        }

        DateOnly? newestReportDate = NewestReportDate(kept);
        BalanceSheet latestSheet = ToBalanceSheet(newestReportDate ?? DateOnly.MinValue, grouped.MostRecentSnapshot);

        var input = new CompanyInput(
            companyId.ToString(CultureInfo.InvariantCulture),
            reportingCurrency,
            FinancialGroup.None,
            ExcludeAociFromEconomicEarnings: false,
            years,
            sheets,
            latestSheet,
            newestReportDate,
            FinancialYears: [],
            LatestAnnualTotalAssets: null,
            LatestAnnualSeparateAccountAssets: null,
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
