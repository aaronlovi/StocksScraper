using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using InnoAndLogic.Scoring.Data.Fx;
using Microsoft.Extensions.Logging;
using Stocks.DataModels;
using Stocks.DataModels.Enums;
using Stocks.DataModels.Scoring;
using Stocks.Persistence.Database;
using Stocks.Persistence.Services.Scoring;
using Stocks.Shared;
using Stocks.Shared.Models;

namespace Stocks.Persistence.Services;

/// <summary>The moat's metrics and the trend chart's points for one company.</summary>
/// <param name="Metrics">Every figure the 13 checks read.</param>
/// <param name="TrendData">One point per window year, oldest first.</param>
public sealed record MoatComputation(MoatDerivedMetrics Metrics, IReadOnlyList<MoatYearMetrics> TrendData);

public class MoatScoringService {
    private readonly IDbmService _dbmService;
    private readonly ILogger? _logger;
    private readonly IFxRateReader? _fxRates;

    /// <param name="dbmService">The database.</param>
    /// <param name="logger">Progress and per-company warnings; null = none.</param>
    /// <param name="fxRates">The shared core's FX rates (E7); null = no rates, so a non-USD filer's estimated return is N/A.</param>
    public MoatScoringService(IDbmService dbmService, ILogger? logger = null, IFxRateReader? fxRates = null) {
        _dbmService = dbmService;
        _logger = logger;
        _fxRates = fxRates;
    }

    // Moat-specific fallback chains
    internal static readonly string[] RevenueChain = [
        "Revenues",
        "RevenueFromContractWithCustomerExcludingAssessedTax",
        "SalesRevenueNet",
        "RevenueFromContractWithCustomerIncludingAssessedTax",
    ];

    internal static readonly string[] CostOfGoodsChain = [
        "CostOfGoodsAndServicesSold",
        "CostOfRevenue",
        "CostOfGoodsSold",
    ];

    internal static readonly string[] GrossProfitChain = [
        "GrossProfit",
    ];

    internal static readonly string[] OperatingIncomeChain = [
        "OperatingIncomeLoss",
    ];

    internal static readonly string[] InterestExpenseChain = [
        "InterestExpense",
        "InterestExpenseDebt",
        "InterestExpenseNonoperating",
    ];

    // Combined concept names: the shared core's inputs (E7) + Moat-specific ones
    internal static readonly string[] MoatConceptNames = BuildMoatConceptNames();

    private static string[] BuildMoatConceptNames() {
        var moatSpecific = new string[] {
            "Revenues",
            "RevenueFromContractWithCustomerExcludingAssessedTax",
            "SalesRevenueNet",
            "RevenueFromContractWithCustomerIncludingAssessedTax",
            "CostOfGoodsAndServicesSold",
            "CostOfRevenue",
            "CostOfGoodsSold",
            "GrossProfit",
            "OperatingIncomeLoss",
            "InterestExpense",
            "InterestExpenseDebt",
            "InterestExpenseNonoperating",
        };

        var combined = new HashSet<string>(SharedScoringInputs.ConceptNames, StringComparer.Ordinal);
        foreach (string concept in moatSpecific)
            combined.Add(concept);
        foreach (string concept in ScoringService.OtherDebtConcepts)
            combined.Add(concept);

        var result = new string[combined.Count];
        combined.CopyTo(result);
        return result;
    }

