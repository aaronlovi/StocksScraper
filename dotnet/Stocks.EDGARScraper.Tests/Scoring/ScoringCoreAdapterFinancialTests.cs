using System;
using System.Collections.Generic;
using InnoAndLogic.Scoring.Rules.Aggregation;
using InnoAndLogic.Scoring.Rules.Common;
using InnoAndLogic.Scoring.Rules.Input;
using InnoAndLogic.Scoring.Rules.Options;
using Stocks.DataModels.Enums;
using Stocks.DataModels.Scoring;
using Stocks.Persistence.Services.Scoring;

namespace Stocks.EDGARScraper.Tests.Scoring;

/// <summary>The financial scorecard's inputs and guards, ported from <c>v5q26r3.py</c> (Shared Scoring LLD 14.2, E5a).</summary>
public class ScoringCoreAdapterFinancialTests {
    private const ulong CompanyId = 7;
    private static readonly DateOnly Fy2024 = new(2024, 12, 31);
    private static readonly DateOnly Fy2023 = new(2023, 12, 31);

    private static ScoringConceptValue TenK(string concept, decimal value, DateOnly date, string unit = "usd") =>
        new(concept, value, date, 1, (int)FilingType.TenK, unit);

    private static Dictionary<string, decimal> Year(params (string Concept, decimal Value)[] facts) {
        var data = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach ((string concept, decimal value) in facts)
            data[concept] = value;
        return data;
    }

    #region Net income to common (FI-1, ni_common)

    [Fact]
    public void NetIncomeToCommon_WhenTheTagIsWithin15PercentOfEpsTimesShares_IsTheTag() {
        Assert.Equal(100m, ScoringCoreAdapter.ReconcileNetIncomeToCommon(Year(
            ("NetIncomeLossAvailableToCommonStockholdersBasic", 100m),
            ("EarningsPerShareDiluted", 1.1m), ("WeightedAverageNumberOfDilutedSharesOutstanding", 100m))));
    }

    [Fact]
    public void NetIncomeToCommon_WhenNoTag_IsNetIncomeLessPreferredDividends() {
        Assert.Equal(90m, ScoringCoreAdapter.ReconcileNetIncomeToCommon(Year(
            ("NetIncomeLoss", 100m), ("PreferredStockDividendsIncomeStatementImpact", 10m))));
        Assert.Equal(100m, ScoringCoreAdapter.ReconcileNetIncomeToCommon(Year(("NetIncomeLoss", 100m))));
    }

    [Fact]
    public void NetIncomeToCommon_WhenNeitherTagNorNetIncome_IsNull() {
        Assert.Null(ScoringCoreAdapter.ReconcileNetIncomeToCommon(Year(("EarningsPerShareDiluted", 1m))));
    }

    [Fact]
    public void NetIncomeToCommon_WhenEpsTimesSharesIsCloserToCashFlowNi_IsEpsTimesShares() {
        // base 200 is off EPS × shares (100) by more than 15%; cash-flow NI 105 is nearer to 100, within 50%
        Assert.Equal(100m, ScoringCoreAdapter.ReconcileNetIncomeToCommon(Year(
            ("NetIncomeLossAvailableToCommonStockholdersBasic", 200m),
            ("EarningsPerShareBasic", 1m), ("WeightedAverageNumberOfSharesOutstandingBasic", 100m),
            ("ProfitLoss", 105m))));
    }

    [Fact]
    public void NetIncomeToCommon_WhenTheTagIsCloserToCashFlowNi_IsTheTag() {
        Assert.Equal(200m, ScoringCoreAdapter.ReconcileNetIncomeToCommon(Year(
            ("NetIncomeLossAvailableToCommonStockholdersBasic", 200m),
            ("EarningsPerShareDiluted", 1m), ("WeightedAverageNumberOfDilutedSharesOutstanding", 100m),
            ("NetIncomeLoss", 190m))));
    }

    [Fact]
    public void NetIncomeToCommon_WhenNeitherIsWithin50PercentOfCashFlowNi_IsNull() {
        Assert.Null(ScoringCoreAdapter.ReconcileNetIncomeToCommon(Year(
            ("NetIncomeLossAvailableToCommonStockholdersBasic", 200m),
            ("EarningsPerShareDiluted", 1m), ("WeightedAverageNumberOfDilutedSharesOutstanding", 100m),
            ("ProfitLoss", 500m))));
    }

