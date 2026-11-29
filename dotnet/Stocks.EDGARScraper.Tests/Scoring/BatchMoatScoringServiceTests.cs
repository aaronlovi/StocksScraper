using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Stocks.DataModels;
using Stocks.DataModels.Enums;
using Stocks.DataModels.Scoring;
using Stocks.Persistence.Database;
using Stocks.Persistence.Database.DTO.Taxonomies;
using Stocks.Persistence.Services;
using Stocks.Persistence.Services.Scoring;
using Stocks.Shared;

namespace Stocks.EDGARScraper.Tests.Scoring;

public class BatchMoatScoringServiceTests {
    private readonly DbmInMemoryService _dbm = new();
    private readonly CancellationToken _ct = CancellationToken.None;
    private static readonly DataPointUnit UsdUnit = new(1, "USD");
    private static readonly DataPointUnit SharesUnit = new(2, "shares");

    private async Task SeedTaxonomyConcepts() {
        await _dbm.BulkInsertTaxonomyConcepts([
            // Balance sheet
            new ConceptDetailsDTO(1, 1, 2, 2, false, "Assets", "Assets", ""),
            new ConceptDetailsDTO(2, 1, 2, 1, false, "Liabilities", "Liabilities", ""),
            new ConceptDetailsDTO(3, 1, 2, 1, false, "StockholdersEquity", "Equity", ""),
            new ConceptDetailsDTO(4, 1, 2, 2, false, "Goodwill", "Goodwill", ""),
            new ConceptDetailsDTO(5, 1, 2, 2, false, "IntangibleAssetsNetExcludingGoodwill", "Intangibles", ""),
            new ConceptDetailsDTO(6, 1, 2, 1, false, "LongTermDebt", "Debt", ""),
            new ConceptDetailsDTO(7, 1, 2, 2, false, "RetainedEarningsAccumulatedDeficit", "RE", ""),
            new ConceptDetailsDTO(8, 1, 2, 2, false, "CommonStockSharesOutstanding", "Shares", ""),
            // Income statement
            new ConceptDetailsDTO(9, 1, 1, 1, false, "NetIncomeLoss", "Net Income", ""),
            // Cash flow
            new ConceptDetailsDTO(10, 1, 1, 2, false, "CashCashEquivalentsRestrictedCashAndRestrictedCashEquivalentsPeriodIncreaseDecreaseIncludingExchangeRateEffect", "Cash Change", ""),
            new ConceptDetailsDTO(11, 1, 1, 2, false, "PaymentsToAcquirePropertyPlantAndEquipment", "CapEx", ""),
            new ConceptDetailsDTO(12, 1, 1, 2, false, "DepreciationDepletionAndAmortization", "DDA", ""),
            // Moat-specific concepts
            new ConceptDetailsDTO(13, 1, 1, 1, false, "Revenues", "Revenues", ""),
            new ConceptDetailsDTO(14, 1, 1, 1, false, "CostOfGoodsAndServicesSold", "COGS", ""),
            new ConceptDetailsDTO(15, 1, 1, 1, false, "GrossProfit", "Gross Profit", ""),
            new ConceptDetailsDTO(16, 1, 1, 1, false, "OperatingIncomeLoss", "Operating Income", ""),
            new ConceptDetailsDTO(17, 1, 1, 1, false, "InterestExpense", "Interest Expense", ""),
            new ConceptDetailsDTO(18, 1, 1, 1, false, "PaymentsOfDividends", "Dividends", ""),
            new ConceptDetailsDTO(19, 1, 1, 2, false, "PaymentsForRepurchaseOfCommonStock", "Buybacks", ""),
            new ConceptDetailsDTO(20, 1, 2, 1, false, "LiabilitiesAndStockholdersEquity", "Total L+E", ""),
        ], _ct);
    }

