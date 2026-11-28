import { Component, OnInit, signal, ChangeDetectionStrategy } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { ApiService, CompanySearchResult, PaginationResponse } from '../../core/services/api.service';
import { PaginationComponent } from '../../shared/components/pagination/pagination.component';

@Component({
  selector: 'app-search',
  standalone: true,
  imports: [FormsModule, RouterLink, PaginationComponent],
  templateUrl: './search.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./search.component.css']
})
export class SearchComponent implements OnInit {
  query = '';
  page = signal(1);
  pageSize = 25;
  results = signal<CompanySearchResult[]>([]);
  pagination = signal<PaginationResponse | null>(null);
  searched = signal(false);

  constructor(
    private api: ApiService,
    private route: ActivatedRoute,
    private router: Router
  ) {}

  ngOnInit(): void {
    this.route.queryParams.subscribe(params => {
      const q = params['q'] ?? '';
      const p = parseInt(params['page'] ?? '1', 10);
      if (q) {
        this.query = q;
        this.page.set(p);
        this.fetchResults();
      }
    });
  }

  // The query-param subscription fetches when the URL changes; fetch here only when it won't.
  doSearch(): void {
    this.showPage({ q: this.query, page: 1 });
  }

  goToPage(p: number): void {
    this.showPage({ q: this.query, page: p });
  }

  private showPage(target: { q: string; page: number }): void {
    const current = this.route.snapshot.queryParams;
    const unchanged = (current['q'] ?? '') === target.q
      && parseInt(current['page'] ?? '1', 10) === target.page;
    this.page.set(target.page);
    if (unchanged || !target.q) {
      this.fetchResults();
      return;
    }
    this.router.navigate([], { queryParams: target, queryParamsHandling: 'merge' });
  }

  private fetchResults(): void {
    this.api.searchCompanies(this.query, this.page(), this.pageSize).subscribe({
      next: data => {
        this.results.set(data.items);
        this.pagination.set(data.pagination);
        this.searched.set(true);
      }
    });
  }
}
