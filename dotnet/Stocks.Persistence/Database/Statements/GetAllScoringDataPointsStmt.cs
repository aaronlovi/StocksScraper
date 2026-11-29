using System;
using System.Collections.Generic;
using Npgsql;
using NpgsqlTypes;
using Stocks.DataModels.Scoring;

namespace Stocks.Persistence.Database.Statements;

internal class GetAllScoringDataPointsStmt : QueryDbStmtBase {
    // When an as-of cutoff is set, only submissions publicly available by that date
    // (acceptance_datetime before the end of the as-of day) are eligible. This is what
    // prevents look-ahead bias in historical score snapshots.
    internal static string BuildSql(bool hasAsOfCutoff) {
        string cutoff = hasAsOfCutoff
            ? " AND s.acceptance_datetime < @as_of_cutoff AND s.report_date <= @as_of_date"
            : string.Empty;

        return $@"
WITH annual_ranked_dates AS (
    SELECT s.company_id, s.report_date,
           ROW_NUMBER() OVER (PARTITION BY s.company_id ORDER BY s.report_date DESC) AS rn
    FROM submissions s
    WHERE s.filing_type = 1{cutoff}
      AND EXISTS (
          SELECT 1 FROM data_points dp2
          JOIN taxonomy_concepts tc2 ON dp2.taxonomy_concept_id = tc2.taxonomy_concept_id
          WHERE dp2.submission_id = s.submission_id AND dp2.company_id = s.company_id
            AND tc2.name = ANY(@concept_names)
      )
    GROUP BY s.company_id, s.report_date
),
latest_any_date AS (
    SELECT DISTINCT ON (s.company_id)
        s.company_id, s.report_date
    FROM submissions s
    WHERE s.filing_type IN (1, 2){cutoff}
      AND EXISTS (
          SELECT 1 FROM data_points dp2
          JOIN taxonomy_concepts tc2 ON dp2.taxonomy_concept_id = tc2.taxonomy_concept_id
          WHERE dp2.submission_id = s.submission_id AND dp2.company_id = s.company_id
            AND tc2.name = ANY(@concept_names)
      )
    ORDER BY s.company_id, s.report_date DESC
),
eligible_dates AS (
    SELECT company_id, report_date FROM annual_ranked_dates WHERE rn <= @year_limit
    UNION
    SELECT company_id, report_date FROM latest_any_date
)
SELECT DISTINCT ON (dp.company_id, s.submission_id, tc.name)
    dp.company_id, tc.name AS concept_name, dp.value, s.report_date,
    tc.taxonomy_balance_type_id AS balance_type_id,
    s.filing_type, u.data_point_unit_name AS unit
FROM data_points dp
JOIN taxonomy_concepts tc ON dp.taxonomy_concept_id = tc.taxonomy_concept_id
JOIN submissions s ON dp.submission_id = s.submission_id AND dp.company_id = s.company_id
JOIN eligible_dates ed ON ed.company_id = dp.company_id AND ed.report_date = s.report_date
JOIN data_point_units u ON u.data_point_unit_id = dp.unit_id
WHERE s.filing_type IN (1, 2){cutoff}
  AND tc.name = ANY(@concept_names)
  AND dp.end_date >= s.report_date - @max_days_before_report_date
ORDER BY dp.company_id, s.submission_id, tc.name, dp.end_date DESC, dp.start_date ASC,
    CASE WHEN u.data_point_unit_name IN ('usd', 'shares') THEN 0 ELSE 1 END, dp.data_point_id";
    }

    private readonly string[] _conceptNames;
    private readonly int _yearLimit;
    private readonly DateOnly? _asOfDate;
    private readonly List<BatchScoringConceptValue> _results = [];
    // One string per distinct unit (about 1,500 in the database), shared by the millions of rows a batch returns
    private readonly Dictionary<string, string> _units = new(StringComparer.Ordinal);

    private int _companyIdIndex = -1;
    private int _conceptNameIndex = -1;
    private int _valueIndex = -1;
    private int _reportDateIndex = -1;
    private int _balanceTypeIdIndex = -1;
    private int _filingTypeIndex = -1;
    private int _unitIndex = -1;

    public GetAllScoringDataPointsStmt(string[] conceptNames)
        : this(conceptNames, 5) { }

    public GetAllScoringDataPointsStmt(string[] conceptNames, int yearLimit)
        : this(conceptNames, yearLimit, null) { }

    public GetAllScoringDataPointsStmt(string[] conceptNames, int yearLimit, DateOnly? asOfDate)
        : base(BuildSql(asOfDate.HasValue), nameof(GetAllScoringDataPointsStmt)) {
        _conceptNames = conceptNames;
        _yearLimit = yearLimit;
        _asOfDate = asOfDate;
    }

    public IReadOnlyCollection<BatchScoringConceptValue> Results => _results;

    protected override int CommandTimeoutSeconds => 600;

    protected override void BeforeRowProcessing(NpgsqlDataReader reader) {
        base.BeforeRowProcessing(reader);
        _companyIdIndex = reader.GetOrdinal("company_id");
        _conceptNameIndex = reader.GetOrdinal("concept_name");
        _valueIndex = reader.GetOrdinal("value");
        _reportDateIndex = reader.GetOrdinal("report_date");
        _balanceTypeIdIndex = reader.GetOrdinal("balance_type_id");
        _filingTypeIndex = reader.GetOrdinal("filing_type");
        _unitIndex = reader.GetOrdinal("unit");
    }

    protected override void ClearResults() => _results.Clear();

    protected override IReadOnlyCollection<NpgsqlParameter> GetBoundParameters() {
        var parameters = new List<NpgsqlParameter> {
            new NpgsqlParameter("concept_names", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = _conceptNames },
            new NpgsqlParameter<int>("year_limit", _yearLimit),
            new NpgsqlParameter<int>("max_days_before_report_date", ScoringFactPeriod.MaxDaysBeforeReportDate)
        };

        if (_asOfDate.HasValue) {
            // Anything accepted before the end of the as-of day (UTC) counts as public
            DateTime cutoffUtc = DateTime.SpecifyKind(
                _asOfDate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            parameters.Add(new NpgsqlParameter<DateTime>("as_of_cutoff", cutoffUtc) { NpgsqlDbType = NpgsqlDbType.TimestampTz });
            parameters.Add(new NpgsqlParameter<DateTime>("as_of_date", _asOfDate.Value.ToDateTime(TimeOnly.MinValue)) { NpgsqlDbType = NpgsqlDbType.Date });
        }

        return parameters;
    }

    protected override bool ProcessCurrentRow(NpgsqlDataReader reader) {
        var value = new BatchScoringConceptValue(
            unchecked((ulong)reader.GetInt64(_companyIdIndex)),
            reader.GetString(_conceptNameIndex),
            reader.GetDecimal(_valueIndex),
            DateOnly.FromDateTime(reader.GetDateTime(_reportDateIndex)),
            reader.GetInt32(_balanceTypeIdIndex),
            reader.GetInt32(_filingTypeIndex),
            SharedUnit(reader.GetString(_unitIndex))
        );
        _results.Add(value);
        return true;
    }

    private string SharedUnit(string unit) {
        if (_units.TryGetValue(unit, out string? shared))
            return shared;
        _units[unit] = unit;
        return unit;
    }
}