    private async Task SeedCompanyWithMoatData(ulong companyId, ulong cik, string name,
        string ticker, string exchange, int numYears, DataPointUnit? unit = null) {
        DataPointUnit money = unit ?? UsdUnit;
        await _dbm.BulkInsertCompanies([new Company(companyId, cik, "EDGAR")], _ct);
        await _dbm.BulkInsertCompanyNames([new CompanyName(companyId * 100, companyId, name)], _ct);
        await _dbm.BulkInsertCompanyTickers([new CompanyTicker(companyId, ticker, exchange)], _ct);

        var submissions = new List<Submission>();
        var dataPoints = new List<DataPoint>();
        ulong subId = companyId * 1000;
        ulong dpId = companyId * 10000;

        for (int i = 0; i < numYears; i++) {
            int year = 2024 - i;
            var reportDate = new DateOnly(year, 12, 31);
            submissions.Add(new Submission(subId, companyId, $"ref-{companyId}-{year}",
                FilingType.TenK, FilingCategory.Annual, reportDate, null));

            var endDate = new DateOnly(year, 12, 31);
            var startDate = new DateOnly(year, 1, 1);
            var dp = new DatePair(startDate, endDate);
            var filed = new DateOnly(year + 1, 2, 1);

            // Balance sheet
            dataPoints.Add(new DataPoint(dpId++, companyId, "Assets", "ref", dp, 1_000_000_000m, money, filed, subId, 1));
            dataPoints.Add(new DataPoint(dpId++, companyId, "Liabilities", "ref", dp, 400_000_000m, money, filed, subId, 2));
            dataPoints.Add(new DataPoint(dpId++, companyId, "StockholdersEquity", "ref", dp, 600_000_000m, money, filed, subId, 3));
            dataPoints.Add(new DataPoint(dpId++, companyId, "LongTermDebt", "ref", dp, 200_000_000m, money, filed, subId, 6));
            dataPoints.Add(new DataPoint(dpId++, companyId, "RetainedEarningsAccumulatedDeficit", "ref", dp, 300_000_000m + (i * 50_000_000m), money, filed, subId, 7));
            dataPoints.Add(new DataPoint(dpId++, companyId, "CommonStockSharesOutstanding", "ref", dp, 100_000_000m, SharesUnit, filed, subId, 8));
            dataPoints.Add(new DataPoint(dpId++, companyId, "LiabilitiesAndStockholdersEquity", "ref", dp, 1_000_000_000m, money, filed, subId, 20));

            // Income statement
            dataPoints.Add(new DataPoint(dpId++, companyId, "NetIncomeLoss", "ref", dp, 150_000_000m, money, filed, subId, 9));
            dataPoints.Add(new DataPoint(dpId++, companyId, "Revenues", "ref", dp, 500_000_000m + (i * 20_000_000m), money, filed, subId, 13));
            dataPoints.Add(new DataPoint(dpId++, companyId, "GrossProfit", "ref", dp, 250_000_000m, money, filed, subId, 15));
            dataPoints.Add(new DataPoint(dpId++, companyId, "OperatingIncomeLoss", "ref", dp, 180_000_000m, money, filed, subId, 16));
            dataPoints.Add(new DataPoint(dpId++, companyId, "InterestExpense", "ref", dp, 20_000_000m, money, filed, subId, 17));

            // Cash flow
            dataPoints.Add(new DataPoint(dpId++, companyId, "CashCashEquivalentsRestrictedCashAndRestrictedCashEquivalentsPeriodIncreaseDecreaseIncludingExchangeRateEffect",
                "ref", dp, 120_000_000m, money, filed, subId, 10));
            dataPoints.Add(new DataPoint(dpId++, companyId, "PaymentsToAcquirePropertyPlantAndEquipment", "ref", dp, 30_000_000m, money, filed, subId, 11));
            dataPoints.Add(new DataPoint(dpId++, companyId, "DepreciationDepletionAndAmortization", "ref", dp, 40_000_000m, money, filed, subId, 12));
            dataPoints.Add(new DataPoint(dpId++, companyId, "PaymentsOfDividends", "ref", dp, 25_000_000m, money, filed, subId, 18));
            dataPoints.Add(new DataPoint(dpId++, companyId, "PaymentsForRepurchaseOfCommonStock", "ref", dp, 50_000_000m, money, filed, subId, 19));

            subId++;
        }

        await _dbm.BulkInsertSubmissions(submissions, _ct);
        await _dbm.BulkInsertDataPoints(dataPoints, _ct);
    }

