using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using InnoAndLogic.Scoring.Data.Fx;
using InnoAndLogic.Scoring.Rules.Input;

namespace Stocks.EDGARScraper.Tests.Scoring;

/// <summary>A reader with fixed rates into USD for the scoring services' tests; counts its loads and can fail.</summary>
internal sealed class FakeFxRateReader : IFxRateReader {
    /// <summary>
    /// The date every fake rate carries: the month end before today, the target of a score computed today (W-7), so
    /// the rate is within the lag whatever day the tests run. A fixed date expired once the calendar moved on.
    /// </summary>
    public static readonly DateOnly RateDate = PreviousMonthEnd(DateOnly.FromDateTime(DateTime.UtcNow));

    private static DateOnly PreviousMonthEnd(DateOnly date) => new DateOnly(date.Year, date.Month, 1).AddDays(-1);

    private readonly Dictionary<string, decimal> _toUsd;
    private readonly bool _fails;

    public FakeFxRateReader(Dictionary<string, decimal> toUsd, bool fails = false) {
        _toUsd = toUsd;
        _fails = fails;
    }

    /// <summary>The snapshot loads asked for.</summary>
    public int Loads { get; private set; }

    /// <summary>The scoring date of the last load; null = none yet.</summary>
    public DateOnly? LastScoringDate { get; private set; }

    public Task<InnoAndLogic.Scoring.Rules.Common.Result<FxConversion?>> GetScoringRate(
        string from, string to, DateOnly scoringDate, CancellationToken ct) => throw new NotSupportedException();

    public Task<InnoAndLogic.Scoring.Rules.Common.Result<IFxRateSnapshot>> LoadForScoringDate(
        IReadOnlyList<string> currencies, DateOnly scoringDate, CancellationToken ct) {
        Loads++;
        LastScoringDate = scoringDate;
        if (_fails)
            return Task.FromResult(InnoAndLogic.Scoring.Rules.Common.Result<IFxRateSnapshot>.Failure(
                InnoAndLogic.Scoring.Rules.Common.ErrorCodes.FxUnavailable, "the database is down"));
        return Task.FromResult(InnoAndLogic.Scoring.Rules.Common.Result<IFxRateSnapshot>.Success(new Snapshot(_toUsd)));
    }

    private sealed class Snapshot(Dictionary<string, decimal> toUsd) : IFxRateSnapshot {
        public DateOnly Target => RateDate;

        public FxConversion? Get(string from, string to) =>
            to == "USD" && toUsd.TryGetValue(from, out decimal rate) ? new FxConversion(rate, RateDate, "boc") : null;
    }
}
