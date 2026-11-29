using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Stocks.DataModels.Scoring;
using Stocks.Persistence.Database;
using Stocks.Persistence.Database.Migrations;
using Stocks.Persistence.Database.Statements;

namespace Stocks.EDGARScraper.Tests.Scoring;

/// <summary>The score tables' columns for the shared core's results (Shared Scoring LLD 14.2, E8).</summary>
public class SharedScoringStorageTests {
    private const string MigrationResource = "Stocks.Persistence.Database.Migrations.V025__AddSharedScoringColumns.sql";

    private static readonly string[] NewColumns = [
        "financial_figures", "is_stale", "fx_missing", "reporting_currency", "fx_rate", "fx_rate_date", "fx_rate_source",
    ];

    private static string ReadMigration() {
        Assembly assembly = typeof(DbMigrations).Assembly;
        using Stream? stream = assembly.GetManifestResourceStream(MigrationResource);
        Assert.NotNull(stream);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string CopyCommandOf(object statement) {
        MethodInfo method = statement.GetType().GetMethod("GetCopyCommand", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (string)method.Invoke(statement, null)!;
    }

    [Theory]
    [InlineData("company_scores")]
    [InlineData("graham_score_snapshots")]
    public void Migration_WhenRead_WidensCheckResultsAndAddsEachColumn(string table) {
        string sql = ReadMigration();

        Assert.Contains($"ALTER TABLE {table} ALTER COLUMN check_results TYPE varchar(17);", sql);
        Assert.Contains($"ALTER TABLE {table} ADD COLUMN financial_figures jsonb;", sql);
        Assert.Contains($"ALTER TABLE {table} ADD COLUMN is_stale boolean;", sql);
        Assert.Contains($"ALTER TABLE {table} ADD COLUMN fx_missing boolean;", sql);
        Assert.Contains($"ALTER TABLE {table} ADD COLUMN reporting_currency char(3);", sql);
        Assert.Contains($"ALTER TABLE {table} ADD COLUMN fx_rate decimal;", sql);
        Assert.Contains($"ALTER TABLE {table} ADD COLUMN fx_rate_date date;", sql);
        Assert.Contains($"ALTER TABLE {table} ADD COLUMN fx_rate_source varchar(64);", sql);
        foreach (string column in NewColumns)
            Assert.Contains($"COMMENT ON COLUMN {table}.{column} IS", sql);
        Assert.Contains($"COMMENT ON COLUMN {table}.check_results IS", sql);
    }

    [Theory]
    [InlineData("overall_score")]
    [InlineData("computable_checks")]
    [InlineData("debt_to_equity_ratio")]
    [InlineData("debt_to_book_ratio")]
    [InlineData("average_net_cash_flow")]
    [InlineData("max_buy_price")]
    public void Migration_WhenRead_RestatesTheStaleCommentsOnBothTables(string column) {
        string sql = ReadMigration();

        Assert.Contains($"COMMENT ON COLUMN graham_score_snapshots.{column} IS", sql);
        Assert.Contains($"COMMENT ON COLUMN company_scores.{column} IS", sql);
        Assert.DoesNotContain("Long-term debt divided by", sql);
        Assert.DoesNotContain("TSX formula", sql);
    }

    [Fact]
    public void Migration_WhenRead_ChangesNoData() {
        string sql = ReadMigration().ToUpperInvariant();

        Assert.DoesNotContain("UPDATE ", sql);
        Assert.DoesNotContain("DELETE ", sql);
        Assert.DoesNotContain("DEFAULT", sql);
    }

    [Fact]
    public void CopyCommands_WhenBuilt_ListTheNewColumnsAfterCheckResults() {
        const string tail = "check_results, financial_figures, is_stale, fx_missing, reporting_currency, fx_rate, fx_rate_date, fx_rate_source)";

        Assert.Contains(tail, CopyCommandOf(new BulkInsertCompanyScoresStmt([])));
        Assert.Contains(tail, CopyCommandOf(new BulkInsertGrahamScoreSnapshotsStmt(new DateOnly(2024, 3, 31), [])));
    }

    [Fact]
    public async Task InMemoryStore_WhenAScoreCarriesSharedFields_KeepsThem() {
        var dbm = new DbmInMemoryService();
        var shared = new SharedScoreFields("{\"Group\":\"Bank\"}", IsStale: true, FxMissing: false, "CAD", 0.72m, new DateOnly(2026, 10, 30), "boc");
        var score = new CompanyScoreSummary(1, "49938", "Imperial Oil", "IMO", "NYSE", 15, 16, 5,
            null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
            DateTime.UtcNow, "O" + new string('P', 16), Shared: shared);

        await dbm.TruncateCompanyScores(CancellationToken.None);
        await dbm.BulkInsertCompanyScores([score], CancellationToken.None);

        IReadOnlyCollection<CompanyScoreSummary> stored = dbm.GetInMemoryData().GetCompanyScores();
        Assert.Equal(shared, Assert.Single(stored).Shared);
    }
}
