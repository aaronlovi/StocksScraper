import { fxNote } from './fx.utils';

describe('fxNote', () => {
  it('names the rate that converted the figures', () => {
    expect(fxNote({ reportingCurrency: 'CAD', fxMissing: false, fxRate: 0.724, fxRateDate: '2026-10-30', fxRateSource: 'boc' }))
      .toBe('Figures converted from CAD to USD at 0.7240 (2026-10-30, boc).');
  });

  it('explains a missing rate and the currency the amounts stay in', () => {
    const note = fxNote({ reportingCurrency: 'EUR', fxMissing: true, fxRate: null, fxRateDate: null, fxRateSource: null });
    expect(note).toContain('No rate from EUR to USD');
    expect(note).toContain('amounts are in EUR');
  });

  it('is null for a USD filer', () => {
    expect(fxNote({ reportingCurrency: 'USD', fxMissing: false, fxRate: null, fxRateDate: null, fxRateSource: null })).toBeNull();
  });
});
