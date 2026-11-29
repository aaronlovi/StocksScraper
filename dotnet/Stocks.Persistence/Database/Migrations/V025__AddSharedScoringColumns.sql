-- Columns for the shared scoring core's results (stocks-scoring-core; Shared Scoring LLD 7.5, 14.2 E8):
-- the 17-letter check_results (scorecard letter + 16 checks), the financial scorecard's figures, the stale and
-- FX-missing flags (stored and shown, never filtered: O-14) and the FX rate the score used. Nullable, no data
-- changed: rows written before stay as they are until the next rebuild.
-- Also restates stale column comments (O-13): applied migrations can't be edited, so COMMENT ON here.

ALTER TABLE company_scores ALTER COLUMN check_results TYPE varchar(17);
ALTER TABLE company_scores ADD COLUMN financial_figures jsonb;
ALTER TABLE company_scores ADD COLUMN is_stale boolean;
ALTER TABLE company_scores ADD COLUMN fx_missing boolean;
ALTER TABLE company_scores ADD COLUMN reporting_currency char(3);
ALTER TABLE company_scores ADD COLUMN fx_rate decimal;
ALTER TABLE company_scores ADD COLUMN fx_rate_date date;
ALTER TABLE company_scores ADD COLUMN fx_rate_source varchar(64);

ALTER TABLE graham_score_snapshots ALTER COLUMN check_results TYPE varchar(17);
ALTER TABLE graham_score_snapshots ADD COLUMN financial_figures jsonb;
ALTER TABLE graham_score_snapshots ADD COLUMN is_stale boolean;
ALTER TABLE graham_score_snapshots ADD COLUMN fx_missing boolean;
ALTER TABLE graham_score_snapshots ADD COLUMN reporting_currency char(3);
ALTER TABLE graham_score_snapshots ADD COLUMN fx_rate decimal;
ALTER TABLE graham_score_snapshots ADD COLUMN fx_rate_date date;
ALTER TABLE graham_score_snapshots ADD COLUMN fx_rate_source varchar(64);

COMMENT ON TABLE company_scores IS 'Current value score per company, rebuilt by --compute-all-scores (truncate + bulk insert). From the shared scoring core: 16 checks on the ordinary or a financial scorecard; before it, 15 ordinary checks.';
COMMENT ON TABLE graham_score_snapshots IS 'Point-in-time value scores per company per as-of date, computed without look-ahead (only filings accepted by, and prices at, the as-of date). Written by --compute-score-snapshots. From the shared scoring core: 16 checks on the ordinary or a financial scorecard; before it, 15 ordinary checks.';

COMMENT ON COLUMN company_scores.check_results IS 'The value-check results. Shared core (from V025): a scorecard letter (O ordinary, B bank, L lender, I insurer, V investment) then the 16 checks in number order, P pass, F fail, N not available (17 letters). Before the shared core: the 15 ordinary checks (15 letters). Null for rows written before V021.';
COMMENT ON COLUMN company_scores.financial_figures IS 'The shared core''s financial-scorecard figures (FinancialFigures, JSON) for a bank, lender, insurer or investment row; null for ordinary rows and rows written before V025.';
COMMENT ON COLUMN company_scores.is_stale IS 'True when the newest report is older than the stale limit (LLD 7.4, W-8); shown, never used to filter. Null for rows written before V025.';
COMMENT ON COLUMN company_scores.fx_missing IS 'True when a rate into the price currency was needed (for the figures or the USD 150M floor) and none was within the lag (W-7): the price- and floor-based checks are N/A. Null for rows written before V025.';
COMMENT ON COLUMN company_scores.reporting_currency IS 'ISO 4217 code of the reported figures (the majority currency of the equity, net income and OCF facts). Null for rows written before V025.';
COMMENT ON COLUMN company_scores.fx_rate IS 'The reporting-currency to price-currency (USD) rate the score used: price-currency units per one unit of reporting_currency, at the latest month-end before the scoring date (W-7). Null when the figures are in USD, no rate was found, or before V025.';
COMMENT ON COLUMN company_scores.fx_rate_date IS 'The publication date of fx_rate (for a cross rate, the older leg). Null with fx_rate.';
COMMENT ON COLUMN company_scores.fx_rate_source IS 'Where fx_rate came from: boc (Bank of Canada), frankfurter-ecb, or both legs joined with +. Null with fx_rate.';
COMMENT ON COLUMN company_scores.overall_score IS 'Number of checks passed: of 16 on the shared core''s scorecard (check_results with 17 letters), of 15 before it.';
COMMENT ON COLUMN company_scores.computable_checks IS 'Number of checks that had the data to pass or fail (16 on the shared core''s scorecard, 15 before it).';
COMMENT ON COLUMN company_scores.debt_to_equity_ratio IS 'Total debt (long-term debt with its current part, and short-term borrowings) divided by equity.';
COMMENT ON COLUMN company_scores.debt_to_book_ratio IS 'Total debt divided by book value (equity less goodwill and intangibles).';
COMMENT ON COLUMN company_scores.average_net_cash_flow IS 'Average annual net cash flow: the change in cash less net debt, common and preferred issuance (after dividends).';
COMMENT ON COLUMN company_scores.max_buy_price IS 'Maximum buy price per share from the score''s max-price rule (the value scorecard''s target return, or the financial scorecard''s book multiple and earnings).';

