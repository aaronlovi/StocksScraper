using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Stocks.DataModels;
using Stocks.DataModels.Scoring;
using Stocks.Persistence.Database;
using Stocks.Shared;
using Stocks.Shared.Models;
using CheckCatalog = InnoAndLogic.Scoring.Rules.Evaluation.CheckCatalog;
using CheckDefinition = InnoAndLogic.Scoring.Rules.Evaluation.CheckDefinition;
using CheckOutcome = InnoAndLogic.Scoring.Rules.Common.CheckOutcome;
using DecodedScore = InnoAndLogic.Scoring.Rules.Evaluation.DecodedScore;
using DecodeResult = InnoAndLogic.Scoring.Rules.Common.Result<InnoAndLogic.Scoring.Rules.Evaluation.DecodedScore>;
using EvaluationRules = InnoAndLogic.Scoring.Rules.Options.EvaluationRules;
using ScoreEncoding = InnoAndLogic.Scoring.Rules.Evaluation.ScoreEncoding;

namespace Stocks.Persistence.Services;

/// <summary>
/// Turns a list of held tickers into buy/sell/hold recommendations against the stored value
/// scores: buy or hold only when every check passes (all 16 on the shared core's scorecards,
/// Q-19; all 15 on a legacy row). "Now" is the live company_scores table (rebuilt by
/// --compute-all-scores after a data refresh); the baseline for "what changed and why"
/// is the most recent stored snapshot. Reasons list the checks that flipped, read from the
/// stored check results with the core's decoder (a scorecard change is named instead, as its
/// checks don't compare), and each change is attributed to a new filing or a pure price move.
/// </summary>
public sealed class PortfolioAdvisorService {
    private const string TriggerFiling = "filing";
    private const string TriggerPrice = "price";

    // The rules scoring runs with, whose thresholds the catalog shows
    private static readonly EvaluationRules DefaultEvaluationRules = new();

    private readonly IDbmService _dbm;

    public PortfolioAdvisorService(IDbmService dbm) {
        _dbm = dbm;
    }

    public async Task<Result<PortfolioAdvisorReport>> GetRecommendations(
        IReadOnlyCollection<string> tickers, CancellationToken ct) {

        var portfolioTickers = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in tickers) {
            string ticker = raw.Trim().ToUpperInvariant();
            if (ticker.Length == 0 || !seen.Add(ticker))
                continue;
            portfolioTickers.Add(ticker);
        }

        var largePage = new PaginationRequest(1, 50000, 50000);
        Result<PagedResults<CompanyScoreSummary>> scoresResult = await _dbm.GetCompanyScores(
            largePage, ScoresSortBy.OverallScore, SortDirection.Descending, null, ct);
        if (scoresResult.IsFailure || scoresResult.Value is null)
            return Result<PortfolioAdvisorReport>.Failure(ErrorCodes.GenericError, scoresResult.ErrorMessage);

        var currentByTicker = new Dictionary<string, CompanyScoreSummary>(StringComparer.OrdinalIgnoreCase);
        DateTime? scoresComputedAt = null;
        foreach (CompanyScoreSummary s in scoresResult.Value.Items) {
            if (s.Ticker is not null && !currentByTicker.ContainsKey(s.Ticker))
                currentByTicker[s.Ticker] = s;
            if (scoresComputedAt is null || s.ComputedAt > scoresComputedAt)
                scoresComputedAt = s.ComputedAt;
        }

        // Baseline: the most recent stored snapshot (used to explain what changed)
        DateOnly? baselineDate = null;
        var baselineByCompany = new Dictionary<ulong, CompanyScoreSummary>();
        Result<IReadOnlyCollection<DateOnly>> datesResult = await _dbm.GetGrahamScoreSnapshotDates(ct);
        if (datesResult.IsSuccess && datesResult.Value is not null && datesResult.Value.Count > 0) {
            foreach (DateOnly d in datesResult.Value) {
                if (baselineDate is null || d > baselineDate)
                    baselineDate = d;
            }
            Result<PagedResults<CompanyScoreSummary>> baselineResult = await _dbm.GetGrahamScoreSnapshots(
                baselineDate!.Value, largePage, null, ct);
            if (baselineResult.IsSuccess && baselineResult.Value is not null) {
                foreach (CompanyScoreSummary s in baselineResult.Value.Items)
                    baselineByCompany[s.CompanyId] = s;
            }
        }

        var sells = new List<PortfolioRecommendation>();
        var holds = new List<PortfolioRecommendation>();
        var buys = new List<PortfolioRecommendation>();
        var unknowns = new List<PortfolioRecommendation>();

