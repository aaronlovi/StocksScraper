using System;
using System.Collections.Generic;
using InnoAndLogic.Scoring.Rules.Aggregation;
using InnoAndLogic.Scoring.Rules.Input;
using Stocks.DataModels.Enums;
using Stocks.DataModels.Scoring;
using Stocks.Persistence.Services;
using Stocks.Persistence.Services.Scoring;

namespace Stocks.EDGARScraper.Tests.Scoring;

/// <summary>The moat's 8-year aggregation on the shared core and the figures it reads (Shared Scoring LLD 14.2, E7).</summary>
public class MoatCoreFiguresTests {
    private const decimal Equity0 = 1_000_000_000m;
    private const decimal EquityStep = 50_000_000m;

    private static ScoringConceptValue TenK(string concept, decimal value, DateOnly date, string unit = "usd") =>
        new(concept, value, date, 1, (int)FilingType.TenK, unit);

    /// <summary>
    /// <paramref name="years"/> healthy 10-K years ending 2018-12-31 onward: equity 1,000M rising 50M a year, OCF 150M,
    /// capex 30M (OE 120M), dividends 20M, cash +10M (NCF 10M, ROE CF numerator 30M).
    /// </summary>
    private static List<ScoringConceptValue> Company(int years, string unit = "usd") {
        var values = new List<ScoringConceptValue>();
        for (int i = 0; i < years; i++) {
            var date = new DateOnly(2018 + i, 12, 31);
            values.Add(TenK("StockholdersEquity", Equity0 + EquityStep * i, date, unit));
            values.Add(TenK("NetIncomeLoss", 150_000_000m, date, unit));
            values.Add(TenK("NetCashProvidedByUsedInOperatingActivities", 150_000_000m, date, unit));
            values.Add(TenK("PaymentsToAcquirePropertyPlantAndEquipment", 30_000_000m, date, unit));
            values.Add(TenK("PaymentsOfDividends", 20_000_000m, date, unit));
            values.Add(TenK("CashAndCashEquivalentsPeriodIncreaseDecrease", 10_000_000m, date, unit));
            values.Add(TenK("CommonStockSharesOutstanding", 100_000_000m, date, "shares"));
        }
        return values;
    }

    private static MoatAggregation Aggregate(List<ScoringConceptValue> values) {
        InnoAndLogic.Scoring.Rules.Common.Result<MoatAggregation> result = ScoringCoreRunner.AggregateMoat(1, values, 100_000_000);
        Assert.True(result.IsSuccess, result.ErrorMessage);
        return result.Value!;
    }

    private static MoatCoreFigures Core(List<ScoringConceptValue> values, InnoAndLogic.Scoring.Data.Fx.IFxRateSnapshot? rates = null) =>
        MoatCoreFigures.From(Aggregate(values).Figures, ScoringService.BuildAnnualYearKeys(values), rates);

    /// <summary>Fixed rates into USD.</summary>
    private sealed class FixedRates(Dictionary<string, FxConversion> toUsd) : InnoAndLogic.Scoring.Data.Fx.IFxRateSnapshot {
        public DateOnly Target => new(2026, 10, 31);

        public InnoAndLogic.Scoring.Rules.Input.FxConversion? Get(string from, string to) =>
            to == "USD" && toUsd.TryGetValue(from, out FxConversion? rate) ? rate : null;
    }

    #region AggregateMoat

    [Fact]
    public void AggregateMoat_WhenThereAreNine10Ks_KeepsTheNewestEightAsTheWindow() {
        MoatAggregation moat = Aggregate(Company(9));

        Assert.Equal(8, moat.Figures.HistoryYears);
        Assert.Equal(new DateOnly(2026, 12, 31), moat.Figures.Years[0].YearEnd);
        Assert.Equal(new DateOnly(2019, 12, 31), moat.Figures.Years[7].YearEnd);
    }

    [Fact]
    public void AggregateMoat_WhenThereAreNine10Ks_UsesTheNinthAsTheOldestYearsOpeningSheet() {
        MoatAggregation moat = Aggregate(Company(9));

        RoeYear oldest = moat.Figures.RoeOwnerEarnings.Years[^1];
        Assert.Equal(new DateOnly(2019, 12, 31), oldest.YearEnd);
        Assert.Equal((Equity0 + Equity0 + EquityStep) / 2m, oldest.AverageEquity);
    }

    [Fact]
    public void AggregateMoat_WhenScored_PassesNoFinancialGroup() {
        // The moat reads the ordinary figures only
        MoatAggregation moat = Aggregate(Company(9));

        Assert.Equal(InnoAndLogic.Scoring.Rules.Common.FinancialGroup.None, moat.Figures.Group);
        Assert.Null(moat.Figures.Financial);
    }

    [Fact]
    public void AggregateMoat_WhenThereAreFewerYears_KeepsThemAll() {
        MoatAggregation moat = Aggregate(Company(4));

        Assert.Equal(4, moat.Figures.HistoryYears);
    }

    #endregion

    #region From

    [Fact]
    public void From_WhenNineYears_GivesTheWindowsYearKeysNewestFirst() {
        MoatCoreFigures core = Core(Company(9));

        Assert.Equal([2026, 2025, 2024, 2023, 2022, 2021, 2020, 2019], core.WindowYearKeys);
    }