    /// <summary>
    /// The moat's metrics (E7): owner earnings, both ROEs and the capex ratio from the core's eight-year figures
    /// (<paramref name="core"/>, Q-18); margins, revenue growth, interest coverage, capital return and debt from EDGAR's
    /// own resolvers over <paramref name="annualDataByYear"/>, which holds only the core's window years. The estimated
    /// return stays on the average OE (V2 is a value-check rule), in the price currency at the core figures' rate.
    /// </summary>
    internal static MoatComputation ComputeMoatDerivedMetrics(
            IReadOnlyDictionary<int, IReadOnlyDictionary<string, decimal>> annualDataByYear,
            IReadOnlyDictionary<string, decimal> mostRecentSnapshot,
            MoatCoreFigures core,
            decimal? pricePerShare,
            long? sharesOutstanding) {

        if (annualDataByYear.Count == 0)
            return new MoatComputation(
                new MoatDerivedMetrics(null, null, null, null, null, null, null, null, null, null, null, null, 0, 0, 0, 0),
                new List<MoatYearMetrics>());

        var sortedYears = new List<int>(annualDataByYear.Keys);
        sortedYears.Sort();

        var trendData = new List<MoatYearMetrics>(sortedYears.Count);

        // Accumulators for averaging
        decimal totalGrossMargin = 0m;
        int yearsWithGrossMargin = 0;
        decimal totalOperatingMargin = 0m;
        int yearsWithOperatingMargin = 0;
        int capitalReturnYears = 0;
        int totalCapitalReturnYears = 0;

        // For Revenue CAGR
        decimal? oldestRevenue = null;
        int oldestRevenueYear = 0;
        decimal? latestRevenue = null;
        int latestRevenueYear = 0;

        // Most recent year interest coverage
        decimal? latestOperatingIncome = null;
        decimal? latestInterestExpense = null;

        foreach (int year in sortedYears) {
            IReadOnlyDictionary<string, decimal> yearData = annualDataByYear[year];

            // Revenue
            decimal? revenue = ScoringService.ResolveField(yearData, RevenueChain, null);

            // Gross profit (direct or derived)
            decimal? grossProfit = ScoringService.ResolveField(yearData, GrossProfitChain, null);
            if (!grossProfit.HasValue && revenue.HasValue) {
                decimal? cogs = ScoringService.ResolveField(yearData, CostOfGoodsChain, null);
                if (cogs.HasValue)
                    grossProfit = revenue.Value - cogs.Value;
            }

            // Gross margin %
            decimal? grossMarginPct = null;
            if (grossProfit.HasValue && revenue.HasValue && revenue.Value != 0m) {
                grossMarginPct = grossProfit.Value / revenue.Value * 100m;
                totalGrossMargin += grossMarginPct.Value;
                yearsWithGrossMargin++;
            }

            // Operating income & margin
            decimal? operatingIncome = ScoringService.ResolveField(yearData, OperatingIncomeChain, null);
            decimal? operatingMarginPct = null;
            if (operatingIncome.HasValue && revenue.HasValue && revenue.Value != 0m) {
                operatingMarginPct = operatingIncome.Value / revenue.Value * 100m;
                totalOperatingMargin += operatingMarginPct.Value;
                yearsWithOperatingMargin++;
            }

            // Track for interest coverage (latest year)
            if (operatingIncome.HasValue) {
                latestOperatingIncome = operatingIncome;
                decimal? interestExp = ScoringService.ResolveField(yearData, InterestExpenseChain, null);
                latestInterestExpense = interestExp;
            }

            // Per-year ROE for the trend chart, from the core: a year with average equity <= 0 has no point
            decimal? roeCfPct = core.RoeCashFlowPctByYear.TryGetValue(year, out decimal cfPct) ? cfPct : null;
            decimal? roeOePct = core.RoeOwnerEarningsPctByYear.TryGetValue(year, out decimal oePct) ? oePct : null;

            // Revenue tracking for CAGR
            if (revenue.HasValue) {
                if (!oldestRevenue.HasValue) {
                    oldestRevenue = revenue.Value;
                    oldestRevenueYear = year;
                }
                latestRevenue = revenue.Value;
                latestRevenueYear = year;
            }

            // Dividends + buybacks for capital return tracking
            decimal dividends = ScoringService.ResolveField(yearData, ScoringService.DividendsChain, 0m)!.Value;
            decimal buybacks = ScoringService.ResolveField(yearData, ScoringService.StockRepurchaseChain, 0m)!.Value;
            totalCapitalReturnYears++;
            if (dividends + buybacks > 0m)
                capitalReturnYears++;

            // Build per-year trend data
            trendData.Add(new MoatYearMetrics(year, grossMarginPct, operatingMarginPct, roeCfPct, roeOePct, revenue));
        }

        // Post-loop computations
        decimal? averageGrossMargin = yearsWithGrossMargin > 0 ? totalGrossMargin / yearsWithGrossMargin : null;
        decimal? averageOperatingMargin = yearsWithOperatingMargin > 0 ? totalOperatingMargin / yearsWithOperatingMargin : null;
        decimal? averageRoeCF = core.RoeCashFlow;
        decimal? averageRoeOE = core.RoeOwnerEarnings;

        // Revenue CAGR
        decimal? revenueCagr = null;
        if (oldestRevenue.HasValue && latestRevenue.HasValue && oldestRevenue.Value > 0m && latestRevenue.Value > 0m) {
            int yearsBetween = latestRevenueYear - oldestRevenueYear;
            if (yearsBetween >= 1) {
                double ratio = (double)(latestRevenue.Value / oldestRevenue.Value);
                double cagrDouble = Math.Pow(ratio, 1.0 / yearsBetween) - 1.0;
                if (double.IsFinite(cagrDouble) && Math.Abs(cagrDouble) < (double)decimal.MaxValue)
                    revenueCagr = (decimal)cagrDouble * 100m;
            }
        }

        // CapEx ratio: mean gross capex (years with OE and a capex figure) / mean OE * 100 (EDGAR review 4.2)
        decimal? averageOwnerEarnings = core.AverageOwnerEarnings;
        decimal? capexRatio = null;
        if (core.AverageCapexPurchases.HasValue && averageOwnerEarnings.HasValue && averageOwnerEarnings.Value != 0m)
            capexRatio = core.AverageCapexPurchases.Value / averageOwnerEarnings.Value * 100m;

        // Interest coverage: operating income / interest expense (most recent year)
        decimal? interestCoverage = null;
        if (latestOperatingIncome.HasValue && latestInterestExpense.HasValue && latestInterestExpense.Value != 0m)
            interestCoverage = latestOperatingIncome.Value / latestInterestExpense.Value;

        // Debt-to-equity from most recent snapshot
        decimal? debt = ScoringService.ResolveTotalDebt(mostRecentSnapshot);
        decimal? snapshotEquity = ScoringService.ResolveEquity(mostRecentSnapshot);
        decimal? debtToEquityRatio = null;
        if (debt.HasValue && snapshotEquity.HasValue && snapshotEquity.Value != 0m)
            debtToEquityRatio = debt.Value / snapshotEquity.Value;

        // Debt-free: no debt concept (long-term chain or the other debt concepts) is
        // non-zero on the latest (10-K-filled) balance sheet.
        bool debtFree = true;
        foreach (string concept in ScoringService.DebtGroupConcepts) {
            if (mostRecentSnapshot.TryGetValue(concept, out decimal debtValue) && debtValue != 0m) {
                debtFree = false;
                break;
            }
        }

        // Market cap
        decimal? marketCap = null;
        if (pricePerShare.HasValue && sharesOutstanding.HasValue)
            marketCap = pricePerShare.Value * sharesOutstanding.Value;

        // Estimated return (OE)
        int mostRecentAnnualYear = sortedYears[sortedYears.Count - 1];
        decimal? currentDividendsPaid = ScoringService.ResolveField(
            annualDataByYear[mostRecentAnnualYear], ScoringService.DividendsChain, 0m);

        // Owner earnings are before dividends: no dividend adjustment. In the price currency; N/A without a rate.
        decimal? estimatedReturnOE = null;
        if (averageOwnerEarnings.HasValue && core.OwnerEarningsToPriceRate.HasValue && marketCap.HasValue && marketCap.Value != 0m)
            estimatedReturnOE = 100m * averageOwnerEarnings.Value * core.OwnerEarningsToPriceRate.Value / marketCap.Value;

        var metrics = new MoatDerivedMetrics(
            averageGrossMargin,
            averageOperatingMargin,
            averageRoeCF,
            averageRoeOE,
            revenueCagr,
            capexRatio,
            interestCoverage,
            debtToEquityRatio,
            estimatedReturnOE,
            currentDividendsPaid,
            marketCap,
            pricePerShare,
            core.PositiveOwnerEarningsYears,
            core.OwnerEarningsYears,
            capitalReturnYears,
            totalCapitalReturnYears,
            snapshotEquity,
            averageOwnerEarnings,
            core.RoeCashFlowSignFail,
            core.RoeOwnerEarningsSignFail,
            debtFree,
            latestOperatingIncome);

        return new MoatComputation(metrics, trendData);
    }

