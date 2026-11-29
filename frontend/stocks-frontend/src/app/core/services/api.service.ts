import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';

export interface CompanyDetail {
  companyId: number;
  cik: number;
  dataSource: string;
  companyName: string | null;
  latestPrice: number | null;
  latestPriceDate: string | null;
  tickers: { ticker: string; exchange: string }[];
}

export interface SubmissionItem {
  submissionId: number;
  filingType: string;
  filingCategory: string;
  reportDate: string;
  filingReference: string;
}

export interface CompanySearchResult {
  companyId: number;
  cik: string;
  companyName: string;
  ticker: string | null;
  exchange: string | null;
  latestPrice: number | null;
  latestPriceDate: string | null;
}

export interface PaginationResponse {
  pageNumber: number;
  totalItems: number;
  totalPages: number;
}

export interface PaginatedResponse<T> {
  items: T[];
  pagination: PaginationResponse;
}

export interface DashboardStats {
  totalCompanies: number;
  totalSubmissions: number;
  totalDataPoints: number;
  earliestFilingDate: string | null;
  latestFilingDate: string | null;
  companiesWithPriceData: number;
  submissionsByFilingType: Record<string, number>;
}

export interface StatementListItem {
  roleName: string;
  rootConceptName: string;
  rootLabel: string;
}

export interface StatementTreeNode {
  conceptName: string;
  label: string;
  documentation?: string | null;
  value: string | null;
  children?: StatementTreeNode[];
}

export interface TypeaheadResult {
  text: string;
  type: string;
  cik: string;
}

export interface ScoringCheckResponse {
  checkNumber: number;
  name: string;
  computedValue: number | null;
  threshold: string;
  result: 'pass' | 'fail' | 'na';
}

export interface DerivedMetricsResponse {
  bookValue: number | null;
  marketCap: number | null;
  debtToEquityRatio: number | null;
  priceToBookRatio: number | null;
  debtToBookRatio: number | null;
  adjustedRetainedEarnings: number | null;
  oldestRetainedEarnings: number | null;
  averageNetCashFlow: number | null;
  averageOwnerEarnings: number | null;
  averageRoeCF: number | null;
  averageRoeOE: number | null;
  estimatedReturnCF: number | null;
  estimatedReturnOE: number | null;
  currentDividendsPaid: number | null;
}

export interface CompanyScoreSummary {
  companyId: number;
  cik: string;
  companyName: string | null;
  ticker: string | null;
  exchange: string | null;
  overallScore: number;
  computableChecks: number;
  yearsOfData: number;
  bookValue: number | null;
  marketCap: number | null;
  debtToEquityRatio: number | null;
  priceToBookRatio: number | null;
  debtToBookRatio: number | null;
  adjustedRetainedEarnings: number | null;
  averageNetCashFlow: number | null;
  averageOwnerEarnings: number | null;
  averageRoeCF: number | null;
  averageRoeOE: number | null;
  estimatedReturnCF: number | null;
  estimatedReturnOE: number | null;
  pricePerShare: number | null;
  priceDate: string | null;
  sharesOutstanding: number | null;
  currentDividendsPaid: number | null;
  maxBuyPrice: number | null;
  percentageUpside: number | null;
  computedAt: string;
  /** SEC SIC code and description; isFinancial = a SIC in the financial group map (set by the API). */
  sicCode?: number | null;
  sicDescription?: string | null;
  isFinancial?: boolean;
  /** The scorecard the stored checks come from; null on a row from before the core. */
  scorecardName?: ScorecardName | null;
  shared?: SharedScoreFieldsResponse | null;
}

export type FinancialsFilter = 'only' | 'exclude' | null;

export interface ScoresReportParams {
  page: number;
  pageSize: number;
  sortBy: string;
  sortDir: string;
  minScore: number | null;
  exchange: string | null;
  financials?: FinancialsFilter;
  scorecard?: ScorecardFilter;
}

export interface ArRevenueRow {
  year: number;
  accountsReceivable: number | null;
  revenue: number | null;
  ratio: number | null;
  arConceptUsed: string | null;
  revenueConceptUsed: string | null;
}

/** The scorecard a value score's checks come from (the shared core's names). */
export type ScorecardName = 'Ordinary' | 'Bank' | 'Lender' | 'Insurer' | 'Investment';

/** The scores list's scorecard filter values (the API matches them without case). */
export type ScorecardFilter = 'ordinary' | 'bank' | 'lender' | 'insurer' | 'investment' | null;

/** One of the core's ROE results (the fields the page reads). */
export interface RoeResultResponse {
  value: number | null;
  signFail: boolean;
  enteringYears: number;
}

