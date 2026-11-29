import { checkTooltips } from './scorecard-tooltips';
import { FinancialFiguresResponse, ScorecardName, ScoringResponse } from '../../core/services/api.service';

function makeFinancial(): FinancialFiguresResponse {
  return {
    averageNetIncome: 800_000_000, averageEconomicEarnings: 700_000_000, averageCommonDividends: 300_000_000,
    latestNetIncome: 900_000_000, lowerEarnings: 700_000_000,
    roeNetIncome: { value: 11.2, signFail: false, enteringYears: 5 },
    roeEconomic: { value: 9.8, signFail: false, enteringYears: 5 },
    bookMultiple: 1.6, payout: 0.43, quality: 0.88, qualityYears: 5, qualityDenominatorNonPositive: false,
    growth: 0.071, growthYears: 5, consistencyYears: 5, consistencyPassingYears: 4,
    equityToAssetsPct: 9.4, netAssetsNonPositive: false, tangibleCommonEquity: 6_000_000_000,
  };
}

function makeResponse(scorecardName: ScorecardName): ScoringResponse {
  return {
    rawDataByYear: {},
    metrics: {
      bookValue: 193_000_000_000, marketCap: 2_610_000_000_000, debtToEquityRatio: 0.15, priceToBookRatio: 13.52,
      debtToBookRatio: 0.16, adjustedRetainedEarnings: 60_000_000_000, oldestRetainedEarnings: 50_000_000_000,
      averageNetCashFlow: 10_000_000_000, averageOwnerEarnings: 12_000_000_000, averageRoeCF: 15.5, averageRoeOE: 12.3,
      estimatedReturnCF: 0.38, estimatedReturnOE: 0.46, currentDividendsPaid: 3_000_000_000,
    },
    scorecard: [], overallScore: 10, computableChecks: 16, yearsOfData: 5,
    pricePerShare: 174, priceDate: '2024-12-20', sharesOutstanding: 15_000_000_000,
    maxBuyPrice: 12.5, percentageUpside: -92.8,
    scorecardName, isStale: false, fxMissing: false, reportingCurrency: 'USD', displayCurrency: 'USD',
    fxRate: null, fxRateDate: null, fxRateSource: null,
    financialFigures: scorecardName === 'Ordinary' ? null : makeFinancial(),
  };
}

describe('checkTooltips', () => {
  it('describes all 16 ordinary checks, check 16 included', () => {
    const tips = checkTooltips(makeResponse('Ordinary'));

    for (let n = 1; n <= 16; n++) expect(tips[n]).toBeTruthy();
    expect(tips[1]).toContain('0.15');
    expect(tips[16]).toContain('ROE (OE)');
    expect(tips[13]).toContain('$10.00B');
  });

  it('no longer describes the retired financing-total net cash flow', () => {
    const tips = checkTooltips(makeResponse('Ordinary'));

    expect(tips[4]).not.toContain('Financing Total');
  });

  it('describes all 16 financial checks from the financial figures', () => {
    const tips = checkTooltips(makeResponse('Bank'));

    for (let n = 1; n <= 16; n++) expect(tips[n]).toBeTruthy();
    expect(tips[1]).toContain('9.40%');
    expect(tips[3]).toContain('1.60');
    expect(tips[9]).toContain('0.43');
    expect(tips[16]).toContain('4 of 5');
    expect(tips[16]).toContain('banks and lenders');
  });

  it('notes a sign failure on a financial ROE', () => {
    const response = makeResponse('Insurer');
    response.financialFigures!.roeEconomic = { value: -3, signFail: true, enteringYears: 5 };

    expect(checkTooltips(response)[15]).toContain('fails');
  });

  it('falls back to N/A when a financial score has no figures', () => {
    const response = makeResponse('Lender');
    response.financialFigures = null;

    expect(checkTooltips(response)[1]).toContain('N/A');
  });
});
