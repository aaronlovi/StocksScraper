using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EDGARScraper.Services;
using InnoAndLogic.Scoring.Data.Fx;
using Microsoft.Extensions.Logging.Abstractions;
using Stocks.Shared;
using Stocks.Shared.Models;
using CoreErrorCodes = InnoAndLogic.Scoring.Rules.Common.ErrorCodes;
using CoreResult = InnoAndLogic.Scoring.Rules.Common.Result<int>;
using CoreRowsResult = InnoAndLogic.Scoring.Rules.Common.Result<System.Collections.Generic.IReadOnlyList<InnoAndLogic.Scoring.Data.Fx.FxRateRow>>;

namespace Stocks.EDGARScraper.Tests;

/// <summary>The <c>--fetch-fx-rates</c> and <c>--backfill-fx-rates</c> commands (Shared Scoring LLD 14.2, E2).</summary>
public class FxRatesCommandTests {
    private static readonly DateOnly Today = new(2026, 11, 29);

    #region Parse

    [Fact]
    public void Parse_WhenFetchHasNoOptions_CoversTheLast31DaysForTheDefaultCurrencies() {
        Result<FxRatesCommandArgs> parsed = FxRatesCommand.Parse(new[] { "--fetch-fx-rates" }, FxRatesCommandKind.Fetch, Today);

        Assert.True(parsed.IsSuccess, parsed.ErrorMessage);
        Assert.Equal(new DateOnly(2026, 10, 29), parsed.Value!.Start);
        Assert.Equal(Today, parsed.Value.End);
        Assert.Equal(FxRateRefresher.DefaultCurrencies, parsed.Value.Currencies);
        Assert.False(parsed.Value.DryRun);
    }

    [Fact]
    public void Parse_WhenBackfillHasNoOptions_StartsAtTheCoreBackfillStart() {
        Result<FxRatesCommandArgs> parsed = FxRatesCommand.Parse(new[] { "--backfill-fx-rates" }, FxRatesCommandKind.Backfill, Today);

        Assert.True(parsed.IsSuccess, parsed.ErrorMessage);
        Assert.Equal(FxRateRefresher.BackfillStart, parsed.Value!.Start);
        Assert.Equal(new DateOnly(2021, 9, 1), parsed.Value.Start);
        Assert.Equal(Today, parsed.Value.End);
    }

    [Fact]
    public void Parse_WhenGivenARangeCurrenciesAndDryRun_UsesThem() {
        string[] args = { "--backfill-fx-rates", "--from", "2024-01-01", "--to", "2024-03-31", "--currencies", "usd, EUR,usd", "--dry-run" };

        Result<FxRatesCommandArgs> parsed = FxRatesCommand.Parse(args, FxRatesCommandKind.Backfill, Today);

        Assert.True(parsed.IsSuccess, parsed.ErrorMessage);
        Assert.Equal(new DateOnly(2024, 1, 1), parsed.Value!.Start);
        Assert.Equal(new DateOnly(2024, 3, 31), parsed.Value.End);
        Assert.Equal(new[] { "USD", "EUR" }, parsed.Value.Currencies);
        Assert.True(parsed.Value.DryRun);
    }

    [Theory]
    [InlineData("--from", "2024-13-01")]
    [InlineData("--from", "01/02/2024")]
    [InlineData("--to", "yesterday")]
    public void Parse_WhenADateIsMalformed_Fails(string option, string value) {
        Result<FxRatesCommandArgs> parsed = FxRatesCommand.Parse(new[] { "--fetch-fx-rates", option, value }, FxRatesCommandKind.Fetch, Today);

        Assert.True(parsed.IsFailure);
        Assert.Equal(ErrorCodes.ValidationError, parsed.ErrorCode);
    }

    [Fact]
    public void Parse_WhenFromIsAfterTo_Fails() {
        string[] args = { "--fetch-fx-rates", "--from", "2024-03-02", "--to", "2024-03-01" };

        Result<FxRatesCommandArgs> parsed = FxRatesCommand.Parse(args, FxRatesCommandKind.Fetch, Today);

        Assert.True(parsed.IsFailure);
        Assert.Contains("after", parsed.ErrorMessage);
    }

    [Theory]
    [InlineData("--from")]
    [InlineData("--to")]
    [InlineData("--currencies")]
    public void Parse_WhenAnOptionHasNoValue_Fails(string option) {
        Result<FxRatesCommandArgs> parsed = FxRatesCommand.Parse(new[] { "--fetch-fx-rates", option }, FxRatesCommandKind.Fetch, Today);

        Assert.True(parsed.IsFailure);
    }

    [Fact]
    public void Parse_WhenAnOptionIsUnknown_Fails() {
        Result<FxRatesCommandArgs> parsed = FxRatesCommand.Parse(new[] { "--fetch-fx-rates", "--execute" }, FxRatesCommandKind.Fetch, Today);

        Assert.True(parsed.IsFailure);
        Assert.Contains("--execute", parsed.ErrorMessage);
    }

