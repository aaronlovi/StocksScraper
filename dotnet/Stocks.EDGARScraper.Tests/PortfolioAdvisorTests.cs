using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Stocks.DataModels.Scoring;
using Stocks.Persistence.Database;
using Stocks.Persistence.Services;
using Stocks.Shared;
using CheckCatalog = InnoAndLogic.Scoring.Rules.Evaluation.CheckCatalog;
using CheckDefinition = InnoAndLogic.Scoring.Rules.Evaluation.CheckDefinition;
using EvaluationRules = InnoAndLogic.Scoring.Rules.Options.EvaluationRules;
using Scorecard = InnoAndLogic.Scoring.Rules.Common.Scorecard;

namespace Stocks.EDGARScraper.Tests;

public class PortfolioAdvisorTests {
    private readonly DbmInMemoryService _dbm = new();
    private readonly CancellationToken _ct = CancellationToken.None;

    private static readonly DateOnly Baseline = new(2026, 6, 26);

    private static CompanyScoreSummary MakeScore(
        ulong companyId, string cik, string? name, string? ticker,
        int score, int computable, decimal? price,
        decimal? bookValue = null, decimal? estimatedReturnCf = null, string? checkResults = null) =>
        new(companyId, cik, name, ticker, "NYSE", score, computable, 5,
            bookValue, null, null, null, null, null, null, null, null, null,
            estimatedReturnCf, null,
            price, Baseline, null, null, null, null, DateTime.UtcNow, checkResults);

    // The shared core's 17 letters: the scorecard, then checks 1..16
    private const string OrdinaryAllPass = "OPPPPPPPPPPPPPPPP";
    private const string LegacyAllPass = "PPPPPPPPPPPPPPP";

    /// <summary>A 17-letter string on <paramref name="scorecard"/> with every check passing except the given ones.</summary>
    private static string Checks(char scorecard, int failing = 0, int notAvailable = 0) {
        var letters = new char[17];
        letters[0] = scorecard;
        for (int i = 1; i <= 16; i++)
            letters[i] = i == failing ? 'F' : i == notAvailable ? 'N' : 'P';
        return new string(letters);
    }

    /// <summary>A check as the advisor names it: the core catalog's name and threshold.</summary>
    private static string Named(Scorecard scorecard, int number) {
        CheckDefinition check = CheckCatalog.For(scorecard, new EvaluationRules())[number - 1];
        return $"{check.Name} ({check.Threshold})";
    }

    [Fact]
    public void Named_WhenTheOrdinaryDebtCheck_ReadsAsTheCoreNamesIt() {
        Assert.StartsWith("Debt to equity (< ", Named(Scorecard.Ordinary, 1));
    }

    private async Task SeedScenario() {
        // Current live scores
        _ = await _dbm.BulkInsertCompanyScores([
            MakeScore(1, "111", "Hold Co", "HLD", 16, 16, 100m, 500_000_000m, checkResults: OrdinaryAllPass),
            // Dropped from 16 to 15: check 15 failed with unchanged fundamentals
            MakeScore(2, "222", "Sell Co", "SEL", 15, 16, 26.76m, 618_000_000m, 40.1m, Checks('O', failing: 15)),
            // A fresh 16/16 not held by the user
            MakeScore(3, "333", "Buy Co", "BUY", 16, 16, 55m, 300_000_000m, 20m, OrdinaryAllPass),
        ], _ct);

        // Baseline snapshot
        _ = await _dbm.BulkInsertGrahamScoreSnapshots(Baseline, [
            MakeScore(1, "111", "Hold Co", "HLD", 16, 16, 99m, 500_000_000m, checkResults: OrdinaryAllPass),
            MakeScore(2, "222", "Sell Co", "SEL", 16, 16, 29.14m, 618_000_000m, 36.8m, OrdinaryAllPass),
            MakeScore(3, "333", "Buy Co", "BUY", 15, 16, 60m, 300_000_000m, 4.5m, Checks('O', failing: 14)),
        ], _ct);
    }

    private async Task<PortfolioAdvisorReport> Recommend(params string[] tickers) {
        var service = new PortfolioAdvisorService(_dbm);
        Result<PortfolioAdvisorReport> result = await service.GetRecommendations(tickers, _ct);
        Assert.True(result.IsSuccess);
        return result.Value!;
    }

    [Fact]
    public async Task GetRecommendations_ClassifiesHoldSellBuyUnknown() {
        await SeedScenario();

        PortfolioAdvisorReport report = await Recommend("HLD", "sel", "NOPE");

        Assert.Equal(Baseline, report.BaselineSnapshotDate);
        Assert.Equal("HLD", Assert.Single(report.Holds).Ticker);
        Assert.Equal("SEL", Assert.Single(report.Sells).Ticker); // lowercase input normalized
        Assert.Equal("BUY", Assert.Single(report.Buys).Ticker);
        Assert.Equal("NOPE", Assert.Single(report.Unknowns).Ticker);
    }

