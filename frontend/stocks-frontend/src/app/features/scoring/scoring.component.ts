import { Component, OnInit, computed, signal, ChangeDetectionStrategy } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { ActivatedRoute } from '@angular/router';
import { DecimalPipe } from '@angular/common';
import {
  ApiService,
  ArRevenueRow,
  CompanyDetail,
  ScoringResponse,
} from '../../core/services/api.service';
import { computeSparkline, SparklineData } from '../../shared/sparkline.utils';
import { checkTooltips } from './scorecard-tooltips';
import { fxNote } from '../../shared/fx.utils';
import { SparklineChartComponent } from '../../shared/components/sparkline-chart/sparkline-chart.component';
import { fmtCurrency, fmtPct, fmtRatio, fmtPrice, formatAbbrev } from '../../shared/format.utils';
import { BreadcrumbComponent, BreadcrumbSegment } from '../../shared/components/breadcrumb/breadcrumb.component';
import { CompanyHeaderComponent, CompanyHeaderLink } from '../../shared/components/company-header/company-header.component';

@Component({
  selector: 'app-scoring',
  standalone: true,
  imports: [DecimalPipe, SparklineChartComponent, BreadcrumbComponent, CompanyHeaderComponent],
  templateUrl: './scoring.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./scoring.component.css', '../../shared/styles/info-tooltip.css', '../../shared/styles/score-badges.css']
})
export class ScoringComponent implements OnInit {
  cik = '';
  breadcrumbSegments: BreadcrumbSegment[] = [];
  company = signal<CompanyDetail | null>(null);
  scoring = signal<ScoringResponse | null>(null);
  loading = signal(true);
  error = signal<string | null>(null);
  arRevenueRows = signal<ArRevenueRow[]>([]);

  headerLinks = computed<CompanyHeaderLink[]>(() => {
    const c = this.company();
    if (!c) return [];
    const links: CompanyHeaderLink[] = [
      { label: 'Filings', routerLink: '/company/' + this.cik },
      { label: 'Buffett Score', routerLink: '/company/' + this.cik + '/moat-scoring' },
    ];
    if (c.tickers.length > 0) {
      links.push({ label: 'Yahoo Finance', href: 'https://finance.yahoo.com/quote/' + c.tickers[0].ticker });
      links.push({ label: 'Google Finance', href: 'https://www.google.com/finance/quote/' + c.tickers[0].ticker + ':' + c.tickers[0].exchange });
    }
    return links;
  });

  readonly formatAbbrev = formatAbbrev;
  readonly formatArPctTooltip = (v: number) => v.toFixed(1) + '%';
  readonly formatArPct = (value: number) => (value * 100).toFixed(1) + '%';
  readonly formatAbbrevTooltip = (v: number) => formatAbbrev(v);

  workingCapital = computed(() => {
    const s = this.scoring();
    if (!s?.rawDataByYear) return null;
    const raw = s.rawDataByYear;
    const years = Object.keys(raw).sort();
    const sparkData: { label: string; value: number }[] = [];
    const rows: { year: string; display: string }[] = [];
    const hasCurrent = years.some(yr => raw[yr]['AssetsCurrent'] != null && raw[yr]['LiabilitiesCurrent'] != null);
    const assetsKey = hasCurrent ? 'AssetsCurrent' : 'Assets';
    const liabilitiesKey = hasCurrent ? 'LiabilitiesCurrent' : 'Liabilities';
    for (const yr of years) {
      const assets = raw[yr][assetsKey] ?? null;
      const liabilities = raw[yr][liabilitiesKey] ?? null;
      if (assets != null && liabilities != null) {
        const wc = assets - liabilities;
        rows.push({ year: yr, display: formatAbbrev(wc) });
        sparkData.push({ label: yr, value: wc });
      } else {
        rows.push({ year: yr, display: '\u2014' });
      }
    }
    rows.reverse();
    if (rows.length === 0) return null;
    const label = hasCurrent ? 'Net Assets (Current)' : 'Net Assets (Non-Current)';
    const tooltip = hasCurrent
      ? 'Current Assets minus Current Liabilities (working capital). Positive values mean the company can cover short-term obligations.'
      : 'Total Assets minus Total Liabilities (net assets). Falls back to totals when current/non-current breakdown is not reported.';
    return {
      label,
      tooltip,
      rows,
      sparkline: computeSparkline(sparkData, { yAxisFormat: 'currency', forceZero: !hasCurrent })
    };
  });

  sparklineData = computed<SparklineData | null>(() => {
    const rows = this.arRevenueRows();
    const chronological = [...rows].reverse();
    const sparkData: { label: string; value: number }[] = [];
    for (const row of chronological) {
      if (row.ratio != null) {
        sparkData.push({ label: '' + row.year, value: row.ratio * 100 });
      }
    }
    return computeSparkline(sparkData, { yAxisFormat: 'percent' });
  });

