using System.Collections.Generic;
using Npgsql;
using NpgsqlTypes;
using Stocks.DataModels.Scoring;

namespace Stocks.Persistence.Database.Statements;

/// <summary>
/// SQL for the financials filter on a query that joins <c>companies c</c>. The SIC codes come from
/// <see cref="FinancialGroupMap.AllSics"/> as a parameter, never as literals.
/// </summary>
internal static class FinancialsFilterSql {
    internal const string CompaniesJoin = "LEFT JOIN companies c ON c.company_id = s.company_id";

    /// <summary>The WHERE predicate for a filter, or null for <see cref="FinancialsFilter.All"/>.</summary>
    internal static string? Predicate(FinancialsFilter filter) => filter switch {
        FinancialsFilter.Only => "c.sic_code = ANY(@fin_sics)",
        FinancialsFilter.Exclude => "(c.sic_code IS NULL OR NOT (c.sic_code = ANY(@fin_sics)))",
        _ => null,
    };

    internal static void AddParameters(List<NpgsqlParameter> parameters, FinancialsFilter filter) {
        if (filter == FinancialsFilter.All)
            return;
        parameters.Add(new NpgsqlParameter("fin_sics", NpgsqlDbType.Array | NpgsqlDbType.Integer) { Value = FinancialGroupMap.AllSics });
    }
}
