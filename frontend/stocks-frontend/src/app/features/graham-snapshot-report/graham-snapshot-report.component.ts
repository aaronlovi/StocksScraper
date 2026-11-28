import { Component, OnInit, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import {
  ApiService,
  CompanyScoreReturnSummary,
  PaginationResponse
} from '../../core/services/api.service';
import { LoadingOverlayComponent } from '../../shared/components/loading-overlay/loading-overlay.component';
import { CsvExportButtonComponent } from '../../shared/components/csv-export-button/csv-export-button.component';
import { PaginationComponent } from '../../shared/components/pagination/pagination.component';
import {
  ReturnsSummary,
  computeReturnsSummary,
  yahooFinanceSP500Url,
  googleFinanceSP500Url
} from '../../shared/returns-summary.utils';
import {
  fmtPrice as fmtPriceFn,
  fmtReturn as fmtReturnFn,
  fmtInvested as fmtInvestedFn,
  returnClass as returnClassFn,
  scoreBadgeClass as scoreBadgeClassFn,
  rowHighlightClass as rowHighlightClassFn
} from '../../shared/format.utils';
import { SortState } from '../../shared/sort.utils';

@Component({
  selector: 'app-graham-snapshot-report',
  standalone: true,
  imports: [RouterLink, FormsModule, LoadingOverlayComponent, PaginationComponent, CsvExportButtonComponent],
  templateUrl: './graham-snapshot-report.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: [
    './graham-snapshot-report.component.css',
    '../../shared/styles/report-table.css',
    '../../shared/styles/summary-section.css'
  ]
})
export class GrahamSnapshotReportComponent implements OnInit {
  page = signal(1);
  pageSize = 50;
  sort = new SortState('overallScore');
  minScore: number | null = 15;
  exchange: string | null = null;

  snapshotDates = signal<string[]>([]);
  asOfDate: string | null = null;

  items = signal<CompanyScoreReturnSummary[]>([]);
  pagination = signal<PaginationResponse | null>(null);
  loading = signal(true);
  error = signal<string | null>(null);
  computedAt = signal<string | null>(null);

  summary = computed<ReturnsSummary | null>(() => computeReturnsSummary(this.items()));

  readonly fmtPrice = (val: number | null | undefined) => fmtPriceFn(val, '');
  readonly fmtReturn = (val: number | null | undefined) => fmtReturnFn(val, '');
  readonly fmtInvested = (val: number | null | undefined) => fmtInvestedFn(val, '');
  readonly returnClass = returnClassFn;
  readonly scoreBadgeClass = scoreBadgeClassFn;
  readonly rowHighlightClass = (score: number, computableChecks: number) => rowHighlightClassFn(score, computableChecks, 15);

  constructor(private api: ApiService) {}

  ngOnInit(): void {
    this.api.getGrahamSnapshotDates().subscribe({
      next: dates => {
        this.snapshotDates.set(dates);
        if (dates.length === 0) {
          this.loading.set(false);
          this.error.set('No score snapshots available. Run the snapshot backfill first.');
          return;
        }
        this.asOfDate = pickDefaultSnapshotDate(dates);
        this.fetchReturns();
      },
      error: () => {
        this.error.set('Failed to load snapshot dates.');
        this.loading.set(false);
      }
    });
  }

  toggleSort(column: string): void {
    this.sort.toggle(column);
    this.page.set(1);
    this.fetchReturns();
  }

  onFilterChange(): void {
    this.page.set(1);
    this.fetchReturns();
  }

  onDateChange(value: string): void {
    this.asOfDate = value;
    this.page.set(1);
    this.fetchReturns();
  }

  goToPage(p: number): void {
    this.page.set(p);
    this.fetchReturns();
  }

  yahooFinanceUrl(): string {
    return yahooFinanceSP500Url(this.asOfDate ?? '');
  }

  googleFinanceUrl(): string {
    return googleFinanceSP500Url();
  }

  private fetchReturns(): void {
    if (!this.asOfDate) return;

    this.loading.set(true);
    this.error.set(null);

    this.api.getGrahamSnapshotReturns({
      asOfDate: this.asOfDate,
      page: this.page(),
      pageSize: this.pageSize,
      sortBy: this.sort.sortBy,
      sortDir: this.sort.sortDir,
      minScore: this.minScore,
      exchange: this.exchange
    }).subscribe({
      next: data => {
        this.items.set(data.items);
        this.pagination.set(data.pagination);
        if (data.items.length > 0) {
          this.computedAt.set(data.items[0].computedAt);
        }
        this.loading.set(false);
      },
      error: () => {
        this.error.set('Failed to load snapshot report.');
        this.loading.set(false);
      }
    });
  }
}

// Default to the snapshot closest to 6 months ago, so the page opens as a
// "how would the picks from half a year back have done" view.
export function pickDefaultSnapshotDate(dates: string[]): string {
  const target = new Date();
  target.setMonth(target.getMonth() - 6);
  const targetIso = target.toISOString().slice(0, 10);

  let best = dates[0];
  let bestDistance = Number.MAX_SAFE_INTEGER;
  for (const d of dates) {
    const distance = Math.abs(new Date(d).getTime() - new Date(targetIso).getTime());
    if (distance < bestDistance) {
      best = d;
      bestDistance = distance;
    }
  }
  return best;
}
