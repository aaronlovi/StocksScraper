# Shared Scoring Runbook

## Table of Contents

- [1. Purpose](#1-purpose)
- [2. Upgrading the Core](#2-upgrading-the-core)
- [3. FX Rates](#3-fx-rates)
- [4. Scoring and Rebuilds](#4-scoring-and-rebuilds)
  - [4.1. Scoring and Rebuilds - Prerequisites](#41-scoring-and-rebuilds---prerequisites)
  - [4.2. Scoring and Rebuilds - Order](#42-scoring-and-rebuilds---order)
- [5. Measuring a Change](#5-measuring-a-change)
  - [5.1. Measuring a Change - Read-Only Snapshot](#51-measuring-a-change---read-only-snapshot)
  - [5.2. Measuring a Change - Comparing Two Snapshots](#52-measuring-a-change---comparing-two-snapshots)
  - [5.3. Measuring a Change - Footprint Baselines](#53-measuring-a-change---footprint-baselines)
- [6. Troubleshooting](#6-troubleshooting)

## 1. Purpose

How to operate EDGAR's value and moat scores on the shared scoring core (`stocks-scoring-core`, ADR 0016) and its FX rates (ADR 0017): upgrading the core, keeping the rates current, rebuilding the stored scores, and checking that a change moved only what it should. Commands run from `dotnet/Stocks.EDGARScraper` (the app reads `appsettings.json` from the current directory); `bash run.sh` offers the same commands as a menu.

## 2. Upgrading the Core

1. Read the release notes on `github.com/aaronlovi/stocks-scoring-core/releases` and the core's expected effect on EDGAR.
2. Take a read-only snapshot on the current version (5.1), the "before".
3. Run `scripts/update-scoring-core.sh vX.Y.Z`. It downloads the three packages into `dotnet/packages/`, removes the old ones and moves the references in `Stocks.DataModels`, `Stocks.Persistence` and the test project. It changes nothing unless every package downloads.
4. Build and test: `dotnet build dotnet/EDGARScraper.sln` and `dotnet test dotnet/EDGARScraper.sln`.
5. Replace any EDGAR code the release makes redundant (a shared helper replacing an adapter copy), then take the "after" snapshot and compare (5.2). The value and moat CSVs should be byte-identical except the release's stated effect; anything else is a question for the core's owner before committing.
6. Commit `dotnet/packages/`, the three project files and the code changes together.

## 3. FX Rates

- **Before every scoring run:** `--fetch-fx-rates` (the last days' rates, all currencies against CAD; re-runs store only new rows).
- **Once, and before any as-of rebuild:** `--backfill-fx-rates` (from 2021-09-01).
- A score converts at the month-end before its scoring date, with up to 7 days' lag for holidays. Without a rate the score is stored with `fx_missing` set and its price-based checks N/A; fetch the rates and rescore.
- Check what is stored: `SELECT quote_currency, max(rate_date), count(*) FROM scoring_shared.fx_rates GROUP BY 1;`

## 4. Scoring and Rebuilds

### 4.1. Scoring and Rebuilds - Prerequisites

- Filings, tickers, prices and inline XBRL shares are loaded, and `--import-company-sic` has run after the submissions import: the SIC picks the financial group and the scorecard, so without it every company scores on the ordinary scorecard.
- FX rates are current (section 3).
- **Rebuilds write the live tables and the backtest dates.** Back up the three score tables first; with the docker-compose database (container `postgres`, database `stocks-data`):

  ```bash
  docker exec postgres pg_dump -U postgres -Fc -t company_scores -t company_moat_scores -t graham_score_snapshots stocks-data > ~/backups/stocks-scores-<date>.dump
  ```

### 4.2. Scoring and Rebuilds - Order

1. `--fetch-fx-rates`
2. `--compute-all-scores` (the value scores, `company_scores`)
3. `--compute-all-moat-scores` (`company_moat_scores`)
4. `--compute-score-snapshots --from 2021-10-31 --to 2026-10-31 --interval monthly` (the 61 backtest dates in `graham_score_snapshots`; about 2 minutes per date)

After a rebuild every row has 17-letter check results; until then rows written before the core keep 15 letters (section 6).

## 5. Measuring a Change

### 5.1. Measuring a Change - Read-Only Snapshot

`--snapshot-scores --out <prefix>` scores every company in memory and writes `<prefix>-value.csv` and `<prefix>-moat.csv` without touching the score tables. To measure uncommitted code without disturbing a running app, build into a private directory and run that build from the project directory:

```bash
dotnet build dotnet/Stocks.EDGARScraper -o /tmp/build-x
cd dotnet/Stocks.EDGARScraper && dotnet /tmp/build-x/Stocks.EDGARScraper.dll --snapshot-scores --out /tmp/snap-x/live
```

The value CSV has the identity, `score`, `computable`, `years`, `c01`..`c16`, the metric columns, `sic_code`, `is_financial`, then `scorecard`, `is_stale`, `fx_missing`, `reporting_currency`, `fx_rate`, `fx_rate_date` and the financial scorecard's figures (`tangible`, `lower_earnings`, `roe_ni_pct`, `roe_econ_pct`, `quality`, `growth`, `equity_to_assets`). The moat CSV has 13 checks.

### 5.2. Measuring a Change - Comparing Two Snapshots

```bash
python3 scripts/score_snapshot_diff.py before-value.csv after-value.csv value --split group
python3 scripts/score_snapshot_diff.py before-moat.csv after-moat.csv moat
```

It reports how many scores changed, the entries and exits of the top three groups (value 14+, 15+, 16/16; moat 11+, 12+, 13/13) and each check's flips. `--split group` repeats the report per scorecard; `--split financials` splits financial and ordinary. For a refactor, `cmp` the two files: they should be byte-identical.

### 5.3. Measuring a Change - Footprint Baselines

Kept under `snapshots/` (git-ignored; don't delete):

| File | What it is |
|---|---|
| `snapshots/shared/b8407d2-data1204-value.csv`, `-moat.csv` | The adopted state on the 2026-12-04 load (core v1.3.0 and the LDTI flag, Q-35): the baseline for the next change; the live tables equal it |
| `snapshots/shared/6b6042b-core130-value.csv`, `-moat.csv` | Core v1.3.0 on the 2026-11-22 load, before the LDTI flag |
| `snapshots/shared/843debe-e12-value.csv`, `-moat.csv` | The state before v1.3.0 (core v1.2.0, E12's columns) |
| `snapshots/m15q28/live-value.csv`, `live-v5-decided.csv` | The prototype's expected line (ordinary rows, and the financial groups' V5 scores) |
| `snapshots/m15q28/e7a/live-moat.csv` | The prototype's moat pass |

Against the prototype's line, the v1.2.0 state (`843debe-e12`) differs only by the expected differences listed in ADR 0016 (179 value scores, 49 moat scores). v1.3.0 then changed 290 value and 77 moat scores, as measured before its release (Q-32 and Q-33). A new difference needs a cause before the change is committed.

## 6. Troubleshooting

- **The score list's scorecard filter finds nothing:** the stored rows predate the core (15-letter `check_results`); rebuild (4.2).
- **The Portfolio Advisor names checks "Check N":** the same; legacy rows can't use the core's check catalog.
- **A non-USD filer has N/A price checks and an FX flag:** no rate within 7 days of its month-end target; fetch the rates (section 3) and rescore.
- **Scores changed after an unrelated data reload:** compare a snapshot with `snapshots/shared/` (5.2) and look for the cause in the flipped checks before rebuilding the backtest dates.
- **Backtest dates moved after a price refresh with the same figures:** Stooq back-adjusts its whole history for dividends and splits, so a refresh lowers past closes. A company just above its max price on a past date can fall just below it and pass checks 6 and 7 (2026-12-04: 9 companies joined 16/16 on some dates this way; BCC's 2025-10-31 close went 69.67 → 69.43 against a max price of 69.59). It also means the backtest's past prices already include later dividends, a small bias in its favour. Compare backtests on the same prices (rerun the older constituents through `btsim.py` on the current database) before reading a change as the rules'.