    internal static IReadOnlyList<ScoringCheck> EvaluateMoatChecks(MoatDerivedMetrics metrics, int yearsOfData) {
        var checks = new List<ScoringCheck>(13);

        // Sign rule: a ratio over a non-positive denominator fails its check; the displayed
        // ratio is unchanged. ROE (sum over sum of average equity) fails when the sum, or any
        // year's average equity, is <= 0.
        bool equityNonPositive = metrics.Equity.HasValue && metrics.Equity.Value <= 0m;
        bool ownerEarningsNonPositive = metrics.AverageOwnerEarnings.HasValue && metrics.AverageOwnerEarnings.Value <= 0m;

        // Check 1: High ROE (CF) avg >= 15%
        checks.Add(ScoringService.MakeCheck(1, "High ROE (CF) avg", metrics.AverageRoeCF, ">= 15%",
            metrics.RoeCfHasNonPositiveEquityYear
                ? ScoringCheckResult.Fail
                : metrics.AverageRoeCF.HasValue
                    ? (metrics.AverageRoeCF.Value >= 15m ? ScoringCheckResult.Pass : ScoringCheckResult.Fail)
                    : ScoringCheckResult.NotAvailable));

        // Check 2: High ROE (OE) avg >= 15%
        checks.Add(ScoringService.MakeCheck(2, "High ROE (OE) avg", metrics.AverageRoeOE, ">= 15%",
            metrics.RoeOeHasNonPositiveEquityYear
                ? ScoringCheckResult.Fail
                : metrics.AverageRoeOE.HasValue
                    ? (metrics.AverageRoeOE.Value >= 15m ? ScoringCheckResult.Pass : ScoringCheckResult.Fail)
                    : ScoringCheckResult.NotAvailable));

        // Check 3: Gross margin avg >= 40%
        checks.Add(ScoringService.MakeCheck(3, "Gross margin avg", metrics.AverageGrossMargin, ">= 40%",
            metrics.AverageGrossMargin.HasValue
                ? (metrics.AverageGrossMargin.Value >= 40m ? ScoringCheckResult.Pass : ScoringCheckResult.Fail)
                : ScoringCheckResult.NotAvailable));

        // Check 4: Operating margin avg >= 15%
        checks.Add(ScoringService.MakeCheck(4, "Operating margin avg", metrics.AverageOperatingMargin, ">= 15%",
            metrics.AverageOperatingMargin.HasValue
                ? (metrics.AverageOperatingMargin.Value >= 15m ? ScoringCheckResult.Pass : ScoringCheckResult.Fail)
                : ScoringCheckResult.NotAvailable));

        // Check 5: Revenue growth CAGR > 3%
        checks.Add(ScoringService.MakeCheck(5, "Revenue growth", metrics.RevenueCagr, "> 3%",
            metrics.RevenueCagr.HasValue
                ? (metrics.RevenueCagr.Value > 3m ? ScoringCheckResult.Pass : ScoringCheckResult.Fail)
                : ScoringCheckResult.NotAvailable));

        // Check 6: Positive OE every year (0 failing years)
        int failingOeYears = metrics.TotalOeYears - metrics.PositiveOeYears;
        checks.Add(ScoringService.MakeCheck(6, "Positive OE every year", failingOeYears, "0 failing years",
            metrics.TotalOeYears > 0
                ? (metrics.PositiveOeYears == metrics.TotalOeYears ? ScoringCheckResult.Pass : ScoringCheckResult.Fail)
                : ScoringCheckResult.NotAvailable));

        // Check 7: Low capex ratio < 50%
        checks.Add(ScoringService.MakeCheck(7, "Low capex ratio", metrics.CapexRatio, "< 50%",
            ownerEarningsNonPositive
                ? ScoringCheckResult.Fail
                : metrics.CapexRatio.HasValue
                    ? (metrics.CapexRatio.Value < 50m ? ScoringCheckResult.Pass : ScoringCheckResult.Fail)
                    : ScoringCheckResult.NotAvailable));

        // Check 8: Consistent dividend or buyback >= 75% of years
        decimal? capitalReturnPct = metrics.TotalCapitalReturnYears > 0
            ? (decimal)metrics.CapitalReturnYears / metrics.TotalCapitalReturnYears * 100m
            : null;
        checks.Add(ScoringService.MakeCheck(8, "Consistent dividend/buyback", capitalReturnPct, ">= 75% of years",
            metrics.TotalCapitalReturnYears > 0
                ? (metrics.CapitalReturnYears >= 0.75m * metrics.TotalCapitalReturnYears
                    ? ScoringCheckResult.Pass : ScoringCheckResult.Fail)
                : ScoringCheckResult.NotAvailable));

        // Check 9: Debt-to-equity < 1.0
        checks.Add(ScoringService.MakeCheck(9, "Debt-to-equity", metrics.DebtToEquityRatio, "< 1.0",
            equityNonPositive
                ? ScoringCheckResult.Fail
                : metrics.DebtToEquityRatio.HasValue
                    ? (metrics.DebtToEquityRatio.Value < 1.0m ? ScoringCheckResult.Pass : ScoringCheckResult.Fail)
                    : ScoringCheckResult.NotAvailable));

        // Check 10: Interest coverage > 5x. Without a coverage figure, a debt-free company
        // passes when profitable and fails when not; anything else is unknown.
        ScoringCheckResult coverageResult;
        if (metrics.InterestCoverage.HasValue)
            coverageResult = metrics.InterestCoverage.Value > 5m ? ScoringCheckResult.Pass : ScoringCheckResult.Fail;
        else if (metrics.DebtFree && metrics.LatestOperatingIncome.HasValue)
            coverageResult = metrics.LatestOperatingIncome.Value > 0m ? ScoringCheckResult.Pass : ScoringCheckResult.Fail;
        else
            coverageResult = ScoringCheckResult.NotAvailable;
        checks.Add(ScoringService.MakeCheck(10, "Interest coverage", metrics.InterestCoverage, "> 5x", coverageResult));

        // Check 11: History >= 7 years
        checks.Add(ScoringService.MakeCheck(11, "History", yearsOfData, ">= 7 years",
            yearsOfData >= 7 ? ScoringCheckResult.Pass : ScoringCheckResult.Fail));

        // Check 12: Estimated return (OE) > 3%
        checks.Add(ScoringService.MakeCheck(12, "Est. return (OE) floor", metrics.EstimatedReturnOE, "> 3%",
            metrics.EstimatedReturnOE.HasValue
                ? (metrics.EstimatedReturnOE.Value > 3m ? ScoringCheckResult.Pass : ScoringCheckResult.Fail)
                : ScoringCheckResult.NotAvailable));

        // Check 13: Estimated return (OE) < 40%
        checks.Add(ScoringService.MakeCheck(13, "Est. return (OE) cap", metrics.EstimatedReturnOE, "< 40%",
            metrics.EstimatedReturnOE.HasValue
                ? (metrics.EstimatedReturnOE.Value < 40m ? ScoringCheckResult.Pass : ScoringCheckResult.Fail)
                : ScoringCheckResult.NotAvailable));

        return checks;
    }