/** The core's financial scorecard figures, in the page's display currency; null on the ordinary scorecard. */
export interface FinancialFiguresResponse {
  averageNetIncome: number | null;
  averageEconomicEarnings: number | null;
  averageCommonDividends: number | null;
  latestNetIncome: number | null;
  lowerEarnings: number | null;
  roeNetIncome: RoeResultResponse;
  roeEconomic: RoeResultResponse;
  bookMultiple: number | null;
  payout: number | null;
  quality: number | null;
  qualityYears: number;
  qualityDenominatorNonPositive: boolean;
  growth: number | null;
  growthYears: number;
  consistencyYears: number;
  consistencyPassingYears: number;
  equityToAssetsPct: number | null;
  netAssetsNonPositive: boolean;
  tangibleCommonEquity: number | null;
}

/** A stored score row's shared core fields (V025); absent or null on rows from before the core. */
export interface SharedScoreFieldsResponse {
  isStale: boolean;
  fxMissing: boolean;
  reportingCurrency: string;
  fxRate: number | null;
  fxRateDate: string | null;
  fxRateSource: string | null;
}

export interface ScoringResponse {
  rawDataByYear: Record<string, Record<string, number>>;
  metrics: DerivedMetricsResponse;
  scorecard: ScoringCheckResponse[];
  overallScore: number;
  computableChecks: number;
  yearsOfData: number;
  pricePerShare: number | null;
  priceDate: string | null;
  sharesOutstanding: number | null;
  maxBuyPrice: number | null;
  percentageUpside: number | null;
  scorecardName: ScorecardName;
  isStale: boolean;
  fxMissing: boolean;
  reportingCurrency: string;
  displayCurrency: string;
  fxRate: number | null;
  fxRateDate: string | null;
  fxRateSource: string | null;
  financialFigures: FinancialFiguresResponse | null;
}

export interface MoatDerivedMetricsResponse {
  averageGrossMargin: number | null;
  averageOperatingMargin: number | null;
  averageRoeCF: number | null;
  averageRoeOE: number | null;
  revenueCagr: number | null;
  capexRatio: number | null;
  interestCoverage: number | null;
  debtToEquityRatio: number | null;
  estimatedReturnOE: number | null;
  currentDividendsPaid: number | null;
  marketCap: number | null;
  pricePerShare: number | null;
  positiveOeYears: number;
  totalOeYears: number;
  capitalReturnYears: number;
  totalCapitalReturnYears: number;
}

export interface MoatYearMetrics {
  year: number;
  grossMarginPct: number | null;
  operatingMarginPct: number | null;
  roeCfPct: number | null;
  roeOePct: number | null;
  revenue: number | null;
}

export interface MoatScoringResponse {
  rawDataByYear: Record<string, Record<string, number>>;
  metrics: MoatDerivedMetricsResponse;
  scorecard: ScoringCheckResponse[];
  trendData: MoatYearMetrics[];
  overallScore: number;
  computableChecks: number;
  yearsOfData: number;
  pricePerShare: number | null;
  priceDate: string | null;
  sharesOutstanding: number | null;
}

export interface CompanyMoatScoreSummary {
  companyId: number;
  cik: string;
  companyName: string | null;
  ticker: string | null;
  exchange: string | null;
  overallScore: number;
  computableChecks: number;
  yearsOfData: number;
  averageGrossMargin: number | null;
  averageOperatingMargin: number | null;
  averageRoeCF: number | null;
  averageRoeOE: number | null;
  estimatedReturnOE: number | null;
  revenueCagr: number | null;
  capexRatio: number | null;
  interestCoverage: number | null;
  debtToEquityRatio: number | null;
  pricePerShare: number | null;
  priceDate: string | null;
  sharesOutstanding: number | null;
  computedAt: string;
  /** SEC SIC code and description; isFinancial = a SIC in the financial group map (set by the API). */
  sicCode?: number | null;
  sicDescription?: string | null;
  isFinancial?: boolean;
}

export interface CompanyScoreReturnSummary {
  companyId: number;
  cik: string;
  companyName: string | null;
  ticker: string | null;
  exchange: string | null;
  overallScore: number;
  computableChecks: number;
  pricePerShare: number | null;
  totalReturnPct: number | null;
  annualizedReturnPct: number | null;
  currentValueOf1000: number | null;
  startDate: string | null;
  endDate: string | null;
  startPrice: number | null;
  endPrice: number | null;
  computedAt: string;
}

export interface ReturnsReportParams {
  startDate: string;
  page: number;
  pageSize: number;
  sortBy: string;
  sortDir: string;
  minScore: number | null;
  minChecks: number | null;
  exchange: string | null;
}

export interface SnapshotReturnsParams {
  asOfDate: string;
  page: number;
  pageSize: number;
  sortBy: string;
  sortDir: string;
  minScore: number | null;
  exchange: string | null;
}