        foreach (string ticker in portfolioTickers) {
            if (!currentByTicker.TryGetValue(ticker, out CompanyScoreSummary? current)) {
                unknowns.Add(new PortfolioRecommendation(
                    ticker, 0, "0", null, "unknown", null, null, null, null, null,
                    ["No Graham score found for this ticker. Check the symbol, or the company may lack sufficient filing data."]));
                continue;
            }

            CompanyScoreSummary? baseline = baselineByCompany.TryGetValue(current.CompanyId, out CompanyScoreSummary? b) ? b : null;

            if (IsPerfect(current)) {
                var reasons = new List<string>();
                if (baseline is not null && !IsPerfect(baseline)) {
                    reasons.Add($"Recovered to {PerfectText(current)} since {baselineDate} (was {ScoreText(baseline)}).");
                    reasons.AddRange(DescribeChanges(baseline, current));
                } else if (baseline is not null) {
                    reasons.Add($"Still passing every check: {PerfectText(current)} (was {PerfectText(baseline)} as of {baselineDate}).");
                    reasons.AddRange(DescribeChanges(baseline, current));
                } else {
                    reasons.Add($"Currently {PerfectText(current)}.");
                }
                holds.Add(MakeRecommendation(ticker, current, "hold", ResolveTrigger(baseline, current), reasons));
            } else {
                var reasons = new List<string>();
                if (baseline is not null && IsPerfect(baseline))
                    reasons.Add($"Dropped from {PerfectText(baseline)} (as of {baselineDate}) to {ScoreText(current)}.");
                else if (baseline is not null)
                    reasons.Add($"Scores {ScoreText(current)} (was {ScoreText(baseline)} as of {baselineDate}).");
                else
                    reasons.Add($"Scores {ScoreText(current)}.");

                if (baseline is not null) {
                    string? scorecardChange = DescribeScorecardChange(baseline, current);
                    if (scorecardChange is not null)
                        reasons.Add(scorecardChange);
                }
                List<string> flipped = baseline is not null ? DescribeFlippedChecks(baseline, current) : [];
                if (flipped.Count > 0)
                    reasons.AddRange(flipped);
                else
                    reasons.AddRange(DescribeFailingChecks(current));

                sells.Add(MakeRecommendation(ticker, current, "sell", ResolveTrigger(baseline, current), reasons));
            }
        }

        // Buy candidates: every current company passing every check, not already in the portfolio
        var buyRows = new List<CompanyScoreSummary>();
        foreach (CompanyScoreSummary s in scoresResult.Value.Items) {
            if (!IsPerfect(s) || s.Ticker is null || seen.Contains(s.Ticker))
                continue;
            buyRows.Add(s);
        }
        buyRows.Sort((a, b) => string.Compare(a.Ticker, b.Ticker, StringComparison.OrdinalIgnoreCase));

        foreach (CompanyScoreSummary current in buyRows) {
            CompanyScoreSummary? baseline = baselineByCompany.TryGetValue(current.CompanyId, out CompanyScoreSummary? b) ? b : null;
            var reasons = new List<string>();
            if (baseline is null) {
                reasons.Add($"Scores {PerfectText(current)}. Not present in the baseline snapshot (new to the scored universe).");
            } else if (IsPerfect(baseline)) {
                reasons.Add($"Already {PerfectText(baseline)} at the {baselineDate} baseline — an established qualifier, not a fresh signal.");
                reasons.AddRange(DescribeChanges(baseline, current));
            } else {
                reasons.Add($"Newly qualified: was {ScoreText(baseline)} as of {baselineDate}.");
                reasons.AddRange(DescribeChanges(baseline, current));
            }
            buys.Add(MakeRecommendation(current.Ticker!, current, "buy", ResolveTrigger(baseline, current), reasons));
        }

        sells.Sort((a, b) => string.Compare(a.Ticker, b.Ticker, StringComparison.OrdinalIgnoreCase));
        holds.Sort((a, b) => string.Compare(a.Ticker, b.Ticker, StringComparison.OrdinalIgnoreCase));