    [Fact]
    public async Task GetRecommendations_SellReasonNamesTheFlippedCheckAndPriceTrigger() {
        await SeedScenario();

        PortfolioRecommendation sell = Assert.Single((await Recommend("SEL")).Sells);

        // Fundamentals identical to baseline -> price-driven
        Assert.Equal("price", sell.Trigger);
        Assert.Contains(sell.Reasons, r => r.Contains("Dropped from 16/16"));
        Assert.Contains(Named(Scorecard.Ordinary, 15) + " now FAILS.", sell.Reasons);
    }

    [Fact]
    public async Task GetRecommendations_BuyReasonShowsNewQualificationAndTrigger() {
        await SeedScenario();

        PortfolioRecommendation buy = Assert.Single((await Recommend("HLD")).Buys);

        Assert.Equal("BUY", buy.Ticker);
        Assert.Contains(buy.Reasons, r => r.Contains("Newly qualified") && r.Contains("15/16"));
        Assert.Contains(Named(Scorecard.Ordinary, 14) + " now PASSES.", buy.Reasons);
        Assert.Equal("price", buy.Trigger);
    }

    [Fact]
    public async Task GetRecommendations_HeldPerfectScorerIsNotAlsoABuy() {
        await SeedScenario();

        PortfolioAdvisorReport report = await Recommend("HLD", "BUY");

        Assert.Empty(report.Buys);
        Assert.Equal(2, report.Holds.Count);
    }

    [Fact]
    public async Task GetRecommendations_WorksWithoutBaselineSnapshot() {
        _ = await _dbm.BulkInsertCompanyScores([
            MakeScore(1, "111", "Hold Co", "HLD", 16, 16, 100m, 500_000_000m, checkResults: OrdinaryAllPass),
            MakeScore(2, "222", "Weak Co", "WEA", 15, 16, 10m, 100_000_000m, 3m, Checks('O', failing: 3)),
        ], _ct);

        PortfolioAdvisorReport report = await Recommend("WEA");

        Assert.Null(report.BaselineSnapshotDate);
        PortfolioRecommendation sell = Assert.Single(report.Sells);
        Assert.Null(sell.Trigger);
        // Without a baseline, the reasons list the checks failing now
        Assert.Contains(Named(Scorecard.Ordinary, 3) + " FAILS.", sell.Reasons);
    }

    [Fact]
    public async Task GetRecommendations_OneNotAvailableCheck_IsNotABuyOrHold() {
        // Q-19: all 16 must pass; 15 of 15 computable is not enough
        _ = await _dbm.BulkInsertCompanyScores([
            MakeScore(1, "111", "Gap Co", "GAP", 15, 15, 10m, checkResults: Checks('O', notAvailable: 16)),
            MakeScore(2, "222", "Gap Two", "GTW", 15, 15, 10m, checkResults: Checks('O', notAvailable: 16)),
        ], _ct);

        PortfolioAdvisorReport report = await Recommend("GAP");

        PortfolioRecommendation sell = Assert.Single(report.Sells);
        Assert.Contains(Named(Scorecard.Ordinary, 16) + " can't be computed.", sell.Reasons);
        Assert.Empty(report.Holds);
        Assert.Empty(report.Buys);
    }

    [Fact]
    public async Task GetRecommendations_WhenAHeldCheckRecoversOrBecomesUncomputable_SaysWhich() {
        _ = await _dbm.BulkInsertCompanyScores([
            MakeScore(1, "111", "Back Co", "BCK", 16, 16, 10m, checkResults: OrdinaryAllPass),
            MakeScore(2, "222", "Gap Co", "GAP", 15, 15, 10m, checkResults: Checks('O', notAvailable: 9)),
        ], _ct);
        _ = await _dbm.BulkInsertGrahamScoreSnapshots(Baseline, [
            MakeScore(1, "111", "Back Co", "BCK", 15, 15, 10m, checkResults: Checks('O', notAvailable: 5)),
            MakeScore(2, "222", "Gap Co", "GAP", 16, 16, 10m, checkResults: OrdinaryAllPass),
        ], _ct);

        PortfolioAdvisorReport report = await Recommend("BCK", "GAP");

        PortfolioRecommendation hold = Assert.Single(report.Holds);
        Assert.Contains(hold.Reasons, r => r.Contains("Recovered to 16/16") && r.Contains("15/15"));
        Assert.Contains(Named(Scorecard.Ordinary, 5) + " now PASSES.", hold.Reasons);
        PortfolioRecommendation sell = Assert.Single(report.Sells);
        Assert.Contains(Named(Scorecard.Ordinary, 9) + " is no longer computable.", sell.Reasons);
    }

    [Fact]
    public async Task GetRecommendations_FinancialScorecard_NamesItsChecks() {
        _ = await _dbm.BulkInsertCompanyScores([
            MakeScore(1, "111", "Bank Co", "BNK", 15, 16, 10m, checkResults: Checks('B', failing: 7)),
        ], _ct);
        _ = await _dbm.BulkInsertGrahamScoreSnapshots(Baseline, [
            MakeScore(1, "111", "Bank Co", "BNK", 16, 16, 10m, checkResults: Checks('B')),
        ], _ct);

        PortfolioRecommendation sell = Assert.Single((await Recommend("BNK")).Sells);

        Assert.Contains(Named(Scorecard.Bank, 7) + " now FAILS.", sell.Reasons);
        Assert.Contains(sell.Reasons, r => r.Contains("Dropped from 16/16"));
    }