    /// <summary>One company's moat score: the window's yearly data, the metrics, the 13 checks and their counts.</summary>
    /// <param name="WindowDataByYear">EDGAR's grouped data for the core's window years, by year key.</param>
    /// <param name="Computation">The metrics and the trend chart's points.</param>
    /// <param name="Scorecard">The 13 checks.</param>
    /// <param name="OverallScore">The checks passed.</param>
    /// <param name="ComputableChecks">The checks not N/A.</param>
    /// <param name="YearsOfData">The window's years (the core's history years).</param>
    /// <param name="SharesOutstanding">The newest report's share count (the market cap's); null = none.</param>
    internal sealed record MoatCompanyScore(
        IReadOnlyDictionary<int, IReadOnlyDictionary<string, decimal>> WindowDataByYear,
        MoatComputation Computation,
        IReadOnlyList<ScoringCheck> Scorecard,
        int OverallScore,
        int ComputableChecks,
        int YearsOfData,
        long? SharesOutstanding);

    /// <summary>
    /// Scores one company's moat (E7): the core's eight-year aggregation, then EDGAR's metrics over the same window
    /// years. A failure is the core's, for the caller to log and count.
    /// </summary>
    internal static InnoAndLogic.Scoring.Rules.Common.Result<MoatCompanyScore> ScoreCompany(
        ulong companyId, IReadOnlyCollection<ScoringConceptValue> values, decimal? pricePerShare, IFxRateSnapshot? rates) {
        ScoringService.GroupedScoringData grouped = ScoringService.GroupAndPartitionData(values);
        long? sharesOutstanding = ScoringService.ResolveSharesOutstanding(grouped.MostRecentSnapshot);
        InnoAndLogic.Scoring.Rules.Common.Result<MoatAggregation> aggregation =
            ScoringCoreRunner.AggregateMoat(companyId, values, sharesOutstanding);
        if (aggregation.IsFailure)
            return InnoAndLogic.Scoring.Rules.Common.Result<MoatCompanyScore>.Failure(aggregation.ErrorCode, aggregation.ErrorMessage);

        MoatCoreFigures core = MoatCoreFigures.From(
            aggregation.Value!.Figures, ScoringService.BuildAnnualYearKeys(values), rates);

        var windowDataByYear = new Dictionary<int, IReadOnlyDictionary<string, decimal>>(core.WindowYearKeys.Count);
        foreach (int year in core.WindowYearKeys) {
            if (grouped.AnnualByYear.TryGetValue(year, out Dictionary<string, decimal>? yearData))
                windowDataByYear[year] = yearData;
        }

        MoatComputation computation = ComputeMoatDerivedMetrics(
            windowDataByYear, grouped.MostRecentSnapshot, core, pricePerShare, sharesOutstanding);
        int yearsOfData = core.WindowYearKeys.Count;
        IReadOnlyList<ScoringCheck> scorecard = EvaluateMoatChecks(computation.Metrics, yearsOfData);

        int overallScore = 0;
        int computableChecks = 0;
        foreach (ScoringCheck check in scorecard) {
            if (check.Result != ScoringCheckResult.NotAvailable) {
                computableChecks++;
                if (check.Result == ScoringCheckResult.Pass)
                    overallScore++;
            }
        }
        return InnoAndLogic.Scoring.Rules.Common.Result<MoatCompanyScore>.Success(new MoatCompanyScore(
            windowDataByYear, computation, scorecard, overallScore, computableChecks, yearsOfData, sharesOutstanding));
    }

