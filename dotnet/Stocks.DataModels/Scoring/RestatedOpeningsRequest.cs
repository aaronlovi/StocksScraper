namespace Stocks.DataModels.Scoring;

/// <summary>What the restated-openings fetch reads (Q-35).</summary>
/// <param name="SicCodes">Only companies with one of these SIC codes (the insurers).</param>
/// <param name="ScoringConceptNames">
/// The scoring fetch's concepts: a 10-K counts, as in that fetch, when it has any of them, so both fetches see the
/// same 10-K dates.
/// </param>
/// <param name="RestatedConceptNames">The balance-sheet concepts to read at the opening date.</param>
/// <param name="YearLimit">The newest 10-Ks per company, as in the scoring fetch.</param>
/// <param name="OpeningMinDays">The fewest days from the opening to the 10-K's report date (the core's opening rule).</param>
/// <param name="OpeningMaxDays">The most days from the opening to the 10-K's report date.</param>
public record RestatedOpeningsRequest(
    int[] SicCodes,
    string[] ScoringConceptNames,
    string[] RestatedConceptNames,
    int YearLimit,
    int OpeningMinDays,
    int OpeningMaxDays);
