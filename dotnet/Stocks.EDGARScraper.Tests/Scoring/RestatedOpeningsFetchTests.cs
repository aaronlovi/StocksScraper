using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Stocks.DataModels;
using Stocks.DataModels.Enums;
using Stocks.DataModels.Scoring;
using Stocks.Persistence.Database;
using Stocks.Persistence.Database.DTO.Taxonomies;
using Stocks.Persistence.Database.Statements;
using Stocks.Shared;

namespace Stocks.EDGARScraper.Tests.Scoring;

/// <summary>The restated-openings fetch (Q-35, the LDTI flag): the SQL's filters and the in-memory selection.</summary>
public class RestatedOpeningsFetchTests {
    private const ulong Insurer = 1;
    private const ulong Bank = 2;
    private const int LifeInsuranceSic = 6311;
    private const int BankSic = 6022;
    private static readonly DateOnly Fy2022 = new(2022, 12, 31);
    private static readonly DateOnly Fy2023 = new(2023, 12, 31);
    private static readonly DataPointUnit Usd = new(1, "USD");
    private static readonly DataPointUnit Eur = new(2, "EUR");

    private static readonly RestatedOpeningsRequest Request = new(
        SicCodes: [LifeInsuranceSic],
        ScoringConceptNames: ["NetIncomeLoss", "StockholdersEquity"],
        RestatedConceptNames: ["StockholdersEquity", "AccumulatedOtherComprehensiveIncomeLossNetOfTax"],
        YearLimit: 6,
        OpeningMinDays: 330,
        OpeningMaxDays: 400);

    private readonly DbmInMemoryService _dbm = new();
    private readonly CancellationToken _ct = CancellationToken.None;
    private ulong _nextDataPointId = 1000;

    // --- SQL ---

    [Fact]
    public void BuildSql_WhenRead_ReadsOnlyInstantFactsAtThePreviousTenKsDate() {
        string sql = GetRestatedOpeningsStmt.BuildSql(hasAsOfCutoff: false, hasCompanyFilter: false);

        Assert.Contains("c.sic_code = ANY(@sic_codes)", sql);
        Assert.Contains("LAG(report_date) OVER (PARTITION BY company_id ORDER BY report_date)", sql);
        Assert.Contains("dp.start_date = dp.end_date", sql);
        Assert.Contains("dp.end_date = p.opening_date", sql);
        Assert.Contains("p.report_date - p.opening_date BETWEEN @opening_min_days AND @opening_max_days", sql);
        Assert.Contains("p.rn <= @year_limit", sql);
    }

    [Fact]
    public void BuildSql_WhenNoAsOfDateOrCompany_HasNeitherFilter() {
        string sql = GetRestatedOpeningsStmt.BuildSql(hasAsOfCutoff: false, hasCompanyFilter: false);

        Assert.DoesNotContain("@as_of_cutoff", sql);
        Assert.DoesNotContain("@company_id", sql);
    }

    [Fact]
    public void BuildSql_WhenAsOfDateAndCompany_FiltersBoth() {
        string sql = GetRestatedOpeningsStmt.BuildSql(hasAsOfCutoff: true, hasCompanyFilter: true);

        Assert.Contains("s.acceptance_datetime < @as_of_cutoff AND s.report_date <= @as_of_date", sql);
        Assert.Contains("s.company_id = @company_id", sql);
    }

    // --- In-memory selection ---

    [Fact]
    public async Task GetRestatedOpenings_WhenTheLaterTenKRestatesTheOpening_ReturnsTheRestatedFact() {
        await SeedInsurerWithTwoTenKs();

        RestatedOpeningValue value = Assert.Single(await Fetch(asOfDate: null, companyId: null));

        Assert.Equal(Insurer, value.CompanyId);
        Assert.Equal(Fy2023, value.ReportDate);
        Assert.Equal(Fy2022, value.OpeningDate);
        Assert.Equal("StockholdersEquity", value.ConceptName);
        Assert.Equal(950m, value.Value);
        Assert.Equal("usd", value.Unit);
    }

    [Fact]
    public async Task GetRestatedOpenings_WhenTheCompanyIsNotAnInsurer_ReturnsNothing() {
        await SeedInsurerWithTwoTenKs();
        await SeedTwoTenKs(Bank, BankSic, subIds: [300, 301]);

        IReadOnlyCollection<RestatedOpeningValue> values = await Fetch(asOfDate: null, companyId: Bank);

        Assert.Empty(values);
    }

    [Fact]
    public async Task GetRestatedOpenings_WhenThePreviousTenKIsTooFarBack_ReturnsNothing() {
        await SeedConcepts();
        await SeedCompany(Insurer, LifeInsuranceSic);
        await _dbm.BulkInsertSubmissions([
            TenK(100, Insurer, new DateOnly(2022, 6, 30), new DateTime(2022, 8, 1)),
            TenK(101, Insurer, Fy2023, new DateTime(2024, 2, 20)),
        ], _ct);
        await _dbm.BulkInsertDataPoints([
            Instant(Insurer, 100, "StockholdersEquity", new DateOnly(2022, 6, 30), 1_000m),
            Instant(Insurer, 101, "StockholdersEquity", new DateOnly(2022, 6, 30), 950m),
        ], _ct);

        Assert.Empty(await Fetch(asOfDate: null, companyId: null));
    }