  scoreBadge = computed(() => {
    const s = this.scoring();
    if (!s) return '';
    if (s.overallScore >= 10) return 'score-green';
    if (s.overallScore >= 7) return 'score-yellow';
    return 'score-red';
  });

  checkTooltips = computed<Record<number, string>>(() => {
    const s = this.scoring();
    return s ? checkTooltips(s) : {};
  });

  /** The financial scorecard's name for its badge; null on the ordinary scorecard. */
  scorecardBadge = computed<string | null>(() => {
    const s = this.scoring();
    if (!s || s.scorecardName === 'Ordinary') return null;
    return s.scorecardName + ' scorecard';
  });

  /** How the figures reached the price currency: the rate used, or why there is none; null for a USD filer. */
  fxLine = computed<string | null>(() => {
    const s = this.scoring();
    return s ? fxNote(s) : null;
  });

  /** The financial scorecard's figures (LLD 6.7); empty on the ordinary scorecard. */
  financialRows = computed<{ label: string; display: string; tooltip: string }[]>(() => {
    const f = this.scoring()?.financialFigures;
    if (!f) return [];
    return [
      { label: 'Avg Net Income to Common', display: fmtCurrency(f.averageNetIncome), tooltip: 'Mean net income to common, less sale gains' },
      { label: 'Avg Economic Earnings', display: fmtCurrency(f.averageEconomicEarnings), tooltip: 'Mean equity growth + common dividends − net issuance, less sale gains' },
      { label: 'Avg Common Dividends', display: fmtCurrency(f.averageCommonDividends), tooltip: 'Mean common dividends paid' },
      { label: 'Latest Net Income', display: fmtCurrency(f.latestNetIncome), tooltip: 'Banks and lenders: the newest year\'s net income, when it counts' },
      { label: 'Lower Earnings', display: fmtCurrency(f.lowerEarnings), tooltip: 'The lower of the two averages (banks and lenders: also the latest net income)' },
      { label: 'ROE on Net Income', display: fmtPct(f.roeNetIncome.value), tooltip: 'Σ net income / Σ average common equity over ' + f.roeNetIncome.enteringYears + ' yrs' },
      { label: 'ROE on Economic Earnings', display: fmtPct(f.roeEconomic.value), tooltip: 'Σ economic earnings / Σ average common equity over ' + f.roeEconomic.enteringYears + ' yrs' },
      { label: 'Book Multiple', display: fmtRatio(f.bookMultiple), tooltip: 'The price-to-tangible-equity multiple F-3 allows, 0 to 3, from the two ROEs' },
      { label: 'Payout', display: fmtRatio(f.payout), tooltip: 'Avg common dividends / lower earnings' },
      { label: 'Quality', display: fmtRatio(f.quality), tooltip: 'Σ economic earnings / Σ net income over ' + f.qualityYears + ' yrs' },
      { label: 'Growth', display: fmtPct(f.growth != null ? f.growth * 100 : null), tooltip: 'Yearly growth of the economic-earnings index over ' + f.growthYears + ' yrs' },
      { label: 'Consistency', display: f.consistencyPassingYears + ' of ' + f.consistencyYears, tooltip: 'Newest years (up to 5) whose return passes' },
      { label: 'Equity / Assets', display: fmtPct(f.equityToAssetsPct), tooltip: 'Equity / (total assets − separate account assets)' },
      { label: 'Tangible Common Equity', display: fmtCurrency(f.tangibleCommonEquity), tooltip: 'Equity − preferred − goodwill − intangibles' },
    ];
  });

