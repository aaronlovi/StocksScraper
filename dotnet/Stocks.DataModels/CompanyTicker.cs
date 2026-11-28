namespace Stocks.DataModels;

/// <param name="Title">The SEC's current company name from the ticker mappings file; null if unknown.</param>
/// <param name="SecRank">Position in the SEC's company_tickers.json (0-based); the SEC lists a company's
/// primary listing first. Null when not imported with a rank.</param>
public record CompanyTicker(ulong CompanyId, string Ticker, string? Exchange, string? Title = null, int? SecRank = null);
