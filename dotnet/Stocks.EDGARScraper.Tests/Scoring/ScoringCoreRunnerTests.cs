using System;
using System.Collections.Generic;
using System.Text.Json;
using InnoAndLogic.Scoring.Rules.Common;
using InnoAndLogic.Scoring.Rules.Evaluation;
using Stocks.DataModels.Enums;
using Stocks.DataModels.Scoring;
using Stocks.Persistence.Services.Scoring;
using CoreResult = InnoAndLogic.Scoring.Rules.Common.Result<Stocks.Persistence.Services.Scoring.CoreScore>;

namespace Stocks.EDGARScraper.Tests.Scoring;

/// <summary>Value scoring on the shared core: the runner and the mapping to EDGAR's types (Shared Scoring LLD 14.2, E6a).</summary>
public class ScoringCoreRunnerTests {
    private static readonly DateOnly ScoringDate = new(2026, 11, 29);

    private static ScoringConceptValue TenK(string concept, decimal value, DateOnly date, string unit = "usd") =>
        new(concept, value, date, 1, (int)FilingType.TenK, unit);

    /// <summary>Six healthy 10-K years: equity 1,000 rising, NI and OCF 150, capex 30, dividends 20, cash +10.</summary>
    private static List<ScoringConceptValue> HealthyCompany(string unit = "usd") {
        var values = new List<ScoringConceptValue>();
        for (int i = 0; i < 6; i++) {
            var date = new DateOnly(2020 + i, 12, 31);
            values.Add(TenK("StockholdersEquity", 1_000_000_000m + 50_000_000m * i, date, unit));
            values.Add(TenK("NetIncomeLoss", 150_000_000m, date, unit));
            values.Add(TenK("NetCashProvidedByUsedInOperatingActivities", 150_000_000m, date, unit));
            values.Add(TenK("PaymentsToAcquirePropertyPlantAndEquipment", 30_000_000m, date, unit));
            values.Add(TenK("PaymentsOfDividends", 20_000_000m, date, unit));
            values.Add(TenK("CashAndCashEquivalentsPeriodIncreaseDecrease", 10_000_000m, date, unit));
            values.Add(TenK("RetainedEarningsAccumulatedDeficit", 500_000_000m + 100_000_000m * i, date, unit));
            values.Add(TenK("Assets", 3_000_000_000m, date, unit));
            values.Add(TenK("CommonStockSharesOutstanding", 100_000_000m, date, "shares"));
        }
        return values;
    }

    /// <summary>Fixed rates into USD, as the reader's snapshot for one scoring date.</summary>
    private sealed class FixedRates(Dictionary<string, InnoAndLogic.Scoring.Rules.Input.FxConversion> toUsd) : InnoAndLogic.Scoring.Data.Fx.IFxRateSnapshot {
        public DateOnly Target => new(2026, 10, 31);

        public List<string> Asked { get; } = [];

        public InnoAndLogic.Scoring.Rules.Input.FxConversion? Get(string from, string to) {
            Asked.Add(from + "->" + to);
            return to == "USD" && toUsd.TryGetValue(from, out var rate) ? rate : null;
        }
    }

    private static readonly InnoAndLogic.Scoring.Rules.Input.FxConversion CadRate = new(0.72m, new DateOnly(2026, 10, 30), "boc");

    private static CoreScore Score(List<ScoringConceptValue> values, int? sic = 3711, decimal? price = 12m,
        InnoAndLogic.Scoring.Data.Fx.IFxRateSnapshot? rates = null) {
        CoreResult result = ScoringCoreRunner.Score(1, values, sic, price, ScoringDate, 100_000_000, ScoringDate, rates);
        Assert.True(result.IsSuccess, result.ErrorMessage);
        return result.Value!;
    }

    #region Runner

    [Fact]
    public void Score_WhenOrdinary_GivesSixteenChecksOnTheOrdinaryScorecard() {
        CoreScore score = Score(HealthyCompany());

        Assert.Equal(Scorecard.Ordinary, score.Score.Scorecard);
        Assert.Equal(16, score.Score.Checks.Count);
        Assert.Equal(5, score.Figures.HistoryYears);
        Assert.Equal(1_200_000_000m, score.Score.MarketCap);
        Assert.False(score.Score.FxMissing);
    }

    [Fact]
    public void Score_WhenTheSicIsABank_UsesTheBankScorecardWithFinancialFigures() {
        CoreScore score = Score(HealthyCompany(), sic: 6022);

        Assert.Equal(Scorecard.Bank, score.Score.Scorecard);
        Assert.NotNull(score.Figures.Financial);
        Assert.True(score.Build.Input.ExcludeAociFromEconomicEarnings);
    }

    [Fact]
    public void Score_WhenTheFiguresAreInCadAndThereAreNoRates_FlagsTheMissingRate() {
        CoreScore score = Score(HealthyCompany("cad"));

        Assert.Equal("CAD", score.Build.Input.ReportingCurrency);
        Assert.True(score.Score.FxMissing);
        Assert.Null(score.Score.ReportingToPriceUsed);
    }

