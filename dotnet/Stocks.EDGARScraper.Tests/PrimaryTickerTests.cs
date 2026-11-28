using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using EDGARScraper.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Stocks.DataModels;
using Stocks.DataModels.Scoring;
using Stocks.Persistence.Database;
using Stocks.Persistence.Services;
using Stocks.Shared;

namespace Stocks.EDGARScraper.Tests;

/// <summary>
/// H5: a company with several tickers is scored on its primary listing. SEC's company_tickers.json
/// lists each company's primary ticker first (JPM before its note AMJB), so the import keeps that
/// position as the rank, tickers are read in rank order, and the scorers take the first ticker
/// with a price for the scoring date (SEC lists TDSPRV, which has no prices, before TDS).
/// </summary>
public class PrimaryTickerTests : IDisposable {
    private readonly DbmInMemoryService _dbm = new();
    private readonly CancellationToken _ct = CancellationToken.None;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "primary-ticker-" + Guid.NewGuid().ToString("N"));

    public PrimaryTickerTests() => Directory.CreateDirectory(_dir);

    public void Dispose() {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, true);
        GC.SuppressFinalize(this);
    }

    private string WriteTickersJson() {
        string path = Path.Combine(_dir, "company_tickers.json");
        File.WriteAllText(path, """
            {"0":{"cik_str":19617,"ticker":"JPM","title":"JPMORGAN CHASE & CO"},
             "1":{"cik_str":320193,"ticker":"AAPL","title":"Apple Inc."},
             "2":{"cik_str":19617,"ticker":"AMJB","title":"JPMORGAN CHASE & CO"}}
            """);
        return path;
    }

    [Fact]
    public void Parser_KeepsFilePositionAsRank() {
        List<SecTickerMapping> mappings = SecTickerJsonParser.LoadBaseMappings(
            WriteTickersJson(), new Dictionary<ulong, string>(), new Dictionary<string, string>());

        Assert.Equal(3, mappings.Count);
        Assert.Equal(("JPM", 0), (mappings[0].Ticker, mappings[0].Rank));
        Assert.Equal(("AAPL", 1), (mappings[1].Ticker, mappings[1].Rank));
        Assert.Equal(("AMJB", 2), (mappings[2].Ticker, mappings[2].Rank));
    }

    [Fact]
    public async Task Importer_StoresRank_AndTickersComeBackPrimaryFirst() {
        _ = WriteTickersJson();
        _ = await _dbm.BulkInsertCompanies([new Company(1, 19617, "EDGAR"), new Company(2, 320193, "EDGAR")], _ct);

        var importer = new SecTickerMappingsImporter(_dbm, NullLogger.Instance);
        Result result = await importer.ImportAsync(_dir, 100, _ct);
        Assert.True(result.IsSuccess);

        Result<IReadOnlyCollection<CompanyTicker>> jpm = await _dbm.GetCompanyTickersByCompanyId(1, _ct);
        var list = new List<CompanyTicker>(jpm.Value!);
        Assert.Equal("JPM", list[0].Ticker);
        Assert.Equal(0, list[0].SecRank);
        Assert.Equal("AMJB", list[1].Ticker);
        Assert.Equal(2, list[1].SecRank);
    }

    [Fact]
    public async Task TickersAreOrderedByRank_NullRankLast_ThenTicker() {
        _ = await _dbm.BulkInsertCompanies([new Company(1, 19617, "EDGAR"), new Company(2, 1, "EDGAR")], _ct);
        _ = await _dbm.BulkInsertCompanyTickers([
            new CompanyTicker(1, "AMJB", "NYSE", null, 9292),
            new CompanyTicker(1, "JPM-PC", "NYSE", null, null),
            new CompanyTicker(1, "JPM", "NYSE", null, 11),
            new CompanyTicker(2, "ZZZ", "NYSE", null, null),
            new CompanyTicker(2, "AAA", "NYSE", null, null),
        ], _ct);

        Result<IReadOnlyCollection<CompanyTicker>> all = await _dbm.GetAllCompanyTickers(_ct);
        var tickers = new List<string>();
        foreach (CompanyTicker t in all.Value!)
            tickers.Add(t.Ticker);
        Assert.Equal(["JPM", "AMJB", "JPM-PC", "AAA", "ZZZ"], tickers);

        Result<IReadOnlyCollection<CompanyTicker>> one = await _dbm.GetCompanyTickersByCompanyId(1, _ct);
        var oneTickers = new List<string>();
        foreach (CompanyTicker t in one.Value!)
            oneTickers.Add(t.Ticker);
        Assert.Equal(["JPM", "AMJB", "JPM-PC"], oneTickers);
    }

    [Fact]
    public void SelectTicker_TakesFirstRankedTickerWithAPrice() {
        var tickers = new List<CompanyTicker> {
            new(1, "JPM", "NYSE", null, 11), new(1, "AMJB", "NYSE", null, 9292),
            new(2, "TDSPRV", "NYSE", null, 6978), new(2, "TDS", "NYSE", null, 7702),
            new(3, "XYZ", "NYSE", null, 5), new(3, "XYZ-P", "NYSE", null, 6),
        };
        var prices = new Dictionary<string, LatestPrice>(StringComparer.OrdinalIgnoreCase) {
            ["AMJB"] = new LatestPrice("AMJB", 32.49m, new DateOnly(2026, 11, 20)),
            ["JPM"] = new LatestPrice("JPM", 300m, new DateOnly(2026, 11, 20)),
            ["TDS"] = new LatestPrice("TDS", 40m, new DateOnly(2026, 11, 20)),
        };

        Dictionary<ulong, CompanyTicker> selected = ScoringService.SelectTickerByCompany(tickers, prices);

        Assert.Equal("JPM", selected[1].Ticker);
        Assert.Equal("TDS", selected[2].Ticker);
        Assert.Equal("XYZ", selected[3].Ticker);
    }
}
