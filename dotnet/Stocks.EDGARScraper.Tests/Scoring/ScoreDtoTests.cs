using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Stocks.DataModels;
using Stocks.DataModels.Scoring;
using Stocks.Persistence.Database;
using Stocks.Persistence.Database.Statements;
using Stocks.Shared;
using Scorecard = InnoAndLogic.Scoring.Rules.Common.Scorecard;

namespace Stocks.EDGARScraper.Tests.Scoring;

/// <summary>E11a: the stored score row's scorecard and shared fields as the list reads them.</summary>
public class ScoreDtoTests {
    private static CompanyScoreSummary MakeRow(string? checkResults, SharedScoreFields? shared = null) =>
        new(1, "49938", "Co", "CO", "NYSE", 15, 16, 5,
            null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
            DateTime.UtcNow, checkResults, Shared: shared);

    [Theory]
    [InlineData("OPPPPPPPPPPPPPPPP", Scorecard.Ordinary)]
    [InlineData("BPPPPPPPPPPPPPPPF", Scorecard.Bank)]
    [InlineData("LPPPPPPPPPPPPPPPN", Scorecard.Lender)]
    [InlineData("IPPPPPPPPPPPPPPPP", Scorecard.Insurer)]
    [InlineData("VPPPPPPPPPPPPPPPP", Scorecard.Investment)]
    public void Scorecard_WhenTheRowHasTheCoresLetters_IsTheScorecardUsed(string checkResults, Scorecard expected) {
        Assert.Equal(expected, MakeRow(checkResults).Scorecard);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("PPPPPPPPPPPPPPP")]   // legacy 15 letters: before the core
    [InlineData("XPPPPPPPPPPPPPPPP")] // unknown scorecard letter
    [InlineData("OPP")]
    public void Scorecard_WhenTheRowIsLegacyMissingOrMalformed_IsNull(string? checkResults) {
        Assert.Null(MakeRow(checkResults).Scorecard);
    }

    [Fact]
    public void ListSql_WhenBuilt_SelectsTheSharedColumnsButNotTheFinancialFigures() {
        string sql = GetCompanyScoresStmt.BuildSql(ScoresSortBy.OverallScore, SortDirection.Descending, null);

        Assert.Contains("is_stale, fx_missing, reporting_currency, fx_rate, fx_rate_date, fx_rate_source", sql);
        Assert.DoesNotContain("financial_figures", sql);
    }

    [Fact]
    public async Task InMemoryList_WhenARowCarriesSharedFields_ReturnsThem() {
        var dbm = new DbmInMemoryService();
        var shared = new SharedScoreFields(null, IsStale: true, FxMissing: false, "CAD", 0.72m, new DateOnly(2026, 10, 30), "boc");
        _ = await dbm.BulkInsertCompanyScores([MakeRow("BPPPPPPPPPPPPPPPP", shared)], CancellationToken.None);

        Result<PagedResults<CompanyScoreSummary>> listed = await dbm.GetCompanyScores(
            new PaginationRequest(1, 10), ScoresSortBy.OverallScore, SortDirection.Descending, null, CancellationToken.None);

        CompanyScoreSummary row = Assert.Single(listed.Value!.Items);
        Assert.Equal(shared, row.Shared);
        Assert.Equal(Scorecard.Bank, row.Scorecard);
    }

    [Fact]
    public void Serialize_WhenTheRowHasAScorecard_WritesItByNameAsScorecardName() {
        string json = JsonSerializer.Serialize(MakeRow("BPPPPPPPPPPPPPPPP"), new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.Contains("\"scorecardName\":\"Bank\"", json);
    }

    [Fact]
    public void ListSql_WhenFilteredByScorecard_ComparesTheStoredLetter() {
        var filter = new ScoresFilter(null, null, null, Scorecard: Scorecard.Bank);

        string sql = GetCompanyScoresStmt.BuildSql(ScoresSortBy.OverallScore, SortDirection.Descending, filter);

        Assert.Contains("left(s.check_results, 1) = @scorecard_letter", sql);
    }

    [Theory]
    [InlineData(Scorecard.Ordinary)]
    [InlineData(Scorecard.Bank)]
    [InlineData(Scorecard.Lender)]
    [InlineData(Scorecard.Insurer)]
    [InlineData(Scorecard.Investment)]
    public void ScorecardLetter_WhenGivenAScorecard_IsTheCoresEncodingLetter(Scorecard scorecard) {
        var outcomes = new InnoAndLogic.Scoring.Rules.Common.CheckOutcome[16];
        string encoded = InnoAndLogic.Scoring.Rules.Evaluation.ScoreEncoding.Encode(scorecard, outcomes);

        Assert.Equal(encoded[..1], ScorecardFilterSql.Letter(scorecard));
    }

    [Fact]
    public async Task InMemoryList_WhenFilteredByScorecard_KeepsOnlyThatScorecard() {
        var dbm = new DbmInMemoryService();
        _ = await dbm.BulkInsertCompanyScores([
            MakeRow("BPPPPPPPPPPPPPPPP"),
            MakeRow("OPPPPPPPPPPPPPPPP") with { CompanyId = 2 },
            MakeRow("PPPPPPPPPPPPPPP") with { CompanyId = 3 },
        ], CancellationToken.None);

        Result<PagedResults<CompanyScoreSummary>> listed = await dbm.GetCompanyScores(new PaginationRequest(1, 10),
            ScoresSortBy.OverallScore, SortDirection.Descending, new ScoresFilter(null, null, null, Scorecard: Scorecard.Bank),
            CancellationToken.None);

        Assert.Equal(1UL, Assert.Single(listed.Value!.Items).CompanyId);
    }
}
