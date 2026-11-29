using System;
using System.Threading.Tasks;
using Npgsql;
using NpgsqlTypes;
using Stocks.DataModels.Scoring;

namespace Stocks.Persistence.Database.Statements;

/// <summary>
/// Writes the shared core's seven score columns (V025) in COPY order: financial_figures, is_stale, fx_missing,
/// reporting_currency, fx_rate, fx_rate_date, fx_rate_source. All null when <paramref name="shared"/> is null.
/// Shared by the company_scores and graham_score_snapshots inserts.
/// </summary>
internal static class SharedScoreFieldsWriter {
    internal const int ColumnCount = 7;

    internal static async Task WriteAsync(NpgsqlBinaryImporter writer, SharedScoreFields? shared) {
        if (shared is null) {
            for (int i = 0; i < ColumnCount; i++)
                await writer.WriteNullAsync();
            return;
        }
        await writer.WriteNullableAsync(shared.FinancialFiguresJson, NpgsqlDbType.Jsonb);
        await writer.WriteAsync(shared.IsStale, NpgsqlDbType.Boolean);
        await writer.WriteAsync(shared.FxMissing, NpgsqlDbType.Boolean);
        await writer.WriteAsync(shared.ReportingCurrency, NpgsqlDbType.Char);
        await writer.WriteNullableAsync(shared.FxRate, NpgsqlDbType.Numeric);
        if (shared.FxRateDate.HasValue)
            await writer.WriteAsync(shared.FxRateDate.Value.ToDateTime(TimeOnly.MinValue), NpgsqlDbType.Date);
        else
            await writer.WriteNullAsync();
        await writer.WriteNullableAsync(shared.FxRateSource, NpgsqlDbType.Varchar);
    }
}