    [Theory]
    [InlineData(124, true)]
    [InlineData(140, false)]
    public void NetIncomeToCommon_WhenNoCashFlowNi_KeepsTheTagWithin25PercentOfEpsTimesShares(int tag, bool kept) {
        decimal? result = ScoringCoreAdapter.ReconcileNetIncomeToCommon(Year(
            ("NetIncomeLossAvailableToCommonStockholdersBasic", tag),
            ("EarningsPerShareDiluted", 1m), ("WeightedAverageNumberOfDilutedSharesOutstanding", 100m)));
        Assert.Equal(kept ? tag : null, result);
    }

    [Fact]
    public void NetIncomeToCommon_WhenCashFlowNiIsZero_TreatsItAsMissing() {
        // As the script's truthiness: cf == 0 means no cash-flow NI, so the 25% test decides
        Assert.Null(ScoringCoreAdapter.ReconcileNetIncomeToCommon(Year(
            ("NetIncomeLossAvailableToCommonStockholdersBasic", 200m),
            ("EarningsPerShareDiluted", 1m), ("WeightedAverageNumberOfDilutedSharesOutstanding", 100m),
            ("ProfitLoss", 0m))));
    }

    [Theory]
    [InlineData(140, 140)]
    [InlineData(160, null)]
    public void NetIncomeToCommon_WhenNoEpsTimesShares_KeepsTheTagUnlessOver50PercentOffCashFlowNi(int profitLoss, int? expected) {
        decimal? result = ScoringCoreAdapter.ReconcileNetIncomeToCommon(Year(
            ("NetIncomeLossAvailableToCommonStockholdersBasic", 70m), ("ProfitLoss", profitLoss)));
        Assert.Equal(expected.HasValue ? 70m : null, result);
    }

    [Fact]
    public void NetIncomeToCommon_WhenDilutedSharesAreZero_UsesBasicEpsTimesShares() {
        Assert.Equal(100m, ScoringCoreAdapter.ReconcileNetIncomeToCommon(Year(
            ("NetIncomeLossAvailableToCommonStockholdersBasic", 100m),
            ("EarningsPerShareDiluted", 5m), ("WeightedAverageNumberOfDilutedSharesOutstanding", 0m),
            ("EarningsPerShareBasic", 1m), ("WeightedAverageNumberOfSharesOutstandingBasic", 100m))));
    }

    #endregion

    #region Dividends and gains

    [Fact]
    public void CommonDividends_WhenSeveralTagsAreReported_TakesTheScriptsOrderAsAPositive() {
        Assert.Equal(30m, ScoringCoreAdapter.ResolveCommonDividends(Year(
            ("PaymentsOfDividends", 50m), ("DividendsCommonStockCash", -30m), ("Dividends", 70m))));
        Assert.Equal(20m, ScoringCoreAdapter.ResolveCommonDividends(Year(
            ("PaymentsOfDividendsCommonStock", 20m), ("DividendsCommonStockCash", 30m))));
        Assert.Equal(0m, ScoringCoreAdapter.ResolveCommonDividends(Year(("NetIncomeLoss", 1m))));
    }

    [Fact]
    public void SaleGains_WhenGainsAndLossesAreReported_SumsTheTwoGroupsFlooredAtZero() {
        Assert.Equal(15m, ScoringCoreAdapter.ResolveSaleGains(Year(
            ("GainLossOnSaleOfBusiness", 10m), ("DisposalGroupNotDiscontinuedOperationGainLossOnDisposal", 99m),
            ("GainLossOnSaleOfPropertyPlantEquipment", 5m))));
        Assert.Equal(4m, ScoringCoreAdapter.ResolveSaleGains(Year(
            ("DisposalGroupNotDiscontinuedOperationGainLossOnDisposal", -8m),
            ("GainLossOnDispositionOfAssets1", 4m), ("GainLossOnDispositionOfAssets", 50m))));
        Assert.Equal(0m, ScoringCoreAdapter.ResolveSaleGains(Year(("GainLossOnDispositionOfAssets", -3m))));
    }

    #endregion

    #region Economic earnings override (W-14)

