# Filing Period and Fiscal Year Import Requirements

> **Status (2026-11-28): Deferred (owner).** Nothing implemented. T1 is measured (section 7): E7b is not recommended, and the period-end fix would correct 134 of 74,125 score-window filings (115 companies, 7 with a ticker), too little for the work for now. Kept as the design if the item comes back. Covers two open items from the vault note *EDGAR Scoring Bug Fix Plan*: the wrong report dates that E13 exposed (spec 9.28) and E7b, storing the DEI fiscal year (spec 9.17). Both need data the importer currently drops, so they share one import change.

## Table of Contents

- [[#1. Summary|1. Summary]]
- [[#2. Requirements Table|2. Requirements Table]]
- [[#3. Kanban Task List|3. Kanban Task List]]
- [[#4. High-Level Design|4. High-Level Design]]
  - [[#4.1. High-Level Design - Measured Problem|4.1. High-Level Design - Measured Problem]]
  - [[#4.2. High-Level Design - Source Options|4.2. High-Level Design - Source Options]]
- [[#5. Technical Design|5. Technical Design]]
  - [[#5.1. Technical Design - Fields|5.1. Technical Design - Fields]]
  - [[#5.2. Technical Design - Update Command Instead of a Full Reimport|5.2. Technical Design - Update Command Instead of a Full Reimport]]
  - [[#5.3. Technical Design - Scoring Use|5.3. Technical Design - Scoring Use]]
- [[#6. Known Limitations|6. Known Limitations]]
- [[#7. T1 Results (2026-11-28, read-only)|7. T1 Results (2026-11-28, read-only)]]
- [[#8. Owner Decisions Needed|8. Owner Decisions Needed]]
- [[#9. Glossary|9. Glossary]]

## 1. Summary

`submissions.report_date` comes from the `reportDate` field of the SEC submissions JSON. For a small number of filings, that date is the filing date or a year off, so E13 (keep only facts with `end_date >= report_date - 30 days`) drops all of the filing's facts. Measured on 2026-11-23: **131 of 65,192 filings in the score window, 107 companies, 1 listed (SHMP, score unchanged)**.

The companyfacts JSON we already import carries `fy`, `fp` and `form` on every fact. The XBRL parser (`Unit.cs`) reads only `start`, `end`, `val`, `accn` and `filed`. With `fy`/`fp` per filing we can (a) check or correct the period end and (b) key years by the filer's fiscal year (E7b) instead of the E7 heuristic.

**The expected score impact is small.** The wrong dates touch 107 companies, almost none listed. E7b has no measured problem yet: the E7 heuristic is live and nothing shows that it fails. This batch is mainly about data quality.

## 2. Requirements Table

| ID | Requirement | Description | Status | Notes |
| --- | --- | --- | --- | --- |
| 1 | Fiscal year and period per filing | Store the filer's `fy` and `fp` per submission, taken from the companyfacts facts of that accession (the most common value). | Draft | Null when the accession has no facts. |
| 2 | Period end per filing | Store a period end per submission, derived from the filing's own facts (section 4.2, option A). | Draft | A new column. `report_date` stays as the SEC gives it (decision 1). |
| 3 | No full reimport | A separate, idempotent update command reads `companyfacts.zip` and updates `submissions`. `data_points` are not touched. | Draft | Like `--import-company-sic`. Section 5.2. |
| 4 | Scoring uses the period end | The E13 filter and the E7 year keys use `period_end` when present, else `report_date`. | Draft | Changes scores, so it needs a snapshot diff, a rebuild and the 61-date backtest, each with approval. |
| 5 | Fiscal-year keys (E7b) | Key annual data by `fiscal_year` when every 10-K in the company's window has one and the keys are distinct; else the E7 heuristic. | Draft | T1: not recommended (section 7). |
| 6 | Tests | Parser reads `fy`/`fp`/`form`; the derivation rule (on time, filing date, year off, no facts); the update statement in memory; scoring with and without `period_end`. | Draft | |
| 7 | Docs | ADR 0013 addendum; reimport runbook step; this document's statuses. | Draft | |

## 3. Kanban Task List

Each task is at most about 2 hours. Vault first, one commit each, as in the scoring plan.

**Backlog**
- [x] **T1 Offline measurement (1.5 h, read-only).** For every scored company, compare the E7 heuristic's year keys with the companyfacts `fy` of each 10-K, and the derived period end with `report_date`. Report agreements and disagreements with denominators. This decides whether requirement 5 is worth building.
- [ ] **T2 Parser fields (1 h).** `Unit` gains `fy`, `fp`, `form`; the parser collects them per accession. Tests.
- [ ] **T3 Migration (0.5 h).** `submissions.fiscal_year` (int, null), `fiscal_period` (varchar(2), null), `period_end` (date, null), with comments.
- [ ] **T4 Update command (2 h).** `--import-filing-periods`: read `companyfacts.zip`, derive the three fields per accession, batch-update `submissions`. Log counts. `run.sh` entry. Tests with a small in-memory zip.
- [ ] **T5 Scoring (2 h).** Both scoring statements and `DbmInMemoryData` use `coalesce(period_end, report_date)` for the E13 filter and the year keys. Tests. Snapshot diff against the current before-snapshot.
- [ ] **T6 E7b keys (1.5 h, only if T1 supports it).**
- [ ] **T7 Data step (owner approval).** Run T4 on the real DB, then a snapshot; the rebuild and the backtest are separate approvals.
- [ ] **T8 Docs (1 h).**

## 4. High-Level Design

### 4.1. High-Level Design - Measured Problem

Read-only check, 2026-11-28. Same rule as 2026-11-23 (newest 5 10-K dates and the newest 10-Q per company; the filing's core facts all end more than 30 days before `report_date`). It counts 136 filings and 112 companies, against 131 and 107 then; the difference is the window filter, which was not reconciled. Their 140 submission rows were matched to the companyfacts file. Core concepts: assets, equity, net income, operating cash flow and cash change.

| Pattern | Filings | Filer's `fy` fits the facts' period | `fy` fits `report_date` | Neither / no core facts |
| --- | --- | --- | --- | --- |
| `report_date` ≈ acceptance date (± 10 days) | 72 | 72 | 0 | 0 |
| `report_date` about a year after the facts (335–395 days) | 22 | 12 | 9 | 1 |
| Other gaps (31 days to over 2 years) | 46 | 26 | 17 | 3 |
| **Total** | **140** | **110** | **26** | **4** |

Reading: in the 72 cases where `report_date` is the filing date, the SEC field is wrong and the facts are right. For the other 68, it is not established which side is right. Some may be late filers whose filing only holds older periods, and E13 handles those correctly today.

Also found: 59 filings where the core facts end more than 30 days **after** `report_date`. E13 keeps them, but their year key may be wrong. Not examined.

### 4.2. High-Level Design - Source Options

| Option | Source | Pros | Cons |
| --- | --- | --- | --- |
| **A (recommended)** | The filing's own facts in `companyfacts.zip`: period end = latest `end` of the core concepts in that accession; `fy`/`fp` = most common value | Already downloaded; no new fetch | Derived, not the filer's stated date; a filing with only older facts looks "on time" |
| B | SEC Financial Statement Data Sets, `sub.txt` (`period`, `fy`, `fp`) | The SEC's balance-sheet date per filing | New quarterly download (2009 onwards); a second source to join on accession |
| C | iXBRL cover page `dei:DocumentPeriodEndDate` | The filer's own date | One HTTP fetch per filing (rate-limited, as `--import-inline-xbrl-shares`); slow over all history |

Option A plus a guard (use the derived date only when `fy` agrees with it) covers the 72 clear cases. It leaves the ambiguous ones as they are.

## 5. Technical Design

### 5.1. Technical Design - Fields

- `fiscal_year`, `fiscal_period`: the most common `fy`/`fp` over the accession's us-gaap facts.
- `period_end`: the latest `end` over the accession's facts of the core concepts (section 4.1). Stored only when it differs from `report_date` by more than 30 days **and** `fy` fits it (calendar year, or one year earlier for fiscal years ending in January to March). Otherwise null, so `report_date` applies.

### 5.2. Technical Design - Update Command Instead of a Full Reimport

The fields are per submission, so a full reimport (truncate and refill about 122M `data_points`, then all later steps) isn't needed. A separate command reads `companyfacts.zip` (about the parse time of the data-points step, without the inserts) and runs `UPDATE submissions`. It can run against the current DB and again after any later reimport, which also needs a new reimport-runbook step. The stored scores, the live tables and the 61 backtest dates still need a rebuild once scoring reads the new columns.

### 5.3. Technical Design - Scoring Use

- E13 filter: `end_date >= coalesce(period_end, report_date) - 30 days`, in both scoring statements and `DbmInMemoryData`.
- Year keys: `coalesce(period_end, report_date)` in `GroupAndPartitionData`; with requirement 5, `fiscal_year` first.
- The 10-K/10-Q eligibility by as-of date stays on the acceptance date. To check while coding: which statements filter on `report_date`.

## 6. Known Limitations

- `fy` is the filer's DEI fiscal-year focus. Conventions differ: a year ending March 2016 is "2015" for some filers (company 35661) and "2016" for others. Per company that's fine, but a change of convention would give two years the same key, so the E7 heuristic stays as the fallback.
- A filing whose facts are genuinely all older (late or catch-up filers) can't be told from a wrong date by option A alone.
- Extension (company-specific) tags aren't in companyfacts' us-gaap section and aren't used.

## 7. T1 Results (2026-11-28, read-only)

Data: the 14,040 scored companies, their newest 8 10-K dates and newest 10-Q (98,766 submission rows), matched to `companyfacts.zip` by accession. Scripts are in the session scratchpad (`t1/`).

**(a) E7 year keys vs the filer's `fy`.** Only 10-Ks with facts are counted, because the code keys only those.

| Outcome | Companies | With a ticker |
| --- | --- | --- |
| Same years (`fy` = key) | 11,050 | 4,405 |
| Same years, constant offset (naming convention; equivalent per company) | 240 | 36 |
| One 10-K with facts only (no difference possible) | 2,054 | 392 |
| `fy` repeats: two 10-Ks, one `fy` (fiscal-year keys would merge two years) | 330 | 156 |
| `fy` gives different gaps | 306 | 80 |
| No 10-K with facts / filings on one date disagree | 59 / 1 | 0 / 0 |

So of the 11,926 companies with two or more 10-Ks with facts, the two schemes give the same years in 11,290 (94.7%) and differ in 636 (5.3%; 236 with a ticker). Examples where they differ: company 27453's 10-K for 2023-12-31 says `fy` 2022, the same as the year before; company 27324 calls its February 2013 year 2012 but its February 2014 year 2014 (a change of convention). In both, `fy` is the odd one out. That was checked on examples only, not all 636.

**(b) Period-end rule (5.1) on the score window** (newest 5 10-K dates and the newest 10-Q, 74,125 filings): on time 65,649; no core facts 8,299; **a `period_end` would be set on 134** (103 where the facts end > 30 days before `report_date`, 31 after); 43 left, because `fy` doesn't fit the facts. That's **115 companies, 7 with a ticker**.

**Reading:** E7b would not be an improvement. Where `fy` and the heuristic differ, the examples show `fy` as the inconsistent side, and fiscal-year keys would merge two years in 330 companies. The period-end fix is real but small: 134 of 74,125 window filings, with 7 ticker companies among the 115 affected.

## 8. Owner Decisions Needed

1. **New column or overwrite?** Recommended: new `period_end` column; keep `report_date` as the SEC gives it.
2. **Update command or full reimport?** Recommended: update command (5.2).
3. **E7b:** T1 done (section 7). Recommended: **don't build it**; keep the E7 heuristic.
4. **Batch with E16?** If E16 is adopted, the snapshot, rebuild and backtest can be shared.

## 9. Glossary

- **companyfacts:** SEC bulk file with every XBRL fact per company; each fact carries `accn`, `fy`, `fp`, `form`, `filed`.
- **DEI:** Document and Entity Information taxonomy (cover-page facts).
- **E13:** the 30-day own-period filter in scoring (ADR 0013).
- **E7 heuristic:** each 10-K date gets its own year key, cascading down when two fall in one calendar year.
- **Period end:** the date the filing's statements are as of (balance-sheet date).
