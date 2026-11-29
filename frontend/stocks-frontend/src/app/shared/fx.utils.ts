/** A score's FX fields, as the page response and the list's shared fields both carry them. */
export interface FxFields {
  reportingCurrency: string;
  fxMissing: boolean;
  fxRate: number | null;
  fxRateDate: string | null;
  fxRateSource: string | null;
}

/**
 * How a score's figures reached the price currency (USD, EDGAR's prices): the rate used, or why there is none and
 * which currency the amounts stay in. Null for a USD filer (no conversion).
 */
export function fxNote(fx: FxFields): string | null {
  if (fx.fxMissing)
    return 'No rate from ' + fx.reportingCurrency + ' to USD: price-based checks are N/A and amounts are in '
      + fx.reportingCurrency + '.';
  if (fx.fxRate == null) return null;
  return 'Figures converted from ' + fx.reportingCurrency + ' to USD at ' + fx.fxRate.toFixed(4)
    + ' (' + fx.fxRateDate + ', ' + fx.fxRateSource + ').';
}