    [Theory]
    [InlineData("CAD")]
    [InlineData("US")]
    [InlineData("USD,,EUR")]
    public void Parse_WhenACurrencyIsCadOrNotACode_Fails(string currencies) {
        string[] args = { "--fetch-fx-rates", "--currencies", currencies };

        Result<FxRatesCommandArgs> parsed = FxRatesCommand.Parse(args, FxRatesCommandKind.Fetch, Today);

        Assert.True(parsed.IsFailure);
    }

    #endregion

    #region Run

    [Fact]
    public async Task Run_WhenEveryCurrencyFetches_StoresTheRowsAndReturnsSuccess() {
        var boc = new FakeFetcher(FxSources.BankOfCanada);
        var store = new FakeStore();
        var refresher = new FxRateRefresher(boc, new FakeFetcher(FxSources.Frankfurter), store);
        var args = new FxRatesCommandArgs(new DateOnly(2026, 10, 30), new DateOnly(2026, 10, 30), new[] { "USD", "EUR" }, DryRun: false);

        int exitCode = await FxRatesCommand.Run(refresher, args, NullLogger.Instance, CancellationToken.None);

        Assert.Equal(FxRatesCommand.ExitSuccess, exitCode);
        Assert.Equal(2, store.RowsStored);
    }

    [Fact]
    public async Task Run_WhenACurrencyFailsAtBothSources_StoresTheRestAndReturnsFailure() {
        var boc = new FakeFetcher(FxSources.BankOfCanada, failing: "KRW");
        var frankfurter = new FakeFetcher(FxSources.Frankfurter, failing: "KRW");
        var store = new FakeStore();
        var refresher = new FxRateRefresher(boc, frankfurter, store);
        var args = new FxRatesCommandArgs(new DateOnly(2026, 10, 30), new DateOnly(2026, 10, 30), new[] { "USD", "KRW" }, DryRun: false);

        int exitCode = await FxRatesCommand.Run(refresher, args, NullLogger.Instance, CancellationToken.None);

        Assert.Equal(FxRatesCommand.ExitFailure, exitCode);
        Assert.Equal(1, store.RowsStored);
    }

    [Fact]
    public async Task Run_WhenTheStoreFails_ReturnsFailure() {
        var store = new FakeStore(fails: true);
        var refresher = new FxRateRefresher(new FakeFetcher(FxSources.BankOfCanada), new FakeFetcher(FxSources.Frankfurter), store);
        var args = new FxRatesCommandArgs(new DateOnly(2026, 10, 30), new DateOnly(2026, 10, 30), new[] { "USD" }, DryRun: false);

        int exitCode = await FxRatesCommand.Run(refresher, args, NullLogger.Instance, CancellationToken.None);

        Assert.Equal(FxRatesCommand.ExitFailure, exitCode);
        Assert.Equal(1, store.Calls);
    }

    [Fact]
    public async Task Run_WhenADryRun_StoresNothing() {
        var store = new FakeStore();
        var refresher = new FxRateRefresher(new FakeFetcher(FxSources.BankOfCanada), new FakeFetcher(FxSources.Frankfurter), store);
        var args = new FxRatesCommandArgs(new DateOnly(2026, 10, 30), new DateOnly(2026, 10, 30), new[] { "USD" }, DryRun: true);

        int exitCode = await FxRatesCommand.Run(refresher, args, NullLogger.Instance, CancellationToken.None);

        Assert.Equal(FxRatesCommand.ExitSuccess, exitCode);
        Assert.Equal(0, store.Calls);
    }

    #endregion

    /// <summary>Returns one row per currency on the start date, in the source's direction; fails for one currency.</summary>
    private sealed class FakeFetcher : IFxRateFetcher {
        private readonly string? _failing;

        public FakeFetcher(string source, string? failing = null) {
            Source = source;
            _failing = failing;
        }

        public string Source { get; }

        public Task<CoreRowsResult> Fetch(IReadOnlyList<string> currencies, DateOnly start, DateOnly end, CancellationToken ct) {
            var rows = new List<FxRateRow>();
            foreach (string currency in currencies) {
                if (currency == _failing)
                    return Task.FromResult(CoreRowsResult.Failure(CoreErrorCodes.FetchFailed, $"no series for {currency}"));
                rows.Add(Source == FxSources.BankOfCanada
                    ? new FxRateRow(start, currency, FxSources.PivotCurrency, 1.4m, Source)
                    : new FxRateRow(start, FxSources.PivotCurrency, currency, 0.7m, Source));
            }
            return Task.FromResult(CoreRowsResult.Success(rows));
        }
    }

    private sealed class FakeStore : IFxRateStore {
        private readonly bool _fails;

        public FakeStore(bool fails = false) => _fails = fails;

        public int Calls { get; private set; }

        public int RowsStored { get; private set; }

        public Task<CoreResult> Upsert(IReadOnlyList<FxRateRow> rows, CancellationToken ct) {
            Calls++;
            if (_fails)
                return Task.FromResult(CoreResult.Failure(CoreErrorCodes.FxUnavailable, "the database is down"));
            RowsStored += rows.Count;
            return Task.FromResult(CoreResult.Success(rows.Count));
        }
    }
}