    [Fact]
    public void Score_WhenTheSnapshotHasTheRate_ConvertsTheCadFigures() {
        var rates = new FixedRates(new() { ["CAD"] = CadRate });

        CoreScore score = Score(HealthyCompany("cad"), rates: rates);

        Assert.False(score.Score.FxMissing);
        Assert.Equal(CadRate, score.Score.ReportingToPriceUsed);
        Assert.Equal("USD", score.Score.DisplayCurrency);
        Assert.Equal(["CAD->USD"], rates.Asked);
        CompanyScoreSummary summary = ScoreMapping.ToSummary(1, "1", null, null, null, 12m, ScoringDate, 100_000_000, DateTime.UtcNow, score);
        Assert.Equal(0.72m, summary.Shared!.FxRate);
        Assert.Equal(new DateOnly(2026, 10, 30), summary.Shared.FxRateDate);
        Assert.Equal("boc", summary.Shared.FxRateSource);
    }

    [Fact]
    public void Score_WhenTheFiguresAreInUsd_AsksForNoRate() {
        var rates = new FixedRates(new() { ["CAD"] = CadRate });

        CoreScore score = Score(HealthyCompany(), rates: rates);

        Assert.Empty(rates.Asked);
        Assert.False(score.Score.FxMissing);
    }

    [Fact]
    public void Score_WhenTheSnapshotLacksTheCurrency_FlagsFxMissing() {
        CoreScore score = Score(HealthyCompany("cad"), rates: new FixedRates([]));

        Assert.True(score.Score.FxMissing);
    }

    [Fact]
    public void Score_WhenThereIsNoPrice_StillScoresWithoutMarketCapOrUpside() {
        CoreScore score = Score(HealthyCompany(), price: null);

        Assert.Null(score.Score.MarketCap);
        Assert.Null(score.Score.PercentageUpside);
        Assert.NotNull(score.Score.MaxPrice);
        Assert.Equal(16, score.Score.Checks.Count);
    }

    #endregion

    #region Mapping

    [Fact]
    public void ToSummary_WhenOrdinary_FillsEveryColumnFromTheCore() {
        CoreScore score = Score(HealthyCompany());
        var computedAt = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

        CompanyScoreSummary summary = ScoreMapping.ToSummary(1, "320193", "Test Co", "TST", "NYSE",
            12m, ScoringDate, 100_000_000, computedAt, score);

        Assert.Equal(score.Score.Score, summary.OverallScore);
        Assert.Equal(score.Score.ComputableChecks, summary.ComputableChecks);
        Assert.Equal(5, summary.YearsOfData);
        Assert.Equal(score.Score.DisplayFigures.BookValue, summary.BookValue);
        Assert.Equal(score.Score.MarketCap, summary.MarketCap);
        Assert.Equal(score.Score.DebtToEquity, summary.DebtToEquityRatio);
        Assert.Equal(score.Score.PriceToBook, summary.PriceToBookRatio);
        Assert.Equal(score.Score.DebtToBook, summary.DebtToBookRatio);
        Assert.Equal(score.Score.DisplayFigures.AdjustedRetainedEarnings, summary.AdjustedRetainedEarnings);
        Assert.Equal(score.Score.DisplayFigures.AverageNetCashFlow, summary.AverageNetCashFlow);
        Assert.Equal(score.Score.DisplayFigures.AverageOwnerEarnings, summary.AverageOwnerEarnings);
        Assert.Equal(score.Score.DisplayFigures.RoeCashFlow.Value, summary.AverageRoeCF);
        Assert.Equal(score.Score.DisplayFigures.RoeOwnerEarnings.Value, summary.AverageRoeOE);
        Assert.Equal(score.Score.EstimatedReturnCashFlow, summary.EstimatedReturnCF);
        Assert.Equal(score.Score.EstimatedReturnOwnerEarnings, summary.EstimatedReturnOE);
        Assert.Equal(12m, summary.PricePerShare);
        Assert.Equal(ScoringDate, summary.PriceDate);
        Assert.Equal(100_000_000, summary.SharesOutstanding);
        Assert.Equal(score.Score.DisplayFigures.LatestDividendsPaid, summary.CurrentDividendsPaid);
        Assert.Equal(score.Score.MaxPrice, summary.MaxBuyPrice);
        Assert.Equal(score.Score.PercentageUpside, summary.PercentageUpside);
        Assert.Equal(computedAt, summary.ComputedAt);
        Assert.Equal(ScoreEncoding.Encode(score.Score), summary.CheckResults);
        Assert.Equal(17, summary.CheckResults!.Length);
        Assert.StartsWith("O", summary.CheckResults);
        Assert.NotNull(summary.Shared);
        Assert.Null(summary.Shared!.FinancialFiguresJson);
        Assert.Equal("USD", summary.Shared.ReportingCurrency);
        Assert.False(summary.Shared.IsStale);
        Assert.Null(summary.Shared.FxRate);
    }

