import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute } from '@angular/router';
import { ScoringComponent } from './scoring.component';
import { FinancialFiguresResponse, ScoringResponse } from '../../core/services/api.service';

const mockActivatedRoute = {
  snapshot: {
    paramMap: {
      get: (key: string) => key === 'cik' ? '320193' : null
    }
  }
};

function makeScoringResponse(): ScoringResponse {
  const scorecard = [];
  for (let i = 1; i <= 13; i++) {
    scorecard.push({
      checkNumber: i,
      name: `Check ${i}`,
      computedValue: i <= 10 ? 1.5 : null,
      threshold: '> 1.0',
      result: (i <= 8 ? 'pass' : i <= 10 ? 'fail' : 'na') as 'pass' | 'fail' | 'na'
    });
  }
  return {
    rawDataByYear: { '2024': { StockholdersEquity: 200000000000 } },
    metrics: {
      bookValue: 193000000000,
      marketCap: 2610000000000,
      debtToEquityRatio: 0.15,
      priceToBookRatio: 13.52,
      debtToBookRatio: 0.16,
      adjustedRetainedEarnings: 50000000000,
      oldestRetainedEarnings: 50000000000,
      averageNetCashFlow: 10000000000,
      averageOwnerEarnings: 12000000000,
      averageRoeCF: 15.5,
      averageRoeOE: 12.3,
      estimatedReturnCF: 0.0038,
      estimatedReturnOE: 0.0046,
      currentDividendsPaid: 3000000000,
    },
    scorecard,
    overallScore: 8,
    computableChecks: 10,
    yearsOfData: 1,
    pricePerShare: 174.0,
    priceDate: '2024-12-20',
    sharesOutstanding: 15000000000,
    maxBuyPrice: 12.50,
    percentageUpside: -92.82,
    scorecardName: 'Ordinary',
    isStale: false,
    fxMissing: false,
    reportingCurrency: 'USD',
    displayCurrency: 'USD',
    fxRate: null,
    fxRateDate: null,
    fxRateSource: null,
    financialFigures: null,
  };
}