    private async Task SeedPrices(string ticker, string exchange, decimal close) {
        await _dbm.BulkInsertPrices([
            new PriceRow(1, 0, ticker, exchange, ticker.ToLowerInvariant() + ".us",
                new DateOnly(2024, 12, 19), close - 2m, close + 1m, close - 3m, close, 10_000_000),
        ], _ct);
    }

    [Fact]
    public async Task ComputeAllMoatScores_UsesPrimaryRankedTicker() {
        // H5: JPM (SEC rank 11) over its note AMJB (rank 9292).
        await SeedTaxonomyConcepts();
        await SeedCompanyWithMoatData(1, 19617, "JPMorgan Chase", "AMJB", "NYSE", 8);
        await _dbm.BulkInsertCompanyTickers([
            new CompanyTicker(1, "AMJB", "NYSE", null, 9292),
            new CompanyTicker(1, "JPM", "NYSE", null, 11),
        ], _ct);
        await SeedPrices("AMJB", "NYSE", 32m);
        await SeedPrices("JPM", "NYSE", 300m);

        var service = new MoatScoringService(_dbm);
        Result<IReadOnlyCollection<CompanyMoatScoreSummary>> batch = await service.ComputeAllMoatScores(_ct);
        Result<MoatScoringResult> single = await service.ComputeScore(1, _ct);

        CompanyMoatScoreSummary score = Assert.Single(batch.Value!);
        Assert.Equal("JPM", score.Ticker);
        Assert.Equal(300m, score.PricePerShare);
        Assert.Equal(300m, single.Value!.PricePerShare);
    }

    [Fact]
    public async Task ComputeAllMoatScores_SingleCompany_ReturnsScore() {
        await SeedTaxonomyConcepts();
        await SeedCompanyWithMoatData(1, 320193, "Apple Inc", "AAPL", "NASDAQ", 8);
        await SeedPrices("AAPL", "NASDAQ", 250m);

        var service = new MoatScoringService(_dbm);
        Result<IReadOnlyCollection<CompanyMoatScoreSummary>> result = await service.ComputeAllMoatScores(_ct);

        Assert.True(result.IsSuccess);
        CompanyMoatScoreSummary score = Assert.Single(result.Value!);
        Assert.Equal(1UL, score.CompanyId);
        Assert.Equal("320193", score.Cik);
        Assert.Equal("Apple Inc", score.CompanyName);
        Assert.Equal("AAPL", score.Ticker);
        Assert.Equal("NASDAQ", score.Exchange);
        Assert.True(score.OverallScore > 0, "Expected at least some passing checks");
        Assert.Equal(8, score.YearsOfData);
        Assert.Equal(250m, score.PricePerShare);
    }

    [Fact]
    public async Task ComputeAllMoatScores_CompanyWithInsufficientData_ReturnsLowScore() {
        await SeedTaxonomyConcepts();
        await SeedCompanyWithMoatData(1, 320193, "NewCo", "NEW", "NYSE", 1);
        await SeedPrices("NEW", "NYSE", 50m);

        var service = new MoatScoringService(_dbm);
        Result<IReadOnlyCollection<CompanyMoatScoreSummary>> result = await service.ComputeAllMoatScores(_ct);

        Assert.True(result.IsSuccess);
        CompanyMoatScoreSummary score = Assert.Single(result.Value!);
        Assert.Equal(1, score.YearsOfData);
        // History check (>= 7 years) should fail with only 1 year
        Assert.True(score.OverallScore < score.ComputableChecks,
            "Expected some failing checks with insufficient data");
    }

    [Fact]
    public async Task ComputeAllMoatScores_MultipleCompanies_ReturnsAll() {
        await SeedTaxonomyConcepts();
        await SeedCompanyWithMoatData(1, 320193, "Apple Inc", "AAPL", "NASDAQ", 8);
        await SeedCompanyWithMoatData(2, 789019, "Microsoft", "MSFT", "NASDAQ", 5);
        await SeedCompanyWithMoatData(3, 66740, "3M Company", "MMM", "NYSE", 3);
        await SeedPrices("AAPL", "NASDAQ", 250m);
        await SeedPrices("MSFT", "NASDAQ", 430m);
        await SeedPrices("MMM", "NYSE", 120m);

        var service = new MoatScoringService(_dbm);
        Result<IReadOnlyCollection<CompanyMoatScoreSummary>> result = await service.ComputeAllMoatScores(_ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value!.Count);
    }