    public async Task<Result<MoatScoringResult>> ComputeScore(ulong companyId, CancellationToken ct) {
        // 1. Get raw scoring data points (the 8-year window and its opening sheet)
        Result<IReadOnlyCollection<ScoringConceptValue>> dataResult =
            await _dbmService.GetScoringDataPoints(companyId, MoatConceptNames, SharedScoringInputs.MoatAnnualReportLimit, ct);
        if (dataResult.IsFailure || dataResult.Value is null)
            return Result<MoatScoringResult>.Failure(ErrorCodes.GenericError, "Failed to fetch scoring data points.");

        // 2. Get company info
        Result<Company> companyResult = await _dbmService.GetCompanyById(companyId, ct);
        if (companyResult.IsFailure || companyResult.Value is null)
            return Result<MoatScoringResult>.Failure(ErrorCodes.NotFound, "Company not found.");

        // 3. Get tickers to find price
        Result<IReadOnlyCollection<CompanyTicker>> tickersResult =
            await _dbmService.GetCompanyTickersByCompanyId(companyId, ct);

        // 4. Latest price of the first ticker in SEC rank order that has prices (H5)
        IReadOnlyCollection<CompanyTicker> companyTickers =
            tickersResult.IsSuccess && tickersResult.Value is not null ? tickersResult.Value : [];
        LatestPrice? latestPrice = await ScoringService.LoadLatestPrice(_dbmService, companyTickers, ct);
        decimal? pricePerShare = latestPrice?.Close;
        DateOnly? priceDate = latestPrice?.PriceDate;

        // 5. Today's FX rates, for a non-USD filer's estimated return
        Result<IFxRateSnapshot?> ratesResult = await ScoringFxRates.Load(
            _fxRates, DateOnly.FromDateTime(DateTime.UtcNow), _logger, ct);
        if (ratesResult.IsFailure)
            return Result<MoatScoringResult>.Failure(ratesResult);

        // 6. Score on the core's eight-year window
        InnoAndLogic.Scoring.Rules.Common.Result<MoatCompanyScore> scoreResult =
            ScoreCompany(companyId, dataResult.Value, pricePerShare, ratesResult.Value);
        if (scoreResult.IsFailure)
            return Result<MoatScoringResult>.Failure(
                ErrorCodes.GenericError, $"Moat scoring failed ({scoreResult.ErrorCode}): {scoreResult.ErrorMessage}");
        MoatCompanyScore score = scoreResult.Value!;

        var result = new MoatScoringResult(
            score.WindowDataByYear,
            score.Computation.Metrics,
            score.Scorecard,
            score.Computation.TrendData,
            score.OverallScore,
            score.ComputableChecks,
            score.YearsOfData,
            pricePerShare,
            priceDate,
            score.SharesOutstanding);

        return Result<MoatScoringResult>.Success(result);
    }

