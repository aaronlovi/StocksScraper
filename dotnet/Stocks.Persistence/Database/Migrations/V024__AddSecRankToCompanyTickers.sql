-- Position of each ticker in the SEC's company_tickers.json (0-based), written by
-- --import-sec-ticker-mappings. The SEC lists a company's primary listing first (JPM before its
-- note AMJB), so tickers are read in this order and scoring uses the primary one (H5).
-- Null until the mappings are re-imported; null ranks sort after ranked ones, then by ticker.
ALTER TABLE company_tickers ADD COLUMN sec_rank int;

COMMENT ON COLUMN company_tickers.sec_rank IS 'Position in the SEC company_tickers.json (0-based; the primary listing comes first); null until re-imported.';
