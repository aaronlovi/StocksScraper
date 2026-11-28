using System.Collections.Generic;
using Npgsql;
using Stocks.DataModels;

namespace Stocks.Persistence.Database.Statements;

internal sealed class GetAllCompanyTickersStmt : QueryDbStmtBase {
    private const string sql = @"
SELECT company_id, ticker, exchange, title, sec_rank
FROM company_tickers
-- The SEC lists a company's primary listing first (sec_rank); unranked rows sort last.
ORDER BY company_id, sec_rank NULLS LAST, ticker;
";

    private readonly List<CompanyTicker> _tickers;

    private static int _companyIdIndex = -1;
    private static int _tickerIndex = -1;
    private static int _exchangeIndex = -1;
    private static int _titleIndex = -1;
    private static int _secRankIndex = -1;

    public GetAllCompanyTickersStmt() : base(sql, nameof(GetAllCompanyTickersStmt)) {
        _tickers = [];
    }

    public IReadOnlyCollection<CompanyTicker> Tickers => _tickers;

    protected override void BeforeRowProcessing(NpgsqlDataReader reader) {
        base.BeforeRowProcessing(reader);

        if (_companyIdIndex != -1)
            return;

        _companyIdIndex = reader.GetOrdinal("company_id");
        _tickerIndex = reader.GetOrdinal("ticker");
        _exchangeIndex = reader.GetOrdinal("exchange");
        _titleIndex = reader.GetOrdinal("title");
        _secRankIndex = reader.GetOrdinal("sec_rank");
    }

    protected override void ClearResults() => _tickers.Clear();

    protected override IReadOnlyCollection<NpgsqlParameter> GetBoundParameters() => [];

    protected override bool ProcessCurrentRow(NpgsqlDataReader reader) {
        var ticker = new CompanyTicker(
            (ulong)reader.GetInt64(_companyIdIndex),
            reader.GetString(_tickerIndex),
            reader.IsDBNull(_exchangeIndex) ? null : reader.GetString(_exchangeIndex),
            reader.IsDBNull(_titleIndex) ? null : reader.GetString(_titleIndex),
            reader.IsDBNull(_secRankIndex) ? null : reader.GetInt32(_secRankIndex));
        _tickers.Add(ticker);
        return true;
    }
}