export interface GrahamBacktestConstituent {
  companyId: number;
  cik: string;
  companyName: string | null;
  ticker: string | null;
  exchange: string | null;
  startPrice: number | null;
  startPriceDate: string | null;
  endPrice: number | null;
  endPriceDate: string | null;
  periodReturnPct: number | null;
  entered: boolean;
  left: boolean;
  enteredTrigger: 'filing' | 'price' | null;
  leftTrigger: 'filing' | 'price' | null;
}

export interface GrahamBacktestPeriod {
  startDate: string;
  endDate: string;
  constituentCount: number;
  portfolioReturnPct: number;
  cumulativeValue: number;
  benchmarkReturnPct: number | null;
  benchmarkCumulativeValue: number | null;
  constituents: GrahamBacktestConstituent[];
}

export interface GrahamBacktestSummary {
  firstDate: string;
  lastDate: string;
  periodCount: number;
  averageConstituents: number;
  totalReturnPct: number;
  annualizedReturnPct: number | null;
  finalValue: number;
  benchmarkTotalReturnPct: number | null;
  benchmarkAnnualizedReturnPct: number | null;
  benchmarkFinalValue: number | null;
  benchmarkTicker: string;
  minScore: number;
}

export interface GrahamBacktestReport {
  summary: GrahamBacktestSummary;
  periods: GrahamBacktestPeriod[];
}

export interface PortfolioRecommendation {
  ticker: string;
  companyId: number;
  cik: string;
  companyName: string | null;
  action: 'buy' | 'sell' | 'hold' | 'unknown';
  overallScore: number | null;
  computableChecks: number | null;
  pricePerShare: number | null;
  priceDate: string | null;
  trigger: 'filing' | 'price' | null;
  reasons: string[];
}

export interface PortfolioAdvisorReport {
  scoresComputedAt: string | null;
  baselineSnapshotDate: string | null;
  sells: PortfolioRecommendation[];
  buys: PortfolioRecommendation[];
  holds: PortfolioRecommendation[];
  unknowns: PortfolioRecommendation[];
}

@Injectable({ providedIn: 'root' })
export class ApiService {
  constructor(private http: HttpClient) {}

  getCompany(cik: string): Observable<CompanyDetail> {
    return this.http.get<CompanyDetail>(`/api/companies/${cik}`);
  }

  getSubmissions(cik: string): Observable<{ items: SubmissionItem[] }> {
    return this.http.get<{ items: SubmissionItem[] }>(`/api/companies/${cik}/submissions`);
  }

  searchCompanies(query: string, page: number, pageSize: number): Observable<PaginatedResponse<CompanySearchResult>> {
    return this.http.get<PaginatedResponse<CompanySearchResult>>(
      `/api/search?q=${encodeURIComponent(query)}&page=${page}&pageSize=${pageSize}`
    );
  }

  getDashboardStats(): Observable<DashboardStats> {
    return this.http.get<DashboardStats>('/api/dashboard/stats');
  }

  listStatements(cik: string, submissionId: number): Observable<StatementListItem[]> {
    return this.http.get<StatementListItem[]>(
      `/api/companies/${cik}/submissions/${submissionId}/statements`
    );
  }

  getStatement(cik: string, submissionId: number, concept: string, taxonomyYear?: number, roleName?: string): Observable<StatementTreeNode> {
    const params: string[] = [];
    if (taxonomyYear) params.push(`taxonomyYear=${taxonomyYear}`);
    if (roleName) params.push(`roleName=${encodeURIComponent(roleName)}`);
    let url = `/api/companies/${cik}/submissions/${submissionId}/statements/${concept}`;
    if (params.length > 0) url += '?' + params.join('&');
    return this.http.get<StatementTreeNode>(url);
  }

  getTypeahead(query: string): Observable<TypeaheadResult[]> {
    return this.http.get<TypeaheadResult[]>(`/api/typeahead?q=${encodeURIComponent(query)}`);
  }

  getArRevenue(cik: string): Observable<ArRevenueRow[]> {
    return this.http.get<ArRevenueRow[]>(`/api/companies/${cik}/ar-revenue`);
  }

  getScoring(cik: string): Observable<ScoringResponse> {
    return this.http.get<ScoringResponse>(`/api/companies/${cik}/scoring`);
  }

