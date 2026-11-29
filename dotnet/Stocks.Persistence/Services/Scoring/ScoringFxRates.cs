using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using InnoAndLogic.Scoring.Data.Fx;
using Microsoft.Extensions.Logging;
using Stocks.Shared;
using Stocks.Shared.Models;

namespace Stocks.Persistence.Services.Scoring;

/// <summary>The FX rates a scoring run reads (Shared Scoring LLD 10.2, W-7): one snapshot per scoring date.</summary>
public static class ScoringFxRates {
    /// <summary>The rate currencies: USD (the price currency) and every other currency fetched (HLD 6.2).</summary>
    private static readonly IReadOnlyList<string> RateCurrencies = FxRateRefresher.DefaultCurrencies;

    /// <summary>
    /// The rates for <paramref name="scoringDate"/> in one read: every currency the core's fetchers keep against CAD,
    /// crossed to USD by the snapshot. Null without a <paramref name="reader"/> (scoring then runs without rates). A
    /// failed read is an error, not a missing rate.
    /// </summary>
    public static async Task<Result<IFxRateSnapshot?>> Load(
        IFxRateReader? reader, DateOnly scoringDate, ILogger? logger, CancellationToken ct) {
        if (reader is null)
            return Result<IFxRateSnapshot?>.Success(null);
        InnoAndLogic.Scoring.Rules.Common.Result<IFxRateSnapshot> snapshot =
            await reader.LoadForScoringDate(RateCurrencies, scoringDate, ct);
        string date = scoringDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (snapshot.IsFailure)
            return Result<IFxRateSnapshot?>.Failure(ErrorCodes.GenericError, $"FX rates for {date} unavailable: {snapshot.ErrorMessage}");
        logger?.LogInformation("FX rates loaded for scoring date {ScoringDate} (month-end {Target})",
            date, snapshot.Value!.Target.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        return Result<IFxRateSnapshot?>.Success(snapshot.Value);
    }
}