    [Fact]
    public async Task GetRecommendations_LegacyRows_KeepTheFifteenCheckRule() {
        // Rows from before the rebuild: 15 letters, read as the old ordinary scorecard
        _ = await _dbm.BulkInsertCompanyScores([
            MakeScore(1, "111", "Old Co", "OLD", 15, 15, 10m, checkResults: LegacyAllPass),
            MakeScore(2, "222", "Trend Co", "TRD", 14, 15, 10m, checkResults: "PPPPPPPPPPPPFPP"),
        ], _ct);
        _ = await _dbm.BulkInsertGrahamScoreSnapshots(Baseline, [
            MakeScore(1, "111", "Old Co", "OLD", 15, 15, 10m, checkResults: LegacyAllPass),
            MakeScore(2, "222", "Trend Co", "TRD", 15, 15, 10m, checkResults: LegacyAllPass),
        ], _ct);

        PortfolioAdvisorReport report = await Recommend("OLD", "TRD");

        PortfolioRecommendation hold = Assert.Single(report.Holds);
        Assert.Equal("OLD", hold.Ticker);
        Assert.Contains(hold.Reasons, r => r.Contains("15/15"));
        PortfolioRecommendation sell = Assert.Single(report.Sells);
        Assert.Contains("Check 13 now FAILS.", sell.Reasons);
        Assert.Contains(sell.Reasons, r => r.Contains("Dropped from 15/15"));
    }

    [Fact]
    public async Task GetRecommendations_ScorecardChanged_ChecksNotCompared() {
        // A legacy baseline and a bank row now: the checks mean different things
        _ = await _dbm.BulkInsertCompanyScores([
            MakeScore(1, "111", "Bank Co", "BNK", 15, 16, 10m, checkResults: Checks('B', failing: 16)),
        ], _ct);
        _ = await _dbm.BulkInsertGrahamScoreSnapshots(Baseline, [
            MakeScore(1, "111", "Bank Co", "BNK", 15, 15, 10m, checkResults: LegacyAllPass),
        ], _ct);

        PortfolioRecommendation sell = Assert.Single((await Recommend("BNK")).Sells);

        Assert.Contains(sell.Reasons, r => r.Contains("legacy 15 checks") && r.Contains("16-check bank scorecard"));
        Assert.Contains(Named(Scorecard.Bank, 16) + " FAILS.", sell.Reasons);
        Assert.DoesNotContain(sell.Reasons, r => r.Contains("now FAILS"));
    }

    [Fact]
    public async Task GetRecommendations_HeldAcrossAScorecardChange_SaysSo() {
        _ = await _dbm.BulkInsertCompanyScores([
            MakeScore(1, "111", "Hold Co", "HLD", 16, 16, 10m, checkResults: OrdinaryAllPass),
        ], _ct);
        _ = await _dbm.BulkInsertGrahamScoreSnapshots(Baseline, [
            MakeScore(1, "111", "Hold Co", "HLD", 15, 15, 10m, checkResults: LegacyAllPass),
        ], _ct);

        PortfolioRecommendation hold = Assert.Single((await Recommend("HLD")).Holds);

        Assert.Contains(hold.Reasons, r => r.Contains("16/16") && r.Contains("15/15"));
        Assert.Contains(hold.Reasons, r => r.Contains("16-check ordinary scorecard"));
    }

    [Fact]
    public async Task GetRecommendations_NullCheckResults_UseTheStoredCountsWithoutDetail() {
        // Rows from before check results were stored: no rebuild from the metric columns
        _ = await _dbm.BulkInsertCompanyScores([
            MakeScore(1, "111", "Old Co", "OLD", 15, 15, 10m),
            MakeScore(2, "222", "Weak Co", "WEA", 13, 15, 10m),
        ], _ct);

        PortfolioAdvisorReport report = await Recommend("OLD", "WEA");

        Assert.Equal("OLD", Assert.Single(report.Holds).Ticker);
        PortfolioRecommendation sell = Assert.Single(report.Sells);
        Assert.Contains(sell.Reasons, r => r.Contains("13/15"));
        Assert.Contains(sell.Reasons, r => r.Contains("not stored"));
    }

    [Fact]
    public async Task GetRecommendations_NullBaselineResults_FallBackToFailingChecks() {
        _ = await _dbm.BulkInsertCompanyScores([
            MakeScore(1, "111", "Weak Co", "WEA", 15, 16, 10m, checkResults: Checks('O', failing: 2)),
        ], _ct);
        _ = await _dbm.BulkInsertGrahamScoreSnapshots(Baseline, [
            MakeScore(1, "111", "Weak Co", "WEA", 15, 15, 10m),
        ], _ct);

        PortfolioRecommendation sell = Assert.Single((await Recommend("WEA")).Sells);

        Assert.Contains(Named(Scorecard.Ordinary, 2) + " FAILS.", sell.Reasons);
    }
}
