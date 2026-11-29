import { FinancialFiguresResponse, RoeResultResponse, ScoringResponse } from '../../core/services/api.service';
import { fmtCurrency, fmtPct, fmtRatio } from '../../shared/format.utils';

/**
 * Each check's tooltip on the value score page, by check number, for the response's scorecard: the ordinary checks
 * 1–16 (Shared Scoring LLD 7.2) or the financial checks F-1..F-16 (LLD 7.3). A tooltip states the rule and shows a
 * value only where the response carries that check's actual input; the names and thresholds come from the API.
 */
export function checkTooltips(s: ScoringResponse): Record<number, string> {
  return s.scorecardName === 'Ordinary' ? ordinaryTooltips(s) : financialTooltips(s);
}

function ordinaryTooltips(s: ScoringResponse): Record<number, string> {
  const m = s.metrics;
  const n = s.yearsOfData;
  const reIncrease = m.adjustedRetainedEarnings != null && m.oldestRetainedEarnings != null
    ? fmtCurrency(m.adjustedRetainedEarnings - m.oldestRetainedEarnings) : 'N/A';
  return {
    1: 'Total debt / Equity = ' + fmtRatio(m.debtToEquityRatio) + ' (fails when equity ≤ 0)',
    2: 'Book value = Equity − Goodwill − Intangibles = ' + fmtCurrency(m.bookValue)
      + ' (the USD floor is converted to the price currency)',
    3: 'Market cap / Book value = ' + fmtCurrency(m.marketCap) + ' / ' + fmtCurrency(m.bookValue)
      + ' (fails when book value ≤ 0)',
    4: 'Average net cash flow: change in cash − net debt, stock and preferred issuance (' + n + ' yrs) = '
      + fmtCurrency(m.averageNetCashFlow),
    5: 'Average owner earnings: net income + D&A + deferred tax + other non-cash − capex + working-capital change ('
      + n + ' yrs) = ' + fmtCurrency(m.averageOwnerEarnings),
    6: '100 × (average net cash flow + average dividends) / market cap',
    7: '100 × the lower of average and latest owner earnings / market cap = ' + fmtPct(m.estimatedReturnOE),
    8: 'As #6: the return is not implausibly high',
    9: '100 × average owner earnings / market cap: the return is not implausibly high',
    10: 'Total debt / Book value = ' + fmtRatio(m.debtToBookRatio) + ' (fails when book value ≤ 0)',
    11: 'Adjusted retained earnings = retained earnings + dividends − stock and preferred issuance since the oldest year = '
      + fmtCurrency(m.adjustedRetainedEarnings),
    12: n + ' years of annual data',
    13: 'Adjusted RE − Oldest RE = ' + fmtCurrency(m.adjustedRetainedEarnings) + ' − '
      + fmtCurrency(m.oldestRetainedEarnings) + ' = ' + reIncrease,
    14: 'Σ (net cash flow + dividends) / Σ average equity (fails if the sum or any year\'s average equity ≤ 0) = '
      + fmtPct(m.averageRoeCF),
    15: 'Σ owner earnings / Σ average equity (fails if the sum or any year\'s average equity ≤ 0) = '
      + fmtPct(m.averageRoeOE),
    16: 'Years with ROE (OE) ≥ 10% among the newest years of the window (up to 5)',
  };
}

function financialTooltips(s: ScoringResponse): Record<number, string> {
  const f: FinancialFiguresResponse | null = s.financialFigures;
  const m = s.metrics;
  const n = s.yearsOfData;
  return {
    1: 'Equity / (total assets − separate account assets) = ' + fmtPct(f?.equityToAssetsPct)
      + ' (the threshold depends on the group; fails when net assets ≤ 0)',
    2: 'Tangible common equity = equity − preferred − goodwill − intangibles = ' + fmtCurrency(f?.tangibleCommonEquity)
      + ' (the USD floor is converted to the price currency)',
    3: 'Market cap ≤ book multiple × tangible common equity; multiple = ' + fmtRatio(f?.bookMultiple)
      + ' (0 to 3, from the two ROEs; fails when TCE ≤ 0 or an ROE sign-fails)',
    4: 'Average net income to common, less sale gains = ' + fmtCurrency(f?.averageNetIncome),
    5: 'Average economic earnings: equity growth (less the AOCI change where excluded) + common dividends − '
      + 'net issuance, less sale gains = ' + fmtCurrency(f?.averageEconomicEarnings),
    6: '100 × average net income / market cap',
    7: '100 × lower earnings / market cap; lower earnings = ' + fmtCurrency(f?.lowerEarnings)
      + ' (the lower of the two averages; banks and lenders also the latest net income)',
    8: 'As #6: the return is not implausibly high',
    9: 'Average common dividends / lower earnings = ' + fmtRatio(f?.payout) + ' (fails when lower earnings ≤ 0)',
    10: 'Σ economic earnings / Σ net income over ' + (f?.qualityYears ?? 0) + ' years = ' + fmtRatio(f?.quality)
      + ' (fails when the net income sum ≤ 0)',
    11: 'Adjusted retained earnings = retained earnings + dividends − stock and preferred issuance since the oldest year = '
      + fmtCurrency(m.adjustedRetainedEarnings),
    12: n + ' years of annual data',
    13: 'Yearly growth of the economic-earnings index over ' + (f?.growthYears ?? 0) + ' years = '
      + fmtPct(f?.growth != null ? f.growth * 100 : null),
    14: 'ROE on net income: Σ net income / Σ average common equity = ' + roeText(f?.roeNetIncome),
    15: 'ROE on economic earnings: Σ economic earnings / Σ average common equity = ' + roeText(f?.roeEconomic),
    16: (f?.consistencyPassingYears ?? 0) + ' of ' + (f?.consistencyYears ?? 0)
      + ' newest years pass (return ≥ 10% for banks and lenders, > 0 for insurers and investment companies)',
  };
}

function roeText(roe: RoeResultResponse | undefined): string {
  if (!roe) return 'N/A';
  return fmtPct(roe.value) + (roe.signFail ? ' (fails: an average equity ≤ 0)' : '');
}
