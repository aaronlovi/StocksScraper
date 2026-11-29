# 17. FX Rates for Non-USD Filers

## Status
Accepted (2026-11-29). Part of the shared scoring core adoption (ADR 0016).

## Context
EDGAR's prices are in USD, but some SEC filers report their statements in another currency. Before the shared core, the scorer compared those figures with USD prices unconverted (IMO's CAD book value against a USD market cap), or mixed currencies within one company by taking a USD fact where one existed and a local one where it didn't (ADR 0013, "Duplicate facts in several units").

Under the shared core each company's figures are in one reporting currency (ADR 0016), and the core converts them to the price currency in its evaluation stage at a stored rate (rule W-7 in the Obsidian note *Shared Scoring Requirements*). On the 2026-11-22 load, 32 companies have a non-USD reporting currency by that rule (CAD 21, EUR 4, GBP 3, AUD 2, KRW 1, BRL 1); 31 of them are scored. The review's earlier count of about 37 counted every fact rather than the equity, net income and operating cash flow facts.

## Decision

### Rates
- Daily rates live in `scoring_shared.fx_rates` (one unit of the base currency costs `rate` units of the quote currency), a schema shared with tsx and migrated at start-up by the core's `InnoAndLogic.Scoring.Data`.
- Rates are fetched against CAD from the Bank of Canada's Valet API (source `boc`, attribution required); a currency the BoC request fails for is fetched once from Frankfurter (ECB, source `frankfurter-ecb`). A conversion between two non-CAD currencies joins the two CAD legs.
- The currencies are the core's defaults: USD, EUR, AUD, GBP, BRL, KRW, CNY and HKD against CAD.
- `--fetch-fx-rates` stores the last days' rates; `--backfill-fx-rates` stores the history from 2021-09-01, the first backtest month-end's lead-in (run.sh has both). Re-running stores only new rows. The backfill on the live database stored 10,432 rows (8 currencies × 1,304 BoC days, 2021-09-01 to 2026-11-27) with no fallback needed.

### Conversion
- **One rate per score, at the month-end before the scoring date:** the target is the last day of the previous month, even on a month's last day (W-7 as amended by O-8: the BoC publishes in the late afternoon, so the day's row may not exist yet and scores would move when it lands). Live scores on 2026-11-29 use 2026-10-31; an as-of snapshot for 2024-03-31 uses 2024-02-29. This is a **one-month as-of lag** for the non-USD filers' conversion.
- The rate may be up to 7 days before the target, for weekends and holidays (2021-09-30 was a BoC holiday, so that target uses 2021-09-29).
- **No rate within the lag:** `fx_missing` is set, the checks that need a price or the USD book-value floor are N/A, and the page shows the amounts in the reporting currency.
- The score row stores the rate used, its date and its source. The value page and the score list show them, and the moat's estimated return uses the value score's rate.

### Backtests and look-ahead (Q-23)
- The 61 backtest dates are scored with **today's** SIC codes, financial groups, reporting currencies and ticker ranks: EDGAR keeps no history of them. A company reclassified since, or one whose reporting currency changed, is scored on its current classification at every past date. Only the FX rate itself is historical (each date's own month-end). This is accepted and stated with every backtest result (Q-23).

## Consequences
- **Run order:** `--fetch-fx-rates` before every scoring run, and the backfill before any as-of rebuild; without rates the non-USD filers' price checks are N/A (`docs/shared-scoring/runbook.md`).
- **Measured (E6b, 2026-11-29, read-only):** USD filers' scores are unchanged by FX. Of the 31 scored non-USD filers, 27 equal the expected footprint; the 4 that differ do so because of the conversion itself (IMO 16 → 13 and ENB 10 → 9 lose price checks at book value × 0.72; HOVR 6 → 8; 1141630 3 → 2), by design.
- **Mixed-currency filers:** facts in a currency other than the company's are dropped (57 companies, 625 facts on the E4 probe, all small dual-currency filers). Of the 39 scored filers that are mostly non-USD over all their facts, the rule keeps 9 as USD; none scores above 7.
- **External dependency:** the BoC and Frankfurter APIs. A failed fetch leaves the stored rates as they were; scoring reads only the table.

## Alternatives Considered
- **No conversion (the old behavior):** wrong for the non-USD filers' price checks (IMO passed P/B on CAD book value against a USD market cap).
- **The day's own rate:** scores would move within the day as the BoC publishes, and as-of dates on a month-end would use a rate published after the close.
- **Convert in the adapter:** each consumer would convert differently; the core converts once, in one place, for both projects.