    [Fact]
    public void From_WhenHealthy_TakesBothRoesFromTheCore() {
        List<ScoringConceptValue> values = Company(9);
        CompanyFigures figures = Aggregate(values).Figures;

        MoatCoreFigures core = MoatCoreFigures.From(figures, ScoringService.BuildAnnualYearKeys(values), null);

        Assert.Equal(figures.RoeCashFlow.Value, core.RoeCashFlow);
        Assert.Equal(figures.RoeOwnerEarnings.Value, core.RoeOwnerEarnings);
        Assert.False(core.RoeCashFlowSignFail);
        Assert.False(core.RoeOwnerEarningsSignFail);
    }

    [Fact]
    public void From_WhenHealthy_KeysEachYearsRoeByEdgarsYear() {
        MoatCoreFigures core = Core(Company(9));

        decimal oldestAverageEquity = (Equity0 + Equity0 + EquityStep) / 2m;
        Assert.Equal(8, core.RoeOwnerEarningsPctByYear.Count);
        Assert.Equal(100m * 120_000_000m / oldestAverageEquity, core.RoeOwnerEarningsPctByYear[2019]);
        Assert.Equal(100m * 30_000_000m / oldestAverageEquity, core.RoeCashFlowPctByYear[2019]);
    }

    [Fact]
    public void From_WhenAYearsAverageEquityIsNotPositive_LeavesItsRoePointOut() {
        List<ScoringConceptValue> values = Company(9);
        values.RemoveAll(v => v.ConceptName == "StockholdersEquity" && v.ReportDate.Year is 2021 or 2022);
        values.Add(TenK("StockholdersEquity", -500_000_000m, new DateOnly(2021, 12, 31)));
        values.Add(TenK("StockholdersEquity", -500_000_000m, new DateOnly(2022, 12, 31)));

        MoatCoreFigures core = Core(values);

        Assert.False(core.RoeOwnerEarningsPctByYear.ContainsKey(2022));
        Assert.True(core.RoeOwnerEarningsPctByYear.ContainsKey(2023));
        Assert.True(core.RoeOwnerEarningsSignFail);
    }

    [Fact]
    public void From_WhenHealthy_CountsTheOwnerEarningsYearsAndAveragesGrossCapex() {
        MoatCoreFigures core = Core(Company(9));

        Assert.Equal(8, core.OwnerEarningsYears);
        Assert.Equal(8, core.PositiveOwnerEarningsYears);
        Assert.Equal(120_000_000m, core.AverageOwnerEarnings);
        Assert.Equal(30_000_000m, core.AverageCapexPurchases);
    }

    [Fact]
    public void From_WhenAYearHasNegativeOwnerEarnings_CountsItAsNotPositive() {
        List<ScoringConceptValue> values = Company(9);
        values.RemoveAll(v => v.ConceptName == "NetCashProvidedByUsedInOperatingActivities" && v.ReportDate.Year == 2024);
        values.Add(TenK("NetCashProvidedByUsedInOperatingActivities", 10_000_000m, new DateOnly(2024, 12, 31)));

        MoatCoreFigures core = Core(values);

        Assert.Equal(8, core.OwnerEarningsYears);
        Assert.Equal(7, core.PositiveOwnerEarningsYears);
    }

    [Fact]
    public void From_WhenAYearHasNoCapexTag_LeavesItOutOfTheCapexAverage() {
        // No capex and no D&A: the core's OE counts capex as 0, but the year has no gross capex figure
        List<ScoringConceptValue> values = Company(9);
        values.RemoveAll(v => v.ConceptName == "PaymentsToAcquirePropertyPlantAndEquipment" && v.ReportDate.Year == 2024);

        MoatCoreFigures core = Core(values);

        Assert.Equal(8, core.OwnerEarningsYears);
        Assert.Equal(30_000_000m, core.AverageCapexPurchases);
        Assert.Equal((7m * 120_000_000m + 150_000_000m) / 8m, core.AverageOwnerEarnings);
    }

    [Fact]
    public void From_WhenAYearHasDepreciationButNoCapex_LeavesItOutOfTheOwnerEarningsYears() {
        // Its capex is unknown, not zero (W-4): the year has no owner earnings
        List<ScoringConceptValue> values = Company(9);
        values.RemoveAll(v => v.ConceptName == "PaymentsToAcquirePropertyPlantAndEquipment" && v.ReportDate.Year == 2024);
        values.Add(TenK("DepreciationDepletionAndAmortization", 40_000_000m, new DateOnly(2024, 12, 31)));

        MoatCoreFigures core = Core(values);

        Assert.Equal(7, core.OwnerEarningsYears);
        Assert.Equal(7, core.PositiveOwnerEarningsYears);
        Assert.Equal(120_000_000m, core.AverageOwnerEarnings);
    }

    [Fact]
    public void From_WhenUsd_NeedsNoRate() {
        MoatCoreFigures core = Core(Company(9));

        Assert.Equal(1m, core.OwnerEarningsToPriceRate);
    }

    [Fact]
    public void From_WhenCadWithARate_TakesTheRate() {
        var rates = new FixedRates(new Dictionary<string, FxConversion> { ["CAD"] = new(0.72m, new DateOnly(2026, 10, 30), "boc") });

        MoatCoreFigures core = Core(Company(9, "cad"), rates);

        Assert.Equal(0.72m, core.OwnerEarningsToPriceRate);
    }

    [Fact]
    public void From_WhenCadWithoutARate_HasNoRate() {
        MoatCoreFigures core = Core(Company(9, "cad"), new FixedRates([]));

        Assert.Null(core.OwnerEarningsToPriceRate);
    }

    [Fact]
    public void From_WhenCadWithoutASnapshot_HasNoRate() {
        MoatCoreFigures core = Core(Company(9, "cad"));

        Assert.Null(core.OwnerEarningsToPriceRate);
    }

    #endregion
}
