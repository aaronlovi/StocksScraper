# 16. Value and Moat Scores on the Shared Scoring Core

## Status
Accepted (2026-11-29). Supersedes ADR 0014 (the SIC 6000–6499 financials flag) and ADR 0015 (financing-total net cash flow for financials). Amends ADR 0013: the scoring rules it lists as moved now live in the core. FX conversion is ADR 0017.

## Context
EDGAR and tsx-aggregator each carried their own copy of the Graham value score and its fixes. The copies drifted: rules decided for one project (sign rules, ROE as Σ ÷ Σ, the capex rule, the max price) had to be ported to the other by hand, and EDGAR scored banks, lenders and insurers on checks built for industrial companies (ADRs 0014 and 0015 patched that with a flag and a second net cash flow definition).

The two projects agreed a shared core, `stocks-scoring-core` (public, `github.com/aaronlovi/stocks-scoring-core`), with one input contract and one rule set: an ordinary scorecard of 16 checks and a financial scorecard (F-1..F-16) per financial group. The requirements, design and decisions are in the Obsidian notes *Shared Scoring Requirements* (rules W-1..W-14, decisions Q-1..Q-31) and *Shared Scoring Low-Level Design*. EDGAR's adoption, step by step with every measurement, is in *EDGAR Shared Scoring Adoption Plan*.

## Decision

### Packages
- EDGAR consumes the core's released NuGet packages from `dotnet/packages/` (a local source in `NuGet.config`): `InnoAndLogic.Scoring.Rules` (Stocks.DataModels), `.Data` (Stocks.Persistence) and `.TestCases` (the test project). Currently **v1.3.0**.
- `scripts/update-scoring-core.sh vX.Y.Z` downloads the three packages from the GitHub release, replaces the old ones and moves the three references; it changes nothing unless every package downloads. A version change is followed by the build, the tests and the footprint check in `docs/shared-scoring/runbook.md`.

### What EDGAR keeps and what the core owns
- **EDGAR keeps the data rules** (ADR 0013): the tag chains and fallbacks, summing of co-reported lines, missing versus zero per field, duplicate facts in several units, the filing's own period, annual year keys. `ScoringCoreAdapter` uses them to build the core's `CompanyInput`: up to 6 annual years and sheets (9 for the moat), the latest balance sheet with gaps filled from the newest 10-K, one reporting currency per company, and for a financial group the per-year financial inputs.
- **The core owns the scoring rules:** the window, owner earnings and capex (gross, signs normalized with `Abs`), net cash flow, ROE (Σ ÷ Σ with average equity, the opening sheet 330–400 days back), the sign rule, the 16 ordinary and 16 financial checks, the max price and upside, stale and FX flags, and the check-string encoding.
- **Shared adapter helpers (v1.2.0):** the opening-sheet lookup, the W-14 economic-earnings guards (with Q-30: the AOCI change comes out of a per-share-guarded year when the group excludes AOCI), the net-income-to-common reconciliation, the financial figures JSON and the check catalog. EDGAR passes its own figures; the thresholds and formulas are the core's.
- **Sale proceeds and preferred (v1.3.0, Q-32 and Q-33):** net cash flow leaves out cash received for businesses sold and PP&E sales above the window's median PP&E sales; the ordinary book value (checks 2, 3 and 10 and the max price) leaves out the newest annual preferred value. EDGAR's `BusinessSaleProceeds` is the first non-zero of `ProceedsFromDivestitureOfBusinessesNetOfCashDivested`, `ProceedsFromDivestitureOfBusinesses` and `ProceedsFromDivestitureOfBusinessesAndInterestsInAffiliates`, floored at 0. Sales of interests in consolidated subsidiaries are left out: they recur as routine at some filers, a mortgage REIT among them (Aaron 2026-11-29).
- **The LDTI flag (Q-35, an adapter rule; the core is unchanged):** an insurer's year has no usable economic earnings when its own 10-K restated the opening (prior year-end) equity less AOCI by more than 2%. That catches LDTI whenever a company adopted it (2023, or 2025 for smaller filers) and other resets, which would otherwise land in the year's change in equity. A fact the later 10-K doesn't repeat keeps its original value. There is no look-ahead: the restating 10-K is the one that gives the closing sheet. Each batch run logs the flagged company-years. With a short history, a flagged year can leave too few years, so checks go N/A (Aaron 2026-12-04: accepted).
- **The currency of a company's figures:** the majority currency, counted per fact over its equity, net income and operating cash flow facts (a tie goes to USD). Facts in another currency are dropped before grouping. Conversion to the USD price is ADR 0017.