        return Result<PortfolioAdvisorReport>.Success(new PortfolioAdvisorReport(
            scoresComputedAt, baselineDate, sells, buys, holds, unknowns));
    }

    /// <summary>The row's stored check string, decoded by the core; null when missing or unreadable.</summary>
    private static DecodedScore? Decode(CompanyScoreSummary s) {
        DecodeResult decoded = ScoreEncoding.Decode(s.CheckResults);
        return decoded.IsSuccess ? decoded.Value : null;
    }

    /// <summary>
    /// Buy or hold: every check passes, 16 on the core's scorecards (Q-19) and 15 on a legacy row.
    /// A row without stored checks (before V021) uses its counts on the legacy 15.
    /// </summary>
    private static bool IsPerfect(CompanyScoreSummary s) {
        DecodedScore? checks = Decode(s);
        if (checks is null)
            return s.OverallScore == ScoreEncoding.LegacyCheckCount && s.ComputableChecks == ScoreEncoding.LegacyCheckCount;
        foreach (CheckOutcome outcome in checks.Outcomes) {
            if (outcome != CheckOutcome.Pass)
                return false;
        }
        return true;
    }

    /// <summary>A perfect score on the row's own scorecard, such as "16/16".</summary>
    private static string PerfectText(CompanyScoreSummary s) {
        int checkCount = Decode(s)?.Outcomes.Count ?? ScoreEncoding.LegacyCheckCount;
        return $"{checkCount}/{checkCount}";
    }

    private static string ScoreText(CompanyScoreSummary s) => $"{s.OverallScore}/{s.ComputableChecks}";

    private static PortfolioRecommendation MakeRecommendation(
        string ticker, CompanyScoreSummary s, string action, string? trigger, List<string> reasons) =>
        new(ticker.ToUpperInvariant(), s.CompanyId, s.Cik, s.CompanyName, action,
            s.OverallScore, s.ComputableChecks, s.PricePerShare, s.PriceDate, trigger, reasons);

    /// <summary>Both rows decode on the same scorecard and form, so their checks compare number by number.</summary>
    private static bool AreComparable(DecodedScore before, DecodedScore after) =>
        before.Scorecard == after.Scorecard && before.IsLegacy == after.IsLegacy;

    private static string DescribeScorecard(DecodedScore checks) =>
        checks.IsLegacy
            ? $"the legacy {ScoreEncoding.LegacyCheckCount} checks"
            : $"the {ScoreEncoding.CheckCount}-check {checks.Scorecard.ToString().ToLowerInvariant()} scorecard";

    /// <summary>
    /// A check's name and pass condition from the core's catalog, such as "Debt to equity (&lt; 0.5)"; a legacy row's
    /// check is "Check 13", as the catalog describes only the core's scorecards.
    /// </summary>
    private static string CheckLabel(DecodedScore checks, int number) {
        if (checks.IsLegacy)
            return $"Check {number}";
        CheckDefinition check = CheckCatalog.For(checks.Scorecard, DefaultEvaluationRules)[number - 1];
        return $"{check.Name} ({check.Threshold})";
    }

    /// <summary>The scorecard change between the rows, or null when both decode alike or either has no stored checks.</summary>
    private static string? DescribeScorecardChange(CompanyScoreSummary baseline, CompanyScoreSummary current) {
        DecodedScore? before = Decode(baseline);
        DecodedScore? after = Decode(current);
        if (before is null || after is null || AreComparable(before, after))
            return null;
        return $"The scorecard changed from {DescribeScorecard(before)} to {DescribeScorecard(after)}; checks are not compared.";
    }

    /// <summary>Each check whose outcome differs; empty unless both rows decode on the same scorecard.</summary>
    private static List<string> DescribeFlippedChecks(CompanyScoreSummary baseline, CompanyScoreSummary current) {
        var reasons = new List<string>();
        DecodedScore? before = Decode(baseline);
        DecodedScore? after = Decode(current);
        if (before is null || after is null || !AreComparable(before, after))
            return reasons;

        for (int i = 0; i < after.Outcomes.Count; i++) {
            CheckOutcome afterOutcome = after.Outcomes[i];
            if (before.Outcomes[i] == afterOutcome)
                continue;
            string direction = afterOutcome switch {
                CheckOutcome.Pass => "now PASSES",
                CheckOutcome.Fail => "now FAILS",
                _ => "is no longer computable",
            };
            reasons.Add($"{CheckLabel(after, i + 1)} {direction}.");
        }
        return reasons;
    }

    /// <summary>The scorecard change, if any, then the flipped checks.</summary>
    private static List<string> DescribeChanges(CompanyScoreSummary baseline, CompanyScoreSummary current) {
        var reasons = new List<string>();
        string? scorecardChange = DescribeScorecardChange(baseline, current);
        if (scorecardChange is not null)
            reasons.Add(scorecardChange);
        reasons.AddRange(DescribeFlippedChecks(baseline, current));
        return reasons;
    }

    /// <summary>The checks failing now, then those that can't be computed.</summary>
    private static List<string> DescribeFailingChecks(CompanyScoreSummary current) {
        var reasons = new List<string>();
        DecodedScore? checks = Decode(current);
        if (checks is null) {
            reasons.Add("Check results are not stored for this score; see the company's scoring page.");
            return reasons;
        }
        var notComputable = new List<string>();
        for (int i = 0; i < checks.Outcomes.Count; i++) {
            if (checks.Outcomes[i] == CheckOutcome.Fail)
                reasons.Add($"{CheckLabel(checks, i + 1)} FAILS.");
            else if (checks.Outcomes[i] == CheckOutcome.NotAvailable)
                notComputable.Add($"{CheckLabel(checks, i + 1)} can't be computed.");
        }
        reasons.AddRange(notComputable);
        return reasons;
    }

    private static string? ResolveTrigger(CompanyScoreSummary? baseline, CompanyScoreSummary current) {
        if (baseline is null)
            return null;

        bool unchanged = baseline.YearsOfData == current.YearsOfData
            && baseline.BookValue == current.BookValue
            && baseline.DebtToEquityRatio == current.DebtToEquityRatio
            && baseline.AverageNetCashFlow == current.AverageNetCashFlow
            && baseline.AverageOwnerEarnings == current.AverageOwnerEarnings
            && baseline.AdjustedRetainedEarnings == current.AdjustedRetainedEarnings
            && baseline.AverageRoeCF == current.AverageRoeCF
            && baseline.AverageRoeOE == current.AverageRoeOE
            && baseline.SharesOutstanding == current.SharesOutstanding;

        return unchanged ? TriggerPrice : TriggerFiling;
    }
}
