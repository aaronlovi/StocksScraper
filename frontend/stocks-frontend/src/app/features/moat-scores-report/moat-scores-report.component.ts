import { Component, OnInit, signal, ChangeDetectionStrategy } from '@angular/core';
import { RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import {
  ApiService,
  FinancialsFilter,
  CompanyMoatScoreSummary,
  PaginationResponse
} from '../../core/services/api.service';
import { LoadingOverlayComponent } from '../../shared/components/loading-overlay/loading-overlay.component';
import { CsvExportButtonComponent } from '../../shared/components/csv-export-button/csv-export-button.component';
import { PaginationComponent } from '../../shared/components/pagination/pagination.component';
import {
  fmtCurrency as fmtCurrencyFn,
  fmtPct as fmtPctFn,
  fmtPrice as fmtPriceFn,
  scoreBadgeClass as scoreBadgeClassFn,
  rowHighlightClass as rowHighlightClassFn
} from '../../shared/format.utils';
import { SortState } from '../../shared/sort.utils';

@Component({
  selector: 'app-moat-scores-report',
  standalone: true,
  imports: [RouterLink, FormsModule, LoadingOverlayComponent, PaginationComponent, CsvExportButtonComponent],
  templateUrl: './moat-scores-report.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['../../shared/styles/report-table.css', '../../shared/styles/score-badges.css']
})
export class MoatScoresReportComponent implements OnInit {
  page = signal(1);
  pageSize = 50;
  sort = new SortState('overallScore');
  minScore: number | null = null;
  exchange: string | null = null;
  financials: FinancialsFilter = null;

  items = signal<CompanyMoatScoreSummary[]>([]);
  pagination = signal<PaginationResponse | null>(null);
  loading = signal(true);
  error = signal<string | null>(null);
  computedAt = signal<string | null>(null);

  readonly fmtCurrency = (val: number | null | undefined) => fmtCurrencyFn(val, '');
  readonly fmtPct = (val: number | null | undefined) => fmtPctFn(val, '');
  readonly fmtPrice = (val: number | null | undefined) => fmtPriceFn(val, '');
  readonly scoreBadgeClass = scoreBadgeClassFn;
  readonly rowHighlightClass = rowHighlightClassFn;

  constructor(private api: ApiService) {}

  ngOnInit(): void {
    this.fetchScores();
  }

  toggleSort(column: string): void {
    this.sort.toggle(column);
    this.page.set(1);
    this.fetchScores();
  }

  onFilterChange(): void {
    this.page.set(1);
    this.fetchScores();
  }

  goToPage(p: number): void {
    this.page.set(p);
    this.fetchScores();
  }

  fmtMarketCap(price: number | null, shares: number | null): string {
    if (price == null || shares == null) return '';
    return fmtCurrencyFn(price * shares, '');
  }

  private fetchScores(): void {
    this.loading.set(true);
    this.error.set(null);

    this.api.getMoatScoresReport({
      page: this.page(),
      pageSize: this.pageSize,
      sortBy: this.sort.sortBy,
      sortDir: this.sort.sortDir,
      minScore: this.minScore,
      exchange: this.exchange,
      financials: this.financials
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
        this.error.set('Failed to load Buffett scores report.');
        this.loading.set(false);
      }
    });
  }
}