  metricRows = computed<{ label: string; display: string; tooltip: string }[]>(() => {
    const m = this.scoring()?.metrics;
    const s = this.scoring();
    if (!m || !s) return [];
    const n = s.yearsOfData;
    const shares = formatAbbrev(s.sharesOutstanding).replace('$', '');
    return [
      { label: 'Book Value', display: fmtCurrency(m.bookValue), tooltip: 'Equity − Goodwill − Intangibles' },
      { label: 'Market Cap', display: fmtCurrency(m.marketCap), tooltip: 'Price × Shares = ' + fmtPrice(s.pricePerShare) + ' × ' + shares },
      { label: 'Debt / Equity', display: fmtRatio(m.debtToEquityRatio), tooltip: 'Total Debt / Stockholders\' Equity' },
      { label: 'Price / Book', display: fmtRatio(m.priceToBookRatio), tooltip: 'Market Cap / Book Value' },
      { label: 'Debt / Book', display: fmtRatio(m.debtToBookRatio), tooltip: 'Total Debt / Book Value' },
      { label: 'Adjusted Retained Earnings', display: fmtCurrency(m.adjustedRetainedEarnings), tooltip: 'RE + Total Dividends − Stock Issuance − Preferred Issuance' },
      { label: 'Oldest Retained Earnings', display: fmtCurrency(m.oldestRetainedEarnings), tooltip: 'Retained Earnings from oldest year in dataset' },
      { label: 'Avg Net Cash Flow', display: fmtCurrency(m.averageNetCashFlow), tooltip: 'Avg annual: Change in Cash − Net Debt (incl. short-term) − Net Stock − Net Preferred Issuance (' + n + ' yrs)' },
      { label: 'Avg Owner Earnings', display: fmtCurrency(m.averageOwnerEarnings), tooltip: 'Avg annual: Net Income + D&A + Deferred Tax + Non-Cash − CapEx + WC Change (' + n + ' yrs)' },
      { label: 'Avg ROE (CF)', display: fmtPct(m.averageRoeCF), tooltip: 'Σ (Net Cash Flow + Dividends) / Σ Avg Equity (' + n + ' yrs; avg equity = (opening + closing) / 2)' },
      { label: 'Avg ROE (OE)', display: fmtPct(m.averageRoeOE), tooltip: 'Σ Owner Earnings / Σ Avg Equity (' + n + ' yrs; avg equity = (opening + closing) / 2)' },
      { label: 'Est. Return (CF)', display: fmtPct(m.estimatedReturnCF), tooltip: '(Avg NCF + Dividends) / Market Cap (NCF is after dividends paid)' },
      { label: 'Est. Return (OE)', display: fmtPct(m.estimatedReturnOE), tooltip: 'Lower of avg and latest OE / Market Cap (OE is before dividends)' },
      { label: 'Current Dividends Paid', display: fmtCurrency(m.currentDividendsPaid), tooltip: 'Dividends from most recent fiscal year' },
      { label: 'Max Buy Price', display: fmtPrice(s.maxBuyPrice), tooltip: s.scorecardName === 'Ordinary'
          ? 'min(3 × Book, 12.5 × (Avg NCF + Avg Dividends), 12.5 × lower of avg and latest OE) / Shares'
          : 'min(Book Multiple × Tangible Common Equity, 12.5 × Lower Earnings) / Shares' },
      { label: '% Upside', display: fmtPct(s.percentageUpside), tooltip: '(Max Buy Price − Current Price) / Current Price' },
    ];
  });

  yearKeys = computed<string[]>(() => {
    const raw = this.scoring()?.rawDataByYear;
    if (!raw) return [];
    return Object.keys(raw).sort().reverse();
  });

  rawRows = computed<{ concept: string; values: Record<string, number | null> }[]>(() => {
    const raw = this.scoring()?.rawDataByYear;
    if (!raw) return [];
    const years = this.yearKeys();
    const conceptSet = new Set<string>();
    for (const yr of years) {
      for (const key of Object.keys(raw[yr])) {
        conceptSet.add(key);
      }
    }
    const concepts = Array.from(conceptSet).sort();
    return concepts.map(concept => {
      const values: Record<string, number | null> = {};
      for (const yr of years) {
        values[yr] = raw[yr][concept] ?? null;
      }
      return { concept, values };
    });
  });

  constructor(
    private route: ActivatedRoute,
    private api: ApiService,
    private titleService: Title
  ) {}

  ngOnInit(): void {
    this.cik = this.route.snapshot.paramMap.get('cik') ?? '';
    this.breadcrumbSegments = [
      { label: 'Home', route: '/dashboard' },
      { label: this.cik, route: ['/company', this.cik] },
      { label: 'Graham Score' }
    ];
    if (!this.cik) {
      this.loading.set(false);
      this.error.set('No CIK provided.');
      return;
    }

    this.api.getCompany(this.cik).subscribe({
      next: data => {
        this.company.set(data);
        const ticker = data.tickers.length > 0 ? data.tickers[0].ticker : ('CIK ' + data.cik);
        this.titleService.setTitle('Stocks - ' + ticker);
      },
      error: () => {}
    });

    this.api.getScoring(this.cik).subscribe({
      next: data => {
        this.scoring.set(data);
        this.loading.set(false);
      },
      error: () => {
        this.error.set('Failed to load scoring data.');
        this.loading.set(false);
      }
    });

    this.api.getArRevenue(this.cik).subscribe({
      next: data => this.arRevenueRows.set(data),
      error: () => {}
    });
  }

  formatValue(val: number | null, threshold?: string): string {
    if (val == null) return '';
    if (threshold && threshold.includes('%')) return val.toFixed(2) + '%';
    if (Math.abs(val) >= 1_000_000_000_000) return (val / 1_000_000_000_000).toFixed(2) + 'T';
    if (Math.abs(val) >= 1_000_000_000) return (val / 1_000_000_000).toFixed(2) + 'B';
    if (Math.abs(val) >= 1_000_000) return (val / 1_000_000).toFixed(2) + 'M';
    if (Math.abs(val) >= 1_000) return (val / 1_000).toFixed(2) + 'K';
    return val.toFixed(4);
  }
}