### Financial groups and scorecards
- `FinancialGroupMap` maps the SEC SIC code (ADR 0014's import, unchanged) to a group: bank, lender, insurer, investment, or none (ordinary). Brokers and asset managers stay ordinary; card lenders and SIC 6199 are lenders (Q-26). The scorecard follows the group: Ordinary, Bank, Lender, Insurer or Investment.
- Banks, lenders and insurers leave the AOCI change out of economic earnings (Q-16); investment companies keep it. Unrealized gains of investment companies stay in net income (Q-31).
- Every badge, the `financials=only|exclude` filters and the snapshot CSV's `is_financial` use the group map, so a badge always matches the scorecard used.

### Storage (V025)
- `check_results` holds 17 letters: the scorecard (O, B, L, I, V) and the 16 checks as P, F or N. Rows written before the core keep their 15 letters until the rebuild; readers decode both through the core's `ScoreEncoding`.
- `company_scores` and `graham_score_snapshots` add `financial_figures` (jsonb, financial scorecards only), `is_stale`, `fx_missing`, `reporting_currency` and the rate used with its date and source.

### Moat score
- `MoatScoringService` evaluates its 13 checks on the core's aggregation with an 8-year window (9 annual reports, the oldest as an opening sheet only), group none. Thresholds are unchanged; see `docs/moat-score-design.md`.

### Consumers
- **Top group:** all 16 checks pass (Q-19). The Portfolio Advisor buys or holds only on all 16 passing (all 15 on a legacy row) and names flipped checks from the core's `CheckCatalog`.
- **Pages and API:** the value page shows the 16 checks with the core's names and thresholds, the scorecard badge, the stale and FX flags (shown, never filtered: O-14) and the financial figures; `/api/reports/scores?scorecard=` filters by the stored scorecard.
- **Snapshot CSV:** `c01`..`c16`, the scorecard, the flags, the rate and the V5 financial figures; `scripts/score_snapshot_diff.py --split group` compares two snapshots per scorecard.

## Consequences
- **Footprint (E13, 2026-11-29, read-only, the 2026-11-22 load).** Against the agreed expected line (the prototype's decided V5 plus Q-28, `snapshots/m15q28/`): the four financial scorecards are identical in every top group; overall 16/16 32 → 31, 15+ 99 → 98, 14+ 265 → 264 (IMO, an FX conversion). 179 of 14,040 scores differ, every one with an expected cause:
  - **Ordinary, 35:** FX conversion of non-USD filers (IMO, ENB, HOVR, 1141630); negative capex, PP&E sales or dividends normalized with `Abs`; foreign-currency facts dropped; a zero share count now leaves the market cap empty (P/B N/A; CHSCL, BXBL, LIFE).
  - **Financial, 144:** O-12 (lower earnings and the book multiple need both averages; the prototype used whichever it had) for 133, proven company by company; Q-30 for 4 (KINS, 665748, 1418049, 1514514; FNF's max price moves without a score change); the missing-AOCI rule (a missing AOCI on either sheet counts as no change; the prototype subtracted the whole balance) for 4; zero shares (CWBC, NRUC) and a dividend sign for 3.
  - **Without a score change:** F-3 is N/A rather than failed when there is no market cap or book multiple, before the TCE ≤ 0 test (101 companies; the same order as ordinary check 3); F-1 fails on zero total assets (O-6, 5 companies); the null-equity opening (2); check 13 is N/A for 2 one-year companies whose 10-K report date isn't the balance-sheet date (the wrong-report-dates data issue).
  - **Moat:** 49 of 14,040 differ from the prototype's moat pass, all by design (the 9th annual report as an opening sheet, the 330–400-day opening window, negative capex counted as spending).
- **Stale until rebuilt:** the live tables and the 61 backtest dates keep their old 15-letter scores until the rebuild (`docs/shared-scoring/runbook.md`). Until then the score list's scorecard filter finds nothing, and the advisor names checks by number on legacy rows.
- **One rule set for both projects.** A rule change is a core release, measured on both projects' footprints, then adopted here with `update-scoring-core.sh`.
- **Scores across groups aren't comparable check by check:** check 7 on a bank is "Return on lower earnings", not "Est. return OE big enough". Lists and the advisor show the scorecard beside the score.

## Alternatives Considered
- **Keep EDGAR's own scoring and port each tsx fix (status quo):** the drift this ADR ends, and no financial scorecard.
- **Copy the core's source into EDGAR:** the same rules on day one, but each fix copied twice again.
- **Exclude financials from scoring:** rejected again (ADR 0014, "exclude nothing"); the financial scorecard scores them on checks that fit.