    private static List<ScoringConceptValue> TwoYears(decimal eq0, decimal eq1, decimal shares0, decimal shares1, decimal stockProceeds,
        decimal? pref0 = null, decimal? pref1 = null, decimal? aoci0 = null, decimal? aoci1 = null) {
        var values = new List<ScoringConceptValue> {
            TenK("StockholdersEquity", eq0, Fy2023),
            TenK("CommonStockSharesOutstanding", shares0, Fy2023, "shares"),
            TenK("NetIncomeLoss", 50m, Fy2023),
            TenK("StockholdersEquity", eq1, Fy2024),
            TenK("CommonStockSharesOutstanding", shares1, Fy2024, "shares"),
            TenK("NetIncomeLoss", 60m, Fy2024),
            TenK("ProceedsFromIssuanceOfCommonStock", stockProceeds, Fy2024),
            TenK("PaymentsOfDividendsCommonStock", 10m, Fy2024),
        };
        if (pref0.HasValue)
            values.Add(TenK("PreferredStockValue", pref0.Value, Fy2023));
        if (pref1.HasValue)
            values.Add(TenK("PreferredStockValue", pref1.Value, Fy2024));
        if (aoci0.HasValue)
            values.Add(TenK("AccumulatedOtherComprehensiveIncomeLossNetOfTax", aoci0.Value, Fy2023));
        if (aoci1.HasValue)
            values.Add(TenK("AccumulatedOtherComprehensiveIncomeLossNetOfTax", aoci1.Value, Fy2024));
        return values;
    }

    private static FinancialYear Newest(List<ScoringConceptValue> values, long? marketShares, FinancialGroup group = FinancialGroup.Bank) =>
        ScoringCoreAdapter.BuildCompanyInput(CompanyId, values, group, marketShares).Input.FinancialYears[0];

    [Fact]
    public void Override_WhenAGuardedBankYearHasAnAociChange_TakesItOut() {
        // Q-30: a bank excludes AOCI, so the per-share form loses the AOCI change (closing − opening)
        FinancialYear year = Newest(TwoYears(1000m, 1300m, 100m, 102m, 200m, aoci0: -20m, aoci1: 30m), marketShares: 100);

        decimal expected = (1300m / 102m - 1000m / 100m) * 102m + 10m - (30m - -20m);
        Assert.Equal(expected, year.EconomicEarningsOverride);
    }

    [Fact]
    public void Override_WhenTheGroupKeepsAoci_LeavesTheAociChangeIn() {
        FinancialYear year = Newest(TwoYears(1000m, 1300m, 100m, 102m, 200m, aoci0: -20m, aoci1: 30m), marketShares: 100,
            FinancialGroup.Investment);

        Assert.Equal((1300m / 102m - 1000m / 100m) * 102m + 10m, year.EconomicEarningsOverride);
    }

    [Fact]
    public void Override_WhenCashIsRaisedWithoutNewShares_IsThePerShareForm() {
        // stockNet 200 > 10% of 1000; shares 100 → 102 (< 1.05×)
        FinancialYear year = Newest(TwoYears(1000m, 1300m, 100m, 102m, 200m), marketShares: 100);

        Assert.True(year.HasEconomicEarningsOverride);
        decimal expected = (1300m / 102m - 1000m / 100m) * 102m + 10m;
        Assert.Equal(expected, year.EconomicEarningsOverride);
    }

    [Fact]
    public void Override_WhenBothSheetsReportPreferred_TakesItOutOfEachSidesEquity() {
        FinancialYear year = Newest(TwoYears(1000m, 1300m, 100m, 102m, 200m, pref0: 50m, pref1: 80m), marketShares: 100);

        decimal expected = ((1300m - 80m) / 102m - (1000m - 50m) / 100m) * 102m + 10m;
        Assert.Equal(expected, year.EconomicEarningsOverride);
    }

    [Fact]
    public void Override_WhenOnlyOneSheetReportsPreferred_IgnoresPreferred() {
        FinancialYear year = Newest(TwoYears(1000m, 1300m, 100m, 102m, 200m, pref1: 80m), marketShares: 100);

        Assert.Equal((1300m / 102m - 1000m / 100m) * 102m + 10m, year.EconomicEarningsOverride);
    }

    [Fact]
    public void Override_WhenSharesGrowWithoutMatchingCash_IsATakeoverNull() {
        // shares 100 → 150; stockNet 20 < 0.8 × 50 × (1000 / 100) = 400
        FinancialYear year = Newest(TwoYears(1000m, 1500m, 100m, 150m, 20m), marketShares: 120);

        Assert.True(year.HasEconomicEarningsOverride);
        Assert.Null(year.EconomicEarningsOverride);
    }

