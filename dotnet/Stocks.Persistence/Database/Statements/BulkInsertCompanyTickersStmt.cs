using System.Collections.Generic;
using Npgsql;
using NpgsqlTypes;
using Stocks.DataModels;

namespace Stocks.Persistence.Database.Statements;

internal sealed class BulkInsertCompanyTickersStmt : NonQueryBatchedDbStmtBase {
    private const string sql = @"
INSERT INTO company_tickers (company_id, ticker, exchange, title, sec_rank)
VALUES (@company_id, @ticker, @exchange, @title, @sec_rank)
ON CONFLICT (company_id, ticker) DO UPDATE SET exchange = EXCLUDED.exchange, title = EXCLUDED.title,
    sec_rank = EXCLUDED.sec_rank;
";

    public BulkInsertCompanyTickersStmt(IReadOnlyCollection<CompanyTicker> tickers)
        : base(nameof(BulkInsertCompanyTickersStmt)) {
        foreach (CompanyTicker ticker in tickers) {
            var exchangeParam = new NpgsqlParameter("exchange", NpgsqlDbType.Varchar) {
                Value = ticker.Exchange is not null ? ticker.Exchange : System.DBNull.Value
            };
            AddCommandToBatch(sql, [
                new NpgsqlParameter<long>("company_id", (long)ticker.CompanyId),
                new NpgsqlParameter<string>("ticker", ticker.Ticker),
                exchangeParam,
                new NpgsqlParameter("title", NpgsqlDbType.Varchar) {
                    Value = ticker.Title is not null ? ticker.Title : System.DBNull.Value
                },
                new NpgsqlParameter("sec_rank", NpgsqlDbType.Integer) {
                    Value = ticker.SecRank.HasValue ? ticker.SecRank.Value : System.DBNull.Value
                }
            ]);
        }
    }
}