    [Fact]
    public async Task ComputeAllMoatScoreDetails_MatchesComputeAllMoatScores() {
        await SeedTaxonomyConcepts();
        await SeedCompanyWithMoatData(1, 320193, "Apple Inc", "AAPL", "NASDAQ", 8);
        await SeedCompanyWithMoatData(2, 789019, "Microsoft", "MSFT", "NASDAQ", 5);
        await SeedPrices("AAPL", "NASDAQ", 250m);

        var service = new MoatScoringService(_dbm);
        Result<IReadOnlyCollection<CompanyMoatScoreSummary>> summaries = await service.ComputeAllMoatScores(_ct);
        Result<IReadOnlyCollection<CompanyMoatScoreDetail>> details = await service.ComputeAllMoatScoreDetails(_ct);

        Assert.True(summaries.IsSuccess);
        Assert.True(details.IsSuccess);
        Assert.Equal(summaries.Value!.Count, details.Value!.Count);

        var summaryById = new Dictionary<ulong, CompanyMoatScoreSummary>();
        foreach (CompanyMoatScoreSummary s in summaries.Value)
            summaryById[s.CompanyId] = s;

        foreach (CompanyMoatScoreDetail d in details.Value) {
            CompanyMoatScoreSummary expected = summaryById[d.Summary.CompanyId];
            Assert.Equal(expected with { ComputedAt = d.Summary.ComputedAt }, d.Summary);
            Assert.Equal(13, d.Checks.Count);
            int passes = 0;
            int computable = 0;
            foreach (ScoringCheck check in d.Checks) {
                if (check.Result != ScoringCheckResult.NotAvailable) computable++;
                if (check.Result == ScoringCheckResult.Pass) passes++;
            }
            Assert.Equal(d.Summary.OverallScore, passes);
            Assert.Equal(d.Summary.ComputableChecks, computable);
        }
    }

    #region Financials on the chain net cash flow (E5 retired, E6b) tests

    private const int FINANCING_CONCEPT_ID = 21;

    private async Task SeedSic(ulong companyId, int sicCode) =>
        await _dbm.UpdateCompanySic([new CompanySic(companyId, sicCode, "test")], _ct);

    /// <summary>Adds a financing-activities total to each of the company's seeded 10-K years.</summary>
    private async Task SeedFinancingConcept() =>
        await _dbm.BulkInsertTaxonomyConcepts([
            new ConceptDetailsDTO(FINANCING_CONCEPT_ID, 1, 1, 2, false, "NetCashProvidedByUsedInFinancingActivities", "Financing", ""),
        ], _ct);