    [Fact]
    public async Task GetRestatedOpenings_WhenTheFactIsADuration_IgnoresIt() {
        await SeedInsurerWithTwoTenKs();
        await _dbm.BulkInsertDataPoints([
            new DataPoint(_nextDataPointId++, Insurer, "AccumulatedOtherComprehensiveIncomeLossNetOfTax", "ref",
                new DatePair(new DateOnly(2022, 1, 1), Fy2022), 5m, Usd, new DateOnly(2024, 2, 20), 101, 3),
        ], _ct);

        RestatedOpeningValue value = Assert.Single(await Fetch(asOfDate: null, companyId: null));

        Assert.Equal("StockholdersEquity", value.ConceptName);
    }

    [Fact]
    public async Task GetRestatedOpenings_WhenTheRestatingTenKIsNotYetPublic_ReturnsNothing() {
        await SeedInsurerWithTwoTenKs();

        Assert.Empty(await Fetch(asOfDate: new DateOnly(2024, 1, 31), companyId: null));
        Assert.Single(await Fetch(asOfDate: new DateOnly(2024, 2, 29), companyId: null));
    }

    [Fact]
    public async Task GetRestatedOpenings_WhenTwoUnits_PrefersUsd() {
        await SeedInsurerWithTwoTenKs();
        await _dbm.BulkInsertDataPoints([
            new DataPoint(_nextDataPointId++, Insurer, "StockholdersEquity", "ref",
                new DatePair(Fy2022, Fy2022), 870m, Eur, new DateOnly(2024, 2, 20), 101, 2),
        ], _ct);

        RestatedOpeningValue value = Assert.Single(await Fetch(asOfDate: null, companyId: null));

        Assert.Equal(950m, value.Value);
    }

    [Fact]
    public async Task GetRestatedOpenings_WhenACompanyIsGiven_ReturnsOnlyItsFacts() {
        await SeedInsurerWithTwoTenKs();
        await SeedTwoTenKs(3, LifeInsuranceSic, subIds: [400, 401]);

        IReadOnlyCollection<RestatedOpeningValue> values = await Fetch(asOfDate: null, companyId: 3);

        Assert.Equal(3ul, Assert.Single(values).CompanyId);
    }

    // --- Helpers ---

    private async Task<IReadOnlyCollection<RestatedOpeningValue>> Fetch(DateOnly? asOfDate, ulong? companyId) {
        Result<IReadOnlyCollection<RestatedOpeningValue>> result =
            await _dbm.GetRestatedOpenings(Request, asOfDate, companyId, _ct);
        Assert.True(result.IsSuccess);
        return result.Value!;
    }

    private async Task SeedInsurerWithTwoTenKs() => await SeedTwoTenKs(Insurer, LifeInsuranceSic, subIds: [100, 101]);

    // Two 10-Ks a year apart; the later one reports its own equity (1,100) and the prior year end restated (950, first 1,000)
    private async Task SeedTwoTenKs(ulong companyId, int sic, ulong[] subIds) {
        await SeedConcepts();
        await SeedCompany(companyId, sic);
        await _dbm.BulkInsertSubmissions([
            TenK(subIds[0], companyId, Fy2022, new DateTime(2023, 2, 20)),
            TenK(subIds[1], companyId, Fy2023, new DateTime(2024, 2, 20)),
        ], _ct);
        await _dbm.BulkInsertDataPoints([
            Instant(companyId, subIds[0], "StockholdersEquity", Fy2022, 1_000m),
            Instant(companyId, subIds[1], "StockholdersEquity", Fy2023, 1_100m),
            Instant(companyId, subIds[1], "StockholdersEquity", Fy2022, 950m),
        ], _ct);
    }

    private bool _conceptsSeeded;

    private async Task SeedConcepts() {
        if (_conceptsSeeded)
            return;
        _conceptsSeeded = true;
        await _dbm.BulkInsertTaxonomyConcepts([
            new ConceptDetailsDTO(1, 1, 1, 1, false, "NetIncomeLoss", "Net income", "Net income or loss"),
            new ConceptDetailsDTO(2, 1, 1, 1, false, "StockholdersEquity", "Equity", "Stockholders' equity"),
            new ConceptDetailsDTO(3, 1, 1, 1, false, "AccumulatedOtherComprehensiveIncomeLossNetOfTax", "AOCI", "AOCI"),
        ], _ct);
    }

    private async Task SeedCompany(ulong companyId, int sic) {
        await _dbm.BulkInsertCompanies([new Company(companyId, 1000 + companyId, "EDGAR")], _ct);
        await _dbm.UpdateCompanySic([new CompanySic(companyId, sic, null)], _ct);
    }

    private static Submission TenK(ulong id, ulong companyId, DateOnly reportDate, DateTime accepted) =>
        new(id, companyId, $"ref-{id}", FilingType.TenK, FilingCategory.Annual, reportDate, accepted);

    private DataPoint Instant(ulong companyId, ulong subId, string concept, DateOnly date, decimal value) =>
        new(_nextDataPointId++, companyId, concept, "ref", new DatePair(date, date), value, Usd,
            new DateOnly(2024, 2, 20), subId, concept == "StockholdersEquity" ? 2 : 3);
}
