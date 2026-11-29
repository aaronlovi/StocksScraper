using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using InnoAndLogic.Scoring.Data.Fx;
using Microsoft.Extensions.Logging;
using Stocks.Shared;
using CoreRefreshResult = InnoAndLogic.Scoring.Rules.Common.Result<InnoAndLogic.Scoring.Data.Fx.FxRefreshReport>;
using CurrencyCode = InnoAndLogic.Scoring.Rules.Common.CurrencyCode;
using EdgarErrorCodes = Stocks.Shared.Models.ErrorCodes;

namespace EDGARScraper.Services;

/// <summary>Which FX command ran; it sets the default start of the range.</summary>
public enum FxRatesCommandKind {
    /// <summary><c>--fetch-fx-rates</c>: the routine fetch, by default the last <see cref="FxRatesCommand.FetchLookbackDays"/> days.</summary>
    Fetch,

    /// <summary><c>--backfill-fx-rates</c>: the history, by default from <see cref="FxRateRefresher.BackfillStart"/>.</summary>
    Backfill,
}

/// <summary>The parsed options of an FX command.</summary>
/// <param name="Start">The first rate date fetched, inclusive.</param>
/// <param name="End">The last rate date fetched, inclusive; not before <paramref name="Start"/>.</param>
/// <param name="Currencies">The currencies fetched against CAD: upper-case ISO 4217 codes, distinct, never CAD.</param>
/// <param name="DryRun">True to fetch and report without storing.</param>
public sealed record FxRatesCommandArgs(DateOnly Start, DateOnly End, IReadOnlyList<string> Currencies, bool DryRun);

/// <summary>
/// The <c>--fetch-fx-rates</c> and <c>--backfill-fx-rates</c> commands (Shared Scoring LLD 14.2, E2): fetch rates
/// against CAD through the core's <see cref="FxRateRefresher"/> into <c>scoring_shared.fx_rates</c>. A stored rate is
/// never restated, so a repeated or overlapping run only adds the missing days.
/// </summary>
public static class FxRatesCommand {
    /// <summary>The routine fetch's default reach back from today: always covers the latest month-end (W-7).</summary>
    public const int FetchLookbackDays = 31;

    /// <summary>Every currency fetched and, unless a dry run, stored.</summary>
    public const int ExitSuccess = 0;

    /// <summary>A currency got no rates from either source, or its rates weren't stored.</summary>
    public const int ExitFailure = 2;

    /// <summary>The options didn't parse; the caller prints the usage.</summary>
    public const int ExitUsage = 4;

    /// <summary>The usage line for both commands.</summary>
    public const string Usage =
        "USAGE: dotnet run --fetch-fx-rates|--backfill-fx-rates [--from <YYYY-MM-DD>] [--to <YYYY-MM-DD>] [--currencies USD,EUR,...] [--dry-run]";

    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// Parses the options after the command in <paramref name="args"/>[0]. Defaults: the range ends
    /// <paramref name="today"/> and starts <see cref="FetchLookbackDays"/> days earlier (fetch) or at
    /// <see cref="FxRateRefresher.BackfillStart"/> (backfill); the currencies are <see cref="FxRateRefresher.DefaultCurrencies"/>.
    /// </summary>
    public static Result<FxRatesCommandArgs> Parse(string[] args, FxRatesCommandKind kind, DateOnly today) {
        DateOnly start = kind == FxRatesCommandKind.Backfill ? FxRateRefresher.BackfillStart : today.AddDays(-FetchLookbackDays);
        DateOnly end = today;
        IReadOnlyList<string> currencies = FxRateRefresher.DefaultCurrencies;
        bool dryRun = false;

        for (int i = 1; i < args.Length; i++) {
            string option = args[i];
            if (option == "--dry-run") {
                dryRun = true;
                continue;
            }
            if (option != "--from" && option != "--to" && option != "--currencies")
                return Invalid($"unknown option '{option}'");
            if (i + 1 >= args.Length)
                return Invalid($"{option} needs a value");
            string value = args[++i];

            if (option == "--currencies") {
                Result<IReadOnlyList<string>> parsedCurrencies = ParseCurrencies(value);
                if (parsedCurrencies.IsFailure)
                    return Result<FxRatesCommandArgs>.Failure(parsedCurrencies);
                currencies = parsedCurrencies.Value!;
                continue;
            }
            if (!DateOnly.TryParseExact(value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
                return Invalid($"{option} '{value}' is not a {DateFormat} date");
            if (option == "--from")
                start = date;
            else
                end = date;
        }

        if (start > end)
            return Invalid($"the start {Iso(start)} is after the end {Iso(end)}");
        return Result<FxRatesCommandArgs>.Success(new FxRatesCommandArgs(start, end, currencies, dryRun));
    }

    /// <summary>Refreshes the rates and logs the report, one line per currency. Returns <see cref="ExitSuccess"/> or <see cref="ExitFailure"/>.</summary>
    public static async Task<int> Run(FxRateRefresher refresher, FxRatesCommandArgs args, ILogger logger, CancellationToken ct) {
        logger.LogInformation("Refreshing FX rates {Start} to {End} for {Currencies}{DryRun}",
            Iso(args.Start), Iso(args.End), string.Join(",", args.Currencies), args.DryRun ? " (dry run, nothing stored)" : "");

        CoreRefreshResult refreshed = await refresher.Refresh(args.Currencies, args.Start, args.End, args.DryRun, ct);
        FxRefreshReport? report = refreshed.Value;
        if (report is not null) {
            foreach (FxCurrencyRefresh currency in report.Currencies) {
                if (currency.Failure is null)
                    logger.LogInformation("FX {Currency}: {Source}, {Fetched} fetched, {Stored} stored",
                        currency.Currency, currency.Source, currency.RowsFetched, currency.RowsStored);
                else
                    logger.LogError("FX {Currency}: {Source}, {Fetched} fetched, {Stored} stored, failed: {Failure}",
                        currency.Currency, currency.Source ?? "no source", currency.RowsFetched, currency.RowsStored, currency.Failure);
            }
            logger.LogInformation("FX rates: {Fetched} fetched, {Stored} stored", report.RowsFetched, report.RowsStored);
        }

        if (refreshed.IsFailure) {
            logger.LogError("FX refresh failed ({ErrorCode}): {Error}", refreshed.ErrorCode, refreshed.ErrorMessage);
            return ExitFailure;
        }
        return ExitSuccess;
    }

    /// <summary>A comma-separated list, trimmed, upper-cased and de-duplicated in order; each a code other than CAD.</summary>
    private static Result<IReadOnlyList<string>> ParseCurrencies(string value) {
        var currencies = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string part in value.Split(',')) {
            string currency = part.Trim().ToUpperInvariant();
            if (!CurrencyCode.IsValid(currency))
                return Result<IReadOnlyList<string>>.Failure(EdgarErrorCodes.ValidationError, $"'{part.Trim()}' is not a currency code");
            if (currency == FxSources.PivotCurrency)
                return Result<IReadOnlyList<string>>.Failure(EdgarErrorCodes.ValidationError, "CAD is the pivot currency; it needs no rate");
            if (seen.Add(currency))
                currencies.Add(currency);
        }
        return Result<IReadOnlyList<string>>.Success(currencies);
    }

    private static string Iso(DateOnly date) => date.ToString(DateFormat, CultureInfo.InvariantCulture);

    private static Result<FxRatesCommandArgs> Invalid(string message) =>
        Result<FxRatesCommandArgs>.Failure(EdgarErrorCodes.ValidationError, message);
}