    private async Task SeedFinancingTotal(ulong companyId, int numYears, decimal value) {
        var dataPoints = new List<DataPoint>();
        for (int i = 0; i < numYears; i++) {
            int year = 2024 - i;
            var dp = new DatePair(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));
            dataPoints.Add(new DataPoint(companyId * 10000 + 9000 + (ulong)i, companyId,
                "NetCashProvidedByUsedInFinancingActivities", "ref", dp, value, UsdUnit,
                new DateOnly(year + 1, 2, 1), companyId * 1000 + (ulong)i, FINANCING_CONCEPT_ID));
        }
        await _dbm.BulkInsertDataPoints(dataPoints, _ct);
    }

    // Chains: NCF = 120M + 50M buybacks = 170M; ROE CF = (170 + 25) / 600 per year. The financing
    // total (+25M) no longer enters a bank's NCF (E5 retired, E6b), so bank and maker match.
    private static readonly decimal ChainRoeCf = 100m * (195_000_000m * 8) / (600_000_000m * 8);

    [Fact]
    public async Task Moat_Batch_WhenABankHasAFinancingTotal_KeepsTheChainNcf() {
        await SeedTaxonomyConcepts();
        await SeedCompanyWithMoatData(1, 111, "Bank", "BANK", "NYSE", 8);
        await SeedCompanyWithMoatData(2, 222, "Maker", "MAKE", "NYSE", 8);
        await SeedFinancingConcept();
        await SeedFinancingTotal(1, 8, 25_000_000m);
        await SeedFinancingTotal(2, 8, 25_000_000m);
        await SeedSic(1, 6021);
        await SeedSic(2, 3571);

        var service = new MoatScoringService(_dbm);
        Result<IReadOnlyCollection<CompanyMoatScoreSummary>> result = await service.ComputeAllMoatScores(_ct);

        Assert.True(result.IsSuccess);
        var byId = new Dictionary<ulong, CompanyMoatScoreSummary>();
        foreach (CompanyMoatScoreSummary s in result.Value!)
            byId[s.CompanyId] = s;
        Assert.Equal(ChainRoeCf, byId[1].AverageRoeCF);
        Assert.Equal(ChainRoeCf, byId[2].AverageRoeCF);
    }

    [Fact]
    public async Task Moat_Single_WhenABankHasAFinancingTotal_KeepsTheChainNcf() {
        await SeedTaxonomyConcepts();
        await SeedCompanyWithMoatData(1, 111, "Bank", "BANK", "NYSE", 8);
        await SeedFinancingConcept();
        await SeedFinancingTotal(1, 8, 25_000_000m);
        await SeedSic(1, 6021);

        var service = new MoatScoringService(_dbm);
        Result<MoatScoringResult> result = await service.ComputeScore(1, _ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(ChainRoeCf, result.Value!.Metrics.AverageRoeCF);
    }

    #endregion

    #region The core's eight-year window and FX (E7)

    private static readonly DataPointUnit CadUnit = new(3, "CAD");

    private static Dictionary<ulong, CompanyMoatScoreSummary> ById(IReadOnlyCollection<CompanyMoatScoreSummary> summaries) {
        var byId = new Dictionary<ulong, CompanyMoatScoreSummary>();
        foreach (CompanyMoatScoreSummary summary in summaries)
            byId[summary.CompanyId] = summary;
        return byId;
    }

    [Fact]
    public async Task Moat_Batch_WhenNine10Ks_ScoresTheNewestEightYears() {
        await SeedTaxonomyConcepts();
        await SeedCompanyWithMoatData(1, 111, "Nine", "NINE", "NYSE", 9);
        await SeedCompanyWithMoatData(2, 222, "Four", "FOUR", "NYSE", 4);

        var service = new MoatScoringService(_dbm);
        Result<IReadOnlyCollection<CompanyMoatScoreSummary>> result = await service.ComputeAllMoatScores(_ct);

        Assert.True(result.IsSuccess, result.ErrorMessage);
        Dictionary<ulong, CompanyMoatScoreSummary> byId = ById(result.Value!);
        Assert.Equal(ScoringCoreRunner.MoatWindowYears, byId[1].YearsOfData);
        Assert.Equal(4, byId[2].YearsOfData);
    }

    [Fact]
    public async Task Moat_Single_WhenNine10Ks_ShowsOnlyTheEightWindowYears() {
        await SeedTaxonomyConcepts();
        await SeedCompanyWithMoatData(1, 111, "Nine", "NINE", "NYSE", 9);

        var service = new MoatScoringService(_dbm);
        Result<MoatScoringResult> result = await service.ComputeScore(1, _ct);

        Assert.True(result.IsSuccess, result.ErrorMessage);
        Assert.Equal(8, result.Value!.YearsOfData);
        Assert.Equal(8, result.Value.TrendData.Count);
        Assert.Equal(2017, result.Value.TrendData[0].Year);
        Assert.Equal(2024, result.Value.TrendData[7].Year);
        Assert.False(result.Value.RawDataByYear.ContainsKey(2016));
        // The oldest window year's ROE has the 2016 sheet as its opening equity
        Assert.NotNull(result.Value.TrendData[0].RoeOePct);
    }

    [Fact]
    public async Task Moat_Batch_WhenScored_LoadsTheRatesOnce() {
        await SeedTaxonomyConcepts();
        await SeedCompanyWithMoatData(1, 111, "One", "ONE", "NYSE", 8);
        await SeedCompanyWithMoatData(2, 222, "Two", "TWO", "NYSE", 8);
        var reader = new FakeFxRateReader([]);

        var service = new MoatScoringService(_dbm, null, reader);
        Result<IReadOnlyCollection<CompanyMoatScoreSummary>> result = await service.ComputeAllMoatScores(_ct);

        Assert.True(result.IsSuccess, result.ErrorMessage);
        Assert.Equal(1, reader.Loads);
    }

    [Fact]
    public async Task Moat_Batch_WhenTheRateReadFails_FailsTheRun() {
        await SeedTaxonomyConcepts();
        await SeedCompanyWithMoatData(1, 111, "One", "ONE", "NYSE", 8);

        var service = new MoatScoringService(_dbm, null, new FakeFxRateReader([], fails: true));
        Result<IReadOnlyCollection<CompanyMoatScoreSummary>> result = await service.ComputeAllMoatScores(_ct);

        Assert.True(result.IsFailure);
        Assert.Contains("FX", result.ErrorMessage);
    }

    [Fact]
    public async Task Moat_Single_WhenTheRateReadFails_FailsTheRequest() {
        await SeedTaxonomyConcepts();
        await SeedCompanyWithMoatData(1, 111, "One", "ONE", "NYSE", 8);

        var service = new MoatScoringService(_dbm, null, new FakeFxRateReader([], fails: true));
        Result<MoatScoringResult> result = await service.ComputeScore(1, _ct);

        Assert.True(result.IsFailure);
        Assert.Contains("FX", result.ErrorMessage);
    }

    [Fact]
    public async Task Moat_Batch_WhenACadFilerHasARate_ConvertsTheEstimatedReturn() {
        await SeedTaxonomyConcepts();
        await SeedCompanyWithMoatData(1, 111, "Canadian", "CDN", "NYSE", 8, CadUnit);
        await SeedCompanyWithMoatData(2, 222, "American", "USA", "NYSE", 8);
        await SeedPrices("CDN", "NYSE", 50m);
        await SeedPrices("USA", "NYSE", 50m);

        var service = new MoatScoringService(_dbm, null, new FakeFxRateReader(new Dictionary<string, decimal> { ["CAD"] = 0.72m }));
        Result<IReadOnlyCollection<CompanyMoatScoreSummary>> result = await service.ComputeAllMoatScores(_ct);

        Assert.True(result.IsSuccess, result.ErrorMessage);
        Dictionary<ulong, CompanyMoatScoreSummary> byId = ById(result.Value!);
        Assert.NotNull(byId[2].EstimatedReturnOE);
        Assert.Equal(byId[2].EstimatedReturnOE!.Value * 0.72m, byId[1].EstimatedReturnOE!.Value, 10);
        Assert.Equal(byId[2].AverageRoeOE, byId[1].AverageRoeOE); // ratios need no rate
    }

    [Fact]
    public async Task Moat_Batch_WhenACadFilerHasNoRate_LeavesTheEstimatedReturnNotAvailable() {
        await SeedTaxonomyConcepts();
        await SeedCompanyWithMoatData(1, 111, "Canadian", "CDN", "NYSE", 8, CadUnit);
        await SeedPrices("CDN", "NYSE", 50m);

        var service = new MoatScoringService(_dbm, null, new FakeFxRateReader([]));
        Result<IReadOnlyCollection<CompanyMoatScoreDetail>> result = await service.ComputeAllMoatScoreDetails(_ct);

        Assert.True(result.IsSuccess, result.ErrorMessage);
        CompanyMoatScoreDetail cad = Assert.Single(result.Value!);
        Assert.Null(cad.Summary.EstimatedReturnOE);
        foreach (ScoringCheck check in cad.Checks) {
            if (check.CheckNumber is 12 or 13)
                Assert.Equal(ScoringCheckResult.NotAvailable, check.Result);
        }
    }

    #endregion
}
