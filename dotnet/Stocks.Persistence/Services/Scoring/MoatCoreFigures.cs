using System;
using System.Collections.Generic;
using InnoAndLogic.Scoring.Data.Fx;
using InnoAndLogic.Scoring.Rules.Aggregation;
using InnoAndLogic.Scoring.Rules.Input;

namespace Stocks.Persistence.Services.Scoring;

/// <summary>
/// What the moat reads from the core's eight-year figures (Shared Scoring LLD 14.2, E7; Q-18): the window, owner
/// earnings and both ROEs. EDGAR's own moat metrics (margins, growth, coverage, capital return, debt) run over
/// <see cref="WindowYearKeys"/>.
/// </summary>
/// <param name="WindowYearKeys">EDGAR's year keys of the core's window years, newest first; its count is the history years.</param>
/// <param name="RoeCashFlow">ROE on NCF plus dividends, in percent; null with too few entering years or an equity sum of 0.</param>
/// <param name="RoeCashFlowSignFail">True when the cash-flow ROE can't pass: an entering year's or the sum's average equity is ≤ 0.</param>
/// <param name="RoeOwnerEarnings">ROE on owner earnings, in percent; null on the same terms.</param>
/// <param name="RoeOwnerEarningsSignFail">True when the owner-earnings ROE can't pass, on the same terms.</param>
/// <param name="RoeCashFlowPctByYear">Each entering year's cash-flow ROE in percent, by year key; a year with average equity ≤ 0 is left out.</param>
/// <param name="RoeOwnerEarningsPctByYear">Each entering year's owner-earnings ROE in percent, by year key, on the same terms.</param>
/// <param name="OwnerEarningsYears">The window years with owner earnings.</param>
/// <param name="PositiveOwnerEarningsYears">Those with owner earnings above 0.</param>
/// <param name="AverageOwnerEarnings">The mean owner earnings over those years, in the reporting currency; null = none.</param>
/// <param name="AverageCapexPurchases">The mean gross capex over the years with owner earnings and a capex figure, in the reporting currency; null = none.</param>
/// <param name="OwnerEarningsToPriceRate">Multiplies a reporting-currency amount into the price currency: 1 for USD filers; null when no rate is available (the estimated return is then N/A).</param>
public sealed record MoatCoreFigures(
    IReadOnlyList<int> WindowYearKeys,
    decimal? RoeCashFlow,
    bool RoeCashFlowSignFail,
    decimal? RoeOwnerEarnings,
    bool RoeOwnerEarningsSignFail,
    IReadOnlyDictionary<int, decimal> RoeCashFlowPctByYear,
    IReadOnlyDictionary<int, decimal> RoeOwnerEarningsPctByYear,
    int OwnerEarningsYears,
    int PositiveOwnerEarningsYears,
    decimal? AverageOwnerEarnings,
    decimal? AverageCapexPurchases,
    decimal? OwnerEarningsToPriceRate) {
    /// <summary>
    /// The moat's view of <paramref name="figures"/>. <paramref name="yearKeys"/> maps each 10-K date to EDGAR's year key
    /// (<see cref="ScoringService.BuildAnnualYearKeys"/> on the same facts); a window year without a key is left out.
    /// <paramref name="rates"/> converts the estimated return for a non-USD filer.
    /// </summary>
    public static MoatCoreFigures From(CompanyFigures figures, IReadOnlyDictionary<DateOnly, int> yearKeys, IFxRateSnapshot? rates) {
        var windowYearKeys = new List<int>(figures.Years.Count);
        int ownerEarningsYears = 0;
        int positiveYears = 0;
        decimal totalCapex = 0m;
        int capexYears = 0;
        foreach (YearFigures year in figures.Years) {
            if (yearKeys.TryGetValue(year.YearEnd, out int key))
                windowYearKeys.Add(key);
            if (year.OwnerEarnings is not decimal ownerEarnings)
                continue;
            ownerEarningsYears++;
            if (ownerEarnings > 0m)
                positiveYears++;
            if (year.CapexPurchases is decimal capex) {
                totalCapex += capex;
                capexYears++;
            }
        }

        decimal? rate = figures.ReportingCurrency == ScoringCoreRunner.PriceCurrency
            ? 1m
            : ScoringCoreRunner.ReportingToPrice(figures.ReportingCurrency, rates)?.Rate;

        return new MoatCoreFigures(
            windowYearKeys,
            figures.RoeCashFlow.Value,
            figures.RoeCashFlow.SignFail,
            figures.RoeOwnerEarnings.Value,
            figures.RoeOwnerEarnings.SignFail,
            PctByYear(figures.RoeCashFlow, yearKeys),
            PctByYear(figures.RoeOwnerEarnings, yearKeys),
            ownerEarningsYears,
            positiveYears,
            figures.AverageOwnerEarnings,
            capexYears > 0 ? totalCapex / capexYears : null,
            rate);
    }

    private static Dictionary<int, decimal> PctByYear(RoeResult roe, IReadOnlyDictionary<DateOnly, int> yearKeys) {
        var byYear = new Dictionary<int, decimal>(roe.Years.Count);
        foreach (RoeYear year in roe.Years) {
            if (year.Pct is decimal pct && yearKeys.TryGetValue(year.YearEnd, out int key))
                byYear[key] = pct;
        }
        return byYear;
    }
}