    [Fact]
    public void Override_WhenNeitherGuardFires_IsNotSet() {
        FinancialYear year = Newest(TwoYears(1000m, 1100m, 100m, 101m, 5m), marketShares: 100);

        Assert.False(year.HasEconomicEarningsOverride);
        Assert.Null(year.EconomicEarningsOverride);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    [InlineData(40L)]
    [InlineData(300L)]
    public void Override_WhenMarketSharesAreMissingOrSheetCountsOutOfRange_IsNotSet(long? marketShares) {
        FinancialYear year = Newest(TwoYears(1000m, 1300m, 100m, 102m, 200m), marketShares);

        Assert.False(year.HasEconomicEarningsOverride);
    }

    [Fact]
    public void Override_WhenThereIsNoOpeningSheet_IsNotSet() {
        var values = TwoYears(1000m, 1300m, 100m, 102m, 200m);
        values.RemoveAll(v => v.ReportDate == Fy2023);

        FinancialYear year = Newest(values, marketShares: 100);

        Assert.False(year.HasEconomicEarningsOverride);
    }

    [Fact]
    public void Override_WhenTheSheetsShareCountIsBasicWeighted_UsesIt() {
        var values = TwoYears(1000m, 1300m, 100m, 102m, 200m);
        values.RemoveAll(v => v.ConceptName == "CommonStockSharesOutstanding" && v.ReportDate == Fy2023);
        values.Add(TenK("WeightedAverageNumberOfSharesOutstandingBasic", 100m, Fy2023, "shares"));

        Assert.True(Newest(values, marketShares: 100).HasEconomicEarningsOverride);
    }

    #endregion

    #region Company

    [Fact]
    public void BuildCompanyInput_WhenFinancial_GivesOneFinancialYearPerYearAndTheNewestAnnualAssets() {
        var values = TwoYears(1000m, 1100m, 100m, 101m, 5m);
        values.Add(TenK("Assets", 9000m, Fy2024));
        values.Add(TenK("SeparateAccountAssets", 500m, Fy2024));
        values.Add(TenK("Assets", 8000m, Fy2023));
        values.Add(TenK("GainLossOnSaleOfBusiness", 3m, Fy2024));

        CompanyInput input = ScoringCoreAdapter.BuildCompanyInput(CompanyId, values, FinancialGroup.Insurer, 100).Input;

        Assert.Equal(FinancialGroup.Insurer, input.Group);
        Assert.Equal(2, input.FinancialYears.Count);
        Assert.Equal(Fy2024, input.FinancialYears[0].YearEnd);
        Assert.Equal(Fy2023, input.FinancialYears[1].YearEnd);
        Assert.Equal(60m, input.FinancialYears[0].NetIncomeToCommon);
        Assert.Equal(10m, input.FinancialYears[0].CommonDividends);
        Assert.Equal(3m, input.FinancialYears[0].SaleGains);
        Assert.True(input.FinancialYears[0].EconomicEarningsUsable);
        Assert.Equal(9000m, input.LatestAnnualTotalAssets);
        Assert.Equal(500m, input.LatestAnnualSeparateAccountAssets);
        Assert.Null(input.TangibleEquityIntangibles);
    }

    [Fact]
    public void BuildCompanyInput_WhenOrdinary_HasNoFinancialFields() {
        var values = TwoYears(1000m, 1100m, 100m, 101m, 5m);
        values.Add(TenK("Assets", 9000m, Fy2024));

        CompanyInput input = ScoringCoreAdapter.BuildCompanyInput(CompanyId, values, FinancialGroup.None, 100).Input;

        Assert.Empty(input.FinancialYears);
        Assert.Null(input.LatestAnnualTotalAssets);
    }

    [Fact]
    public void BuildCompanyInput_WhenAFinancialHasFiveYears_PassesValidationAndAggregatesFinancialFigures() {
        var values = new List<ScoringConceptValue>();
        for (int i = 0; i < 6; i++) {
            var date = new DateOnly(2019 + i, 12, 31);
            values.Add(TenK("StockholdersEquity", 1000m + 100m * i, date));
            values.Add(TenK("Assets", 10_000m + 1000m * i, date));
            values.Add(TenK("NetIncomeLoss", 120m, date));
            values.Add(TenK("CommonStockSharesOutstanding", 100m, date, "shares"));
            values.Add(TenK("PaymentsOfDividendsCommonStock", -20m, date));
            values.Add(TenK("GainLossOnSaleOfBusiness", -5m, date));
            values.Add(TenK("CashAndCashEquivalentsPeriodIncreaseDecrease", 10m, date));
        }

        CompanyInput input = ScoringCoreAdapter.BuildCompanyInput(CompanyId, values, FinancialGroup.Bank, 100).Input;

        Result valid = InputValidator.Validate(input);
        Assert.True(valid.IsSuccess, valid.ErrorMessage);
        Result<CompanyFigures> figures = Aggregator.Aggregate(input, new AggregationRules());
        Assert.True(figures.IsSuccess, figures.ErrorMessage);
        Assert.NotNull(figures.Value!.Financial);
    }

    #endregion
}