  getScoresReport(params: ScoresReportParams): Observable<PaginatedResponse<CompanyScoreSummary>> {
    const parts: string[] = [
      `page=${params.page}`,
      `pageSize=${params.pageSize}`,
      `sortBy=${params.sortBy}`,
      `sortDir=${params.sortDir}`
    ];
    if (params.minScore != null) parts.push(`minScore=${params.minScore}`);
    if (params.exchange != null) parts.push(`exchange=${encodeURIComponent(params.exchange)}`);
    if (params.financials != null) parts.push(`financials=${params.financials}`);
    if (params.scorecard != null) parts.push(`scorecard=${params.scorecard}`);
    return this.http.get<PaginatedResponse<CompanyScoreSummary>>(
      `/api/reports/scores?${parts.join('&')}`
    );
  }

  getMoatScoring(cik: string): Observable<MoatScoringResponse> {
    return this.http.get<MoatScoringResponse>(`/api/companies/${cik}/moat-scoring`);
  }

  getMoatScoresReport(params: ScoresReportParams): Observable<PaginatedResponse<CompanyMoatScoreSummary>> {
    const parts: string[] = [
      `page=${params.page}`,
      `pageSize=${params.pageSize}`,
      `sortBy=${params.sortBy}`,
      `sortDir=${params.sortDir}`
    ];
    if (params.minScore != null) parts.push(`minScore=${params.minScore}`);
    if (params.exchange != null) parts.push(`exchange=${encodeURIComponent(params.exchange)}`);
    if (params.financials != null) parts.push(`financials=${params.financials}`);
    return this.http.get<PaginatedResponse<CompanyMoatScoreSummary>>(
      `/api/reports/moat-scores?${parts.join('&')}`
    );
  }

  getGrahamReturns(params: ReturnsReportParams): Observable<PaginatedResponse<CompanyScoreReturnSummary>> {
    const parts: string[] = [
      `startDate=${params.startDate}`,
      `page=${params.page}`,
      `pageSize=${params.pageSize}`,
      `sortBy=${params.sortBy}`,
      `sortDir=${params.sortDir}`
    ];
    if (params.minScore != null) parts.push(`minScore=${params.minScore}`);
    if (params.exchange != null) parts.push(`exchange=${encodeURIComponent(params.exchange)}`);
    return this.http.get<PaginatedResponse<CompanyScoreReturnSummary>>(
      `/api/reports/graham-returns?${parts.join('&')}`
    );
  }

  getGrahamSnapshotDates(): Observable<string[]> {
    return this.http.get<string[]>(`/api/reports/graham-snapshot-dates`);
  }

  getGrahamSnapshotReturns(params: SnapshotReturnsParams): Observable<PaginatedResponse<CompanyScoreReturnSummary>> {
    const parts: string[] = [
      `asOfDate=${params.asOfDate}`,
      `page=${params.page}`,
      `pageSize=${params.pageSize}`,
      `sortBy=${params.sortBy}`,
      `sortDir=${params.sortDir}`
    ];
    if (params.minScore != null) parts.push(`minScore=${params.minScore}`);
    if (params.exchange != null) parts.push(`exchange=${encodeURIComponent(params.exchange)}`);
    return this.http.get<PaginatedResponse<CompanyScoreReturnSummary>>(
      `/api/reports/graham-snapshot?${parts.join('&')}`
    );
  }

  getGrahamBacktest(
    minScore: number | null,
    interval: 'monthly' | 'weekly' = 'monthly',
    policy: 'all' | 'filing' | 'price' = 'all',
    confirm = false,
    financials: FinancialsFilter = null
  ): Observable<GrahamBacktestReport> {
    const parts: string[] = [`interval=${interval}`, `policy=${policy}`, `confirm=${confirm}`];
    if (minScore != null) parts.push(`minScore=${minScore}`);
    if (financials != null) parts.push(`financials=${financials}`);
    return this.http.get<GrahamBacktestReport>(`/api/reports/graham-backtest?${parts.join('&')}`);
  }

  getPortfolioAdvice(tickers: string[]): Observable<PortfolioAdvisorReport> {
    return this.http.post<PortfolioAdvisorReport>(`/api/reports/portfolio-advisor`, { tickers });
  }

  getBuffettReturns(params: ReturnsReportParams): Observable<PaginatedResponse<CompanyScoreReturnSummary>> {
    const parts: string[] = [
      `startDate=${params.startDate}`,
      `page=${params.page}`,
      `pageSize=${params.pageSize}`,
      `sortBy=${params.sortBy}`,
      `sortDir=${params.sortDir}`
    ];
    if (params.minScore != null) parts.push(`minScore=${params.minScore}`);
    if (params.minChecks != null) parts.push(`minChecks=${params.minChecks}`);
    if (params.exchange != null) parts.push(`exchange=${encodeURIComponent(params.exchange)}`);
    return this.http.get<PaginatedResponse<CompanyScoreReturnSummary>>(
      `/api/reports/buffett-returns?${parts.join('&')}`
    );
  }
}
