using System;
using System.Collections.Generic;
using Npgsql;
using NpgsqlTypes;
using Stocks.DataModels.Scoring;

namespace Stocks.Persistence.Database.Statements;

/// <summary>
/// The opening (prior year-end) balance-sheet facts as each 10-K restates them in its comparative column (Q-35, the
/// LDTI flag). Of each company's newest 10-Ks, those whose previous 10-K is 330–400 days earlier, the instant facts
/// dated at that previous report date; one row per (company, 10-K date, concept), <c>usd</c> preferred. A 10-K
/// counts, as in <see cref="GetAllScoringDataPointsStmt"/>, when it has any scoring concept, so the dates match.
/// </summary>
internal class GetRestatedOpeningsStmt : QueryDbStmtBase {
    // The as-of cutoff and the 10-K eligibility are the scoring fetch's, so no restatement is seen before it is public
    internal static string BuildSql(bool hasAsOfCutoff, bool hasCompanyFilter) {
        string cutoff = hasAsOfCutoff
            ? " AND s.acceptance_datetime < @as_of_cutoff AND s.report_date <= @as_of_date"
            : string.Empty;
        string company = hasCompanyFilter ? " AND s.company_id = @company_id" : string.Empty;

        return $@"
WITH tenk_dates AS (
    SELECT s.company_id, s.report_date
    FROM submissions s
    JOIN companies c ON c.company_id = s.company_id
    WHERE s.filing_type = 1{cutoff}{company}
      AND c.sic_code = ANY(@sic_codes)
      AND EXISTS (
          SELECT 1 FROM data_points dp2
          JOIN taxonomy_concepts tc2 ON dp2.taxonomy_concept_id = tc2.taxonomy_concept_id
          WHERE dp2.submission_id = s.submission_id AND dp2.company_id = s.company_id
            AND tc2.name = ANY(@scoring_concept_names)
      )
    GROUP BY s.company_id, s.report_date
),
paired AS (
    SELECT company_id, report_date,
           LAG(report_date) OVER (PARTITION BY company_id ORDER BY report_date) AS opening_date,
           ROW_NUMBER() OVER (PARTITION BY company_id ORDER BY report_date DESC) AS rn
    FROM tenk_dates
)
SELECT DISTINCT ON (p.company_id, p.report_date, tc.name)
    p.company_id, p.report_date, p.opening_date, tc.name AS concept_name, dp.value,
    u.data_point_unit_name AS unit
FROM paired p
JOIN submissions s ON s.company_id = p.company_id AND s.report_date = p.report_date AND s.filing_type = 1{cutoff}
JOIN data_points dp ON dp.submission_id = s.submission_id AND dp.company_id = s.company_id
JOIN taxonomy_concepts tc ON tc.taxonomy_concept_id = dp.taxonomy_concept_id
JOIN data_point_units u ON u.data_point_unit_id = dp.unit_id
WHERE p.rn <= @year_limit
  AND p.opening_date IS NOT NULL
  AND p.report_date - p.opening_date BETWEEN @opening_min_days AND @opening_max_days
  AND tc.name = ANY(@restated_concept_names)
  AND dp.start_date = dp.end_date
  AND dp.end_date = p.opening_date
ORDER BY p.company_id, p.report_date, tc.name,
    CASE WHEN u.data_point_unit_name = 'usd' THEN 0 ELSE 1 END, dp.data_point_id DESC";
    }

    private readonly RestatedOpeningsRequest _request;
    private readonly DateOnly? _asOfDate;
    private readonly ulong? _companyId;
    private readonly List<RestatedOpeningValue> _results = [];

    private int _companyIdIndex = -1;
    private int _reportDateIndex = -1;
    private int _openingDateIndex = -1;
    private int _conceptNameIndex = -1;
    private int _valueIndex = -1;
    private int _unitIndex = -1;

    public GetRestatedOpeningsStmt(RestatedOpeningsRequest request, DateOnly? asOfDate, ulong? companyId)
        : base(BuildSql(asOfDate.HasValue, companyId.HasValue), nameof(GetRestatedOpeningsStmt)) {
        _request = request;
        _asOfDate = asOfDate;
        _companyId = companyId;
    }

    public IReadOnlyCollection<RestatedOpeningValue> Results => _results;

    protected override int CommandTimeoutSeconds => 600;

    protected override void BeforeRowProcessing(NpgsqlDataReader reader) {
        base.BeforeRowProcessing(reader);
        _companyIdIndex = reader.GetOrdinal("company_id");
        _reportDateIndex = reader.GetOrdinal("report_date");
        _openingDateIndex = reader.GetOrdinal("opening_date");
        _conceptNameIndex = reader.GetOrdinal("concept_name");
        _valueIndex = reader.GetOrdinal("value");
        _unitIndex = reader.GetOrdinal("unit");
    }

    protected override void ClearResults() => _results.Clear();

    protected override IReadOnlyCollection<NpgsqlParameter> GetBoundParameters() {
        var parameters = new List<NpgsqlParameter> {
            new NpgsqlParameter("sic_codes", NpgsqlDbType.Array | NpgsqlDbType.Integer) { Value = _request.SicCodes },
            new NpgsqlParameter("scoring_concept_names", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = _request.ScoringConceptNames },
            new NpgsqlParameter("restated_concept_names", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = _request.RestatedConceptNames },
            new NpgsqlParameter<int>("year_limit", _request.YearLimit),
            new NpgsqlParameter<int>("opening_min_days", _request.OpeningMinDays),
            new NpgsqlParameter<int>("opening_max_days", _request.OpeningMaxDays),
        };

        if (_companyId.HasValue)
            parameters.Add(new NpgsqlParameter<long>("company_id", unchecked((long)_companyId.Value)));

        if (_asOfDate.HasValue) {
            // Anything accepted before the end of the as-of day (UTC) counts as public, as in the scoring fetch
            DateTime cutoffUtc = DateTime.SpecifyKind(
                _asOfDate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            parameters.Add(new NpgsqlParameter<DateTime>("as_of_cutoff", cutoffUtc) { NpgsqlDbType = NpgsqlDbType.TimestampTz });
            parameters.Add(new NpgsqlParameter<DateTime>("as_of_date", _asOfDate.Value.ToDateTime(TimeOnly.MinValue)) { NpgsqlDbType = NpgsqlDbType.Date });
        }

        return parameters;
    }

    protected override bool ProcessCurrentRow(NpgsqlDataReader reader) {
        _results.Add(new RestatedOpeningValue(
            unchecked((ulong)reader.GetInt64(_companyIdIndex)),
            DateOnly.FromDateTime(reader.GetDateTime(_reportDateIndex)),
            DateOnly.FromDateTime(reader.GetDateTime(_openingDateIndex)),
            reader.GetString(_conceptNameIndex),
            reader.GetDecimal(_valueIndex),
            reader.GetString(_unitIndex)));
        return true;
    }
}