function makeFinancialFigures(): FinancialFiguresResponse {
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

describe('ScoringComponent', () => {
  let httpMock: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [ScoringComponent],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: mockActivatedRoute }
      ]
    }).compileComponents();
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  function flushRequests(scoringData?: ScoringResponse) {
    const companyReq = httpMock.expectOne('/api/companies/320193');
    companyReq.flush({
      companyId: 1,
      cik: 320193,
      dataSource: 'SEC',
      companyName: 'Apple Inc',
      latestPrice: 174.0,
      latestPriceDate: '2024-12-20',
      tickers: [{ ticker: 'AAPL', exchange: 'NASDAQ' }]
    });

    const scoringReq = httpMock.expectOne('/api/companies/320193/scoring');
    scoringReq.flush(scoringData ?? makeScoringResponse());

    const arRevenueReq = httpMock.expectOne('/api/companies/320193/ar-revenue');
    arRevenueReq.flush([]);
  }

  it('should create', () => {
    const fixture = TestBed.createComponent(ScoringComponent);
    fixture.detectChanges();
    flushRequests();
    fixture.detectChanges();
    expect(fixture.componentInstance).toBeTruthy();
  });

  it('should fetch scoring data on init', () => {
    const fixture = TestBed.createComponent(ScoringComponent);
    fixture.detectChanges();
    flushRequests();
    fixture.detectChanges();
    expect(fixture.componentInstance.scoring()).toBeTruthy();
    expect(fixture.componentInstance.scoring()!.overallScore).toBe(8);
  });

  it('should display score summary', () => {
    const fixture = TestBed.createComponent(ScoringComponent);
    fixture.detectChanges();
    flushRequests();
    fixture.detectChanges();

    const scoreValue = fixture.nativeElement.querySelector('.score-value');
    expect(scoreValue.textContent).toContain('8');
    const scoreTotal = fixture.nativeElement.querySelector('.score-total');
    expect(scoreTotal.textContent).toContain('10');
  });

  it('should display scorecard table with 13 rows', () => {
    const fixture = TestBed.createComponent(ScoringComponent);
    fixture.detectChanges();
    flushRequests();
    fixture.detectChanges();

    const rows = fixture.nativeElement.querySelectorAll('.scorecard-table tbody tr');
    expect(rows.length).toBe(13);
  });

  it('should show pass/fail/na indicators', () => {
    const fixture = TestBed.createComponent(ScoringComponent);
    fixture.detectChanges();
    flushRequests();
    fixture.detectChanges();

    const passIndicators = fixture.nativeElement.querySelectorAll('.indicator.pass');
    const failIndicators = fixture.nativeElement.querySelectorAll('.indicator.fail');
    const naIndicators = fixture.nativeElement.querySelectorAll('.indicator.na');
    expect(passIndicators.length).toBe(8);
    expect(failIndicators.length).toBe(2);
    expect(naIndicators.length).toBe(3);
  });

  it('should handle error state', () => {
    const fixture = TestBed.createComponent(ScoringComponent);
    fixture.detectChanges();

    const companyReq = httpMock.expectOne('/api/companies/320193');
    companyReq.flush({ companyId: 1, cik: 320193, dataSource: 'SEC', companyName: 'Apple', latestPrice: null, latestPriceDate: null, tickers: [] });

    const scoringReq = httpMock.expectOne('/api/companies/320193/scoring');
    scoringReq.error(new ProgressEvent('error'));

    const arRevenueReq = httpMock.expectOne('/api/companies/320193/ar-revenue');
    arRevenueReq.flush([]);

    fixture.detectChanges();

    const error = fixture.nativeElement.querySelector('.error');
    expect(error?.textContent).toContain('Failed to load scoring data');
  });

  describe('scoreBadge computed', () => {
    it('should return score-yellow for score 8', () => {
      const fixture = TestBed.createComponent(ScoringComponent);
      fixture.detectChanges();
      flushRequests();
      fixture.detectChanges();

      expect(fixture.componentInstance.scoreBadge()).toBe('score-yellow');
    });

    it('should return score-green for score >= 10', () => {
      const data = makeScoringResponse();
      data.overallScore = 10;
      const fixture = TestBed.createComponent(ScoringComponent);
      fixture.detectChanges();
      flushRequests(data);
      fixture.detectChanges();

      expect(fixture.componentInstance.scoreBadge()).toBe('score-green');
    });

    it('should return score-red for score < 7', () => {
      const data = makeScoringResponse();
      data.overallScore = 3;
      const fixture = TestBed.createComponent(ScoringComponent);
      fixture.detectChanges();
      flushRequests(data);
      fixture.detectChanges();

      expect(fixture.componentInstance.scoreBadge()).toBe('score-red');
    });

    it('should return empty string when no scoring data', () => {
      const fixture = TestBed.createComponent(ScoringComponent);
      expect(fixture.componentInstance.scoreBadge()).toBe('');
    });

    it('should apply badge class to score-summary element', () => {
      const fixture = TestBed.createComponent(ScoringComponent);
      fixture.detectChanges();
      flushRequests();
      fixture.detectChanges();

      const summary = fixture.nativeElement.querySelector('.score-summary');
      expect(summary.classList.contains('score-yellow')).toBe(true);
    });
  });

  describe('checkTooltips computed', () => {
    it('should return empty record when no scoring data', () => {
      const fixture = TestBed.createComponent(ScoringComponent);
      expect(fixture.componentInstance.checkTooltips()).toEqual({});
    });

    it('should return tooltips for all 16 checks', () => {
      const fixture = TestBed.createComponent(ScoringComponent);
      fixture.detectChanges();
      flushRequests();
      fixture.detectChanges();

      const tooltips = fixture.componentInstance.checkTooltips();
      for (let i = 1; i <= 16; i++) {
        expect(tooltips[i]).toBeTruthy();
        expect(tooltips[i].length).toBeGreaterThan(0);
      }
    });

    it('should include years of data in relevant tooltip text', () => {
      const fixture = TestBed.createComponent(ScoringComponent);
      fixture.detectChanges();
      flushRequests();
      fixture.detectChanges();

      const tooltips = fixture.componentInstance.checkTooltips();
      expect(tooltips[4]).toContain('1 yrs');
      expect(tooltips[12]).toContain('1 years');
    });

    it('should render tooltip attributes in scorecard DOM', () => {
      const fixture = TestBed.createComponent(ScoringComponent);
      fixture.detectChanges();
      flushRequests();
      fixture.detectChanges();

      const tooltipSpans = fixture.nativeElement.querySelectorAll('.scorecard-table .info-icon[data-tooltip]');
      expect(tooltipSpans.length).toBe(13);
      for (const span of tooltipSpans) {
        expect(span.getAttribute('data-tooltip')!.length).toBeGreaterThan(0);
      }
    });
  });

  describe('metricRows computed', () => {
    it('should return empty array when no scoring data', () => {
      const fixture = TestBed.createComponent(ScoringComponent);
      expect(fixture.componentInstance.metricRows()).toEqual([]);
    });

    it('should return 16 metric rows', () => {
      const fixture = TestBed.createComponent(ScoringComponent);
      fixture.detectChanges();
      flushRequests();
      fixture.detectChanges();

      const rows = fixture.componentInstance.metricRows();
      expect(rows.length).toBe(16);
    });

    it('should have label, display, and tooltip on each row', () => {
      const fixture = TestBed.createComponent(ScoringComponent);
      fixture.detectChanges();
      flushRequests();
      fixture.detectChanges();

      for (const row of fixture.componentInstance.metricRows()) {
        expect(row.label).toBeTruthy();
        expect(row.display).toBeDefined();
        expect(row.tooltip).toBeTruthy();
      }
    });

    it('should render metrics table in DOM', () => {
      const fixture = TestBed.createComponent(ScoringComponent);
      fixture.detectChanges();
      flushRequests();
      fixture.detectChanges();

      const tableRows = fixture.nativeElement.querySelectorAll('.metrics-table tbody tr');
      expect(tableRows.length).toBe(16);
    });
  });

  describe('yearKeys computed', () => {
    it('should return empty array when no scoring data', () => {
      const fixture = TestBed.createComponent(ScoringComponent);
      expect(fixture.componentInstance.yearKeys()).toEqual([]);
    });

    it('should return years in reverse order', () => {
      const data = makeScoringResponse();
      data.rawDataByYear = {
        '2022': { Revenue: 100 },
        '2024': { Revenue: 300 },
        '2023': { Revenue: 200 }
      };
      const fixture = TestBed.createComponent(ScoringComponent);
      fixture.detectChanges();
      flushRequests(data);
      fixture.detectChanges();

      expect(fixture.componentInstance.yearKeys()).toEqual(['2024', '2023', '2022']);
    });
  });

  describe('rawRows computed', () => {
    it('should return empty array when no scoring data', () => {
      const fixture = TestBed.createComponent(ScoringComponent);
      expect(fixture.componentInstance.rawRows()).toEqual([]);
    });

    it('should return one row per unique concept sorted alphabetically', () => {
      const data = makeScoringResponse();
      data.rawDataByYear = {
        '2023': { Revenue: 380000000000, StockholdersEquity: 180000000000 },
        '2024': { Revenue: 400000000000, StockholdersEquity: 200000000000, Debt: 50000000000 }
      };
      const fixture = TestBed.createComponent(ScoringComponent);
      fixture.detectChanges();
      flushRequests(data);
      fixture.detectChanges();

      const rows = fixture.componentInstance.rawRows();
      expect(rows.length).toBe(3);
      expect(rows[0].concept).toBe('Debt');
      expect(rows[1].concept).toBe('Revenue');
      expect(rows[2].concept).toBe('StockholdersEquity');
    });

    it('should fill null for missing year-concept combinations', () => {
      const data = makeScoringResponse();
      data.rawDataByYear = {
        '2023': { Revenue: 380000000000 },
        '2024': { Revenue: 400000000000, Debt: 50000000000 }
      };
      const fixture = TestBed.createComponent(ScoringComponent);
      fixture.detectChanges();
      flushRequests(data);
      fixture.detectChanges();

      const rows = fixture.componentInstance.rawRows();
      const debtRow = rows.find(r => r.concept === 'Debt')!;
      expect(debtRow.values['2024']).toBe(50000000000);
      expect(debtRow.values['2023']).toBeNull();
    });

    it('should render raw data table in DOM', () => {
      const data = makeScoringResponse();
      data.rawDataByYear = {
        '2023': { Revenue: 380000000000 },
        '2024': { Revenue: 400000000000 }
      };
      const fixture = TestBed.createComponent(ScoringComponent);
      fixture.detectChanges();
      flushRequests(data);
      fixture.detectChanges();

      const tableRows = fixture.nativeElement.querySelectorAll('.raw-table tbody tr');
      expect(tableRows.length).toBe(1);
    });
  });

  describe('scorecard, stale and FX flags (E11b)', () => {
    function render(data: ScoringResponse) {
      const fixture = TestBed.createComponent(ScoringComponent);
      fixture.detectChanges();
      flushRequests(data);
      fixture.detectChanges();
      return fixture;
    }

    it('should show a scorecard badge for a financial scorecard only', () => {
      const ordinary = render(makeScoringResponse());
      expect(ordinary.nativeElement.querySelector('.score-flags .badge-financial')).toBeNull();
    });

    it('should name the financial scorecard in its badge', () => {
      const data = makeScoringResponse();
      data.scorecardName = 'Bank';
      data.financialFigures = makeFinancialFigures();
      const fixture = render(data);

      const badge = fixture.nativeElement.querySelector('.score-flags .badge-financial');
      expect(badge.textContent).toContain('Bank scorecard');
    });

    it('should flag a stale score without hiding it', () => {
      const data = makeScoringResponse();
      data.isStale = true;
      const fixture = render(data);

      expect(fixture.nativeElement.querySelector('.score-flags .badge-stale')).toBeTruthy();
      expect(fixture.nativeElement.querySelector('.score-value').textContent).toContain('8');
    });

    it('should say which rate converted the figures', () => {
      const data = makeScoringResponse();
      data.reportingCurrency = 'CAD';
      data.fxRate = 0.724;
      data.fxRateDate = '2026-10-30';
      data.fxRateSource = 'boc';
      const fixture = render(data);

      expect(fixture.componentInstance.fxLine()).toBe('Figures converted from CAD to USD at 0.7240 (2026-10-30, boc).');
      expect(fixture.nativeElement.querySelector('.score-flags .badge-fx')).toBeTruthy();
    });

    it('should explain a missing rate', () => {
      const data = makeScoringResponse();
      data.reportingCurrency = 'EUR';
      data.displayCurrency = 'EUR';
      data.fxMissing = true;
      const fixture = render(data);

      expect(fixture.componentInstance.fxLine()).toContain('No rate from EUR to USD');
      expect(fixture.componentInstance.fxLine()).toContain('amounts are in EUR');
    });

    it('should have no FX line for a USD filer', () => {
      const fixture = render(makeScoringResponse());

      expect(fixture.componentInstance.fxLine()).toBeNull();
      expect(fixture.nativeElement.querySelector('.score-flags .badge-fx')).toBeNull();
    });

    it('should show the financial figures panel only with financial figures', () => {
      const ordinary = render(makeScoringResponse());
      expect(ordinary.componentInstance.financialRows()).toEqual([]);
      expect(ordinary.nativeElement.querySelector('.financial-figures-table')).toBeNull();
    });

    it('should list the financial figures for a financial scorecard', () => {
      const data = makeScoringResponse();
      data.scorecardName = 'Insurer';
      data.financialFigures = makeFinancialFigures();
      const fixture = render(data);

      const rows = fixture.componentInstance.financialRows();
      expect(rows.length).toBeGreaterThan(10);
      expect(rows.find(r => r.label === 'Payout')!.display).toBe('0.43');
      expect(fixture.nativeElement.querySelectorAll('.financial-figures-table tbody tr').length).toBe(rows.length);
    });
  });
});