COMMENT ON COLUMN graham_score_snapshots.check_results IS 'The value-check results. Shared core (from V025): a scorecard letter (O ordinary, B bank, L lender, I insurer, V investment) then the 16 checks in number order, P pass, F fail, N not available (17 letters). Before the shared core: the 15 ordinary checks (15 letters). Null for rows written before V021.';
COMMENT ON COLUMN graham_score_snapshots.financial_figures IS 'The shared core''s financial-scorecard figures (FinancialFigures, JSON) for a bank, lender, insurer or investment row; null for ordinary rows and rows written before V025.';
COMMENT ON COLUMN graham_score_snapshots.is_stale IS 'True when the newest report is older than the stale limit (LLD 7.4, W-8); shown, never used to filter. Null for rows written before V025.';
COMMENT ON COLUMN graham_score_snapshots.fx_missing IS 'True when a rate into the price currency was needed (for the figures or the USD 150M floor) and none was within the lag (W-7): the price- and floor-based checks are N/A. Null for rows written before V025.';
COMMENT ON COLUMN graham_score_snapshots.reporting_currency IS 'ISO 4217 code of the reported figures (the majority currency of the equity, net income and OCF facts). Null for rows written before V025.';
COMMENT ON COLUMN graham_score_snapshots.fx_rate IS 'The reporting-currency to price-currency (USD) rate the score used: price-currency units per one unit of reporting_currency, at the latest month-end before the scoring date (W-7). Null when the figures are in USD, no rate was found, or before V025.';
COMMENT ON COLUMN graham_score_snapshots.fx_rate_date IS 'The publication date of fx_rate (for a cross rate, the older leg). Null with fx_rate.';
COMMENT ON COLUMN graham_score_snapshots.fx_rate_source IS 'Where fx_rate came from: boc (Bank of Canada), frankfurter-ecb, or both legs joined with +. Null with fx_rate.';
COMMENT ON COLUMN graham_score_snapshots.overall_score IS 'Number of checks passed: of 16 on the shared core''s scorecard (check_results with 17 letters), of 15 before it.';
COMMENT ON COLUMN graham_score_snapshots.computable_checks IS 'Number of checks that had the data to pass or fail (16 on the shared core''s scorecard, 15 before it).';
COMMENT ON COLUMN graham_score_snapshots.debt_to_equity_ratio IS 'Total debt (long-term debt with its current part, and short-term borrowings) divided by equity.';
COMMENT ON COLUMN graham_score_snapshots.debt_to_book_ratio IS 'Total debt divided by book value (equity less goodwill and intangibles).';
COMMENT ON COLUMN graham_score_snapshots.average_net_cash_flow IS 'Average annual net cash flow: the change in cash less net debt, common and preferred issuance (after dividends).';
COMMENT ON COLUMN graham_score_snapshots.max_buy_price IS 'Maximum buy price per share from the score''s max-price rule (the value scorecard''s target return, or the financial scorecard''s book multiple and earnings).';