    [Fact]
    public void ToSummary_WhenABank_StoresTheFinancialFiguresAsJson() {
        CoreScore score = Score(HealthyCompany(), sic: 6022);

        CompanyScoreSummary summary = ScoreMapping.ToSummary(1, "1", null, null, null, 12m, ScoringDate, 100_000_000, DateTime.UtcNow, score);

        Assert.StartsWith("B", summary.CheckResults);
        using JsonDocument json = JsonDocument.Parse(summary.Shared!.FinancialFiguresJson!);
        Assert.Equal(JsonValueKind.Object, json.RootElement.ValueKind);
    }

    [Fact]
    public void ToSummary_WhenCad_RecordsTheCurrencyAndTheMissingRate() {
        CoreScore score = Score(HealthyCompany("cad"));

        CompanyScoreSummary summary = ScoreMapping.ToSummary(1, "1", null, null, null, 12m, ScoringDate, 100_000_000, DateTime.UtcNow, score);

        Assert.Equal("CAD", summary.Shared!.ReportingCurrency);
        Assert.True(summary.Shared.FxMissing);
        Assert.Null(summary.Shared.FxRate);
        Assert.Null(summary.Shared.FxRateDate);
        Assert.Null(summary.Shared.FxRateSource);
    }

    [Fact]
    public void ToChecks_WhenMapped_CopiesEachCheckOneToOne() {
        CoreScore score = Score(HealthyCompany());

        IReadOnlyList<ScoringCheck> checks = ScoreMapping.ToChecks(score.Score);

        Assert.Equal(16, checks.Count);
        for (int i = 0; i < 16; i++) {
            CheckResult core = score.Score.Checks[i];
            Assert.Equal(core.Number, checks[i].CheckNumber);
            Assert.Equal(core.Name, checks[i].Name);
            Assert.Equal(core.Figure, checks[i].ComputedValue);
            Assert.Equal(core.Threshold, checks[i].Threshold);
            Assert.Equal(ScoreMapping.ToResult(core.Outcome), checks[i].Result);
        }
    }

    [Theory]
    [InlineData(CheckOutcome.Pass, ScoringCheckResult.Pass)]
    [InlineData(CheckOutcome.Fail, ScoringCheckResult.Fail)]
    [InlineData(CheckOutcome.NotAvailable, ScoringCheckResult.NotAvailable)]
    public void ToResult_WhenGivenAnOutcome_GivesTheSameResult(CheckOutcome outcome, ScoringCheckResult expected) {
        Assert.Equal(expected, ScoreMapping.ToResult(outcome));
    }

    [Fact]
    public void ToDerivedMetrics_WhenMapped_TakesTheSameFigures() {
        CoreScore score = Score(HealthyCompany());

        DerivedMetrics metrics = ScoreMapping.ToDerivedMetrics(score.Score);

        Assert.Equal(score.Score.DisplayFigures.BookValue, metrics.BookValue);
        Assert.Equal(score.Score.MarketCap, metrics.MarketCap);
        Assert.Equal(score.Score.DisplayFigures.OldestRetainedEarnings, metrics.OldestRetainedEarnings);
        Assert.Equal(score.Score.DisplayFigures.Equity, metrics.Equity);
        Assert.Equal(score.Score.DisplayFigures.RoeCashFlow.SignFail, metrics.RoeCfHasNonPositiveEquityYear);
        Assert.Equal(score.Score.DisplayFigures.LatestDividendsPaid, metrics.CurrentDividendsPaid);
    }

    #endregion

    #region Classification switch

    [Theory]
    [InlineData(6022, true)]
    [InlineData(6199, true)]
    [InlineData(6799, true)]
    [InlineData(6211, false)]
    [InlineData(6282, false)]
    [InlineData(6324, false)]
    [InlineData(3711, false)]
    [InlineData(null, false)]
    public void IsFinancial_WhenGivenASic_FollowsTheGroupMap(int? sic, bool expected) {
        Assert.Equal(expected, FinancialGroupMap.IsFinancial(sic));
        Assert.Equal(expected, FinancialsFilter.Only.Matches(sic));
        Assert.Equal(!expected, FinancialsFilter.Exclude.Matches(sic));
        var summary = new CompanyScoreSummary(1, "1", null, null, null, 0, 0, 0, null, null, null, null, null, null, null, null,
            null, null, null, null, null, null, null, null, null, null, DateTime.UtcNow, SicCode: sic);
        Assert.Equal(expected, summary.IsFinancial);
    }

    [Fact]
    public void AllSics_WhenListed_HoldsTheTwentyTwoMappedCodes() {
        Assert.Equal(22, FinancialGroupMap.AllSics.Length);
        foreach (int sic in FinancialGroupMap.AllSics)
            Assert.True(FinancialGroupMap.IsFinancial(sic));
    }

    #endregion
}