    public async Task<Result<IReadOnlyCollection<CompanyMoatScoreSummary>>> ComputeAllMoatScores(CancellationToken ct) {
        Result<IReadOnlyCollection<CompanyMoatScoreDetail>> detailsResult = await ComputeAllMoatScoreDetails(ct);
        if (detailsResult.IsFailure || detailsResult.Value is null)
            return Result<IReadOnlyCollection<CompanyMoatScoreSummary>>.Failure(
                ErrorCodes.GenericError, detailsResult.ErrorMessage);

        var summaries = new List<CompanyMoatScoreSummary>(detailsResult.Value.Count);
        foreach (CompanyMoatScoreDetail detail in detailsResult.Value)
            summaries.Add(detail.Summary);
        return Result<IReadOnlyCollection<CompanyMoatScoreSummary>>.Success(summaries);
    }

    /// <summary>
    /// Computes moat scores for all companies and returns each summary together with its
    /// individual check results. Reads only; nothing is written.
    /// </summary>
    public async Task<Result<IReadOnlyCollection<CompanyMoatScoreDetail>>> ComputeAllMoatScoreDetails(CancellationToken ct) {
        // 1. Fetch all scoring data points (the 8-year window and its opening sheet)
        _logger?.LogInformation("Fetching moat scoring data points...");
        Result<IReadOnlyCollection<BatchScoringConceptValue>> dataResult =
            await _dbmService.GetAllScoringDataPoints(MoatConceptNames, SharedScoringInputs.MoatAnnualReportLimit, ct);
        if (dataResult.IsFailure || dataResult.Value is null)
            return Result<IReadOnlyCollection<CompanyMoatScoreDetail>>.Failure(
                ErrorCodes.GenericError, "Failed to fetch batch scoring data points.");
        _logger?.LogInformation("Fetched {Count} moat scoring data points", dataResult.Value.Count);

        // 2. Fetch latest prices
        _logger?.LogInformation("Fetching latest prices...");
        Result<IReadOnlyCollection<LatestPrice>> pricesResult =
            await _dbmService.GetAllLatestPrices(ct);
        if (pricesResult.IsFailure || pricesResult.Value is null)
            return Result<IReadOnlyCollection<CompanyMoatScoreDetail>>.Failure(
                ErrorCodes.GenericError, "Failed to fetch latest prices.");
        _logger?.LogInformation("Fetched {Count} latest prices", pricesResult.Value.Count);

        // 3. Fetch company tickers
        _logger?.LogInformation("Fetching company tickers...");
        Result<IReadOnlyCollection<CompanyTicker>> tickersResult =
            await _dbmService.GetAllCompanyTickers(ct);
        if (tickersResult.IsFailure || tickersResult.Value is null)
            return Result<IReadOnlyCollection<CompanyMoatScoreDetail>>.Failure(
                ErrorCodes.GenericError, "Failed to fetch company tickers.");
        _logger?.LogInformation("Fetched {Count} company tickers", tickersResult.Value.Count);

        // 4. Fetch company names
        _logger?.LogInformation("Fetching company names...");
        Result<IReadOnlyCollection<CompanyName>> namesResult =
            await _dbmService.GetAllCompanyNames(ct);
        if (namesResult.IsFailure || namesResult.Value is null)
            return Result<IReadOnlyCollection<CompanyMoatScoreDetail>>.Failure(
                ErrorCodes.GenericError, "Failed to fetch company names.");
        _logger?.LogInformation("Fetched {Count} company names", namesResult.Value.Count);

        // 5. Fetch all companies for CIK lookup
        _logger?.LogInformation("Fetching companies...");
        Result<IReadOnlyCollection<Company>> companiesResult =
            await _dbmService.GetAllCompaniesByDataSource("EDGAR", ct);
        if (companiesResult.IsFailure || companiesResult.Value is null)
            return Result<IReadOnlyCollection<CompanyMoatScoreDetail>>.Failure(
                ErrorCodes.GenericError, "Failed to fetch companies.");
        _logger?.LogInformation("Fetched {Count} companies", companiesResult.Value.Count);

        // Build lookups
        var companyLookup = new Dictionary<ulong, Company>();
        foreach (Company c in companiesResult.Value)
            companyLookup[c.CompanyId] = c;

        Dictionary<ulong, string> companyNameLookup = ScoringService.BuildCompanyNameLookup(namesResult.Value, tickersResult.Value);

        var priceByTicker = new Dictionary<string, LatestPrice>(StringComparer.OrdinalIgnoreCase);
        foreach (LatestPrice lp in pricesResult.Value) {
            if (!priceByTicker.ContainsKey(lp.Ticker))
                priceByTicker[lp.Ticker] = lp;
        }

        Dictionary<ulong, CompanyTicker> tickerByCompany =
            ScoringService.SelectTickerByCompany(tickersResult.Value, priceByTicker);

        // 6. Group batch scoring data by company_id
        var dataByCompany = new Dictionary<ulong, List<ScoringConceptValue>>();
        foreach (BatchScoringConceptValue bv in dataResult.Value) {
            if (!dataByCompany.TryGetValue(bv.CompanyId, out List<ScoringConceptValue>? list)) {
                list = new List<ScoringConceptValue>();
                dataByCompany[bv.CompanyId] = list;
            }
            list.Add(new ScoringConceptValue(bv.ConceptName, bv.Value, bv.ReportDate, bv.BalanceTypeId, bv.FilingTypeId, bv.Unit));
        }

        // 7. Today's FX rates, one read for the run
        DateTime now = DateTime.UtcNow;
        Result<IFxRateSnapshot?> ratesResult = await ScoringFxRates.Load(_fxRates, DateOnly.FromDateTime(now), _logger, ct);
        if (ratesResult.IsFailure)
            return Result<IReadOnlyCollection<CompanyMoatScoreDetail>>.Failure(ratesResult);
        IFxRateSnapshot? rates = ratesResult.Value;

        // 8. Compute moat scores for each company
        _logger?.LogInformation("Scoring {Count} companies for moat...", dataByCompany.Count);
        var results = new List<CompanyMoatScoreDetail>(dataByCompany.Count);
        int scored = 0;
        int failed = 0;
        int logInterval = Math.Max(dataByCompany.Count / 10, 1);

        foreach ((ulong companyId, List<ScoringConceptValue> values) in dataByCompany) {
            if (!ScoringService.HasTenK(values))
                continue;

            decimal? pricePerShare = null;
            DateOnly? priceDate = null;
            string? ticker = null;
            string? exchange = null;
            if (tickerByCompany.TryGetValue(companyId, out CompanyTicker? companyTicker)) {
                ticker = companyTicker.Ticker;
                exchange = companyTicker.Exchange;
                if (priceByTicker.TryGetValue(companyTicker.Ticker, out LatestPrice? price)) {
                    pricePerShare = price.Close;
                    priceDate = price.PriceDate;
                }
            }

            InnoAndLogic.Scoring.Rules.Common.Result<MoatCompanyScore> scoreResult =
                ScoreCompany(companyId, values, pricePerShare, rates);
            if (scoreResult.IsFailure) {
                failed++;
                _logger?.LogWarning("Company {CompanyId} not moat-scored ({ErrorCode}): {Error}",
                    companyId, scoreResult.ErrorCode, scoreResult.ErrorMessage);
                continue;
            }
            MoatCompanyScore score = scoreResult.Value!;
            MoatDerivedMetrics metrics = score.Computation.Metrics;

            string cik = "0";
            if (companyLookup.TryGetValue(companyId, out Company? company))
                cik = company.Cik.ToString();

            companyNameLookup.TryGetValue(companyId, out string? companyName);

            results.Add(new CompanyMoatScoreDetail(new CompanyMoatScoreSummary(
                companyId, cik, companyName, ticker, exchange,
                score.OverallScore, score.ComputableChecks, score.YearsOfData,
                metrics.AverageGrossMargin, metrics.AverageOperatingMargin,
                metrics.AverageRoeCF, metrics.AverageRoeOE,
                metrics.EstimatedReturnOE, metrics.RevenueCagr,
                metrics.CapexRatio, metrics.InterestCoverage,
                metrics.DebtToEquityRatio, pricePerShare, priceDate,
                score.SharesOutstanding, now), score.Scorecard));

            scored++;
            if (scored % logInterval == 0)
                _logger?.LogInformation("Moat scored {Scored}/{Total} companies", scored, dataByCompany.Count);
        }

        if (failed > 0)
            _logger?.LogWarning("{Failed} companies not moat-scored by the core", failed);
        _logger?.LogInformation("Finished moat scoring {Count} companies", results.Count);
        return Result<IReadOnlyCollection<CompanyMoatScoreDetail>>.Success(results);
    }
}
