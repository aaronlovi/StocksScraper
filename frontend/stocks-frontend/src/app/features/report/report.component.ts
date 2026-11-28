import { Component, OnInit, signal, ChangeDetectionStrategy } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { ActivatedRoute } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { ApiService, CompanyDetail, StatementTreeNode } from '../../core/services/api.service';
import { TreeTableComponent } from '../../shared/components/tree-table/tree-table.component';
import { BreadcrumbComponent, BreadcrumbSegment } from '../../shared/components/breadcrumb/breadcrumb.component';
import { CompanyHeaderComponent } from '../../shared/components/company-header/company-header.component';

interface RoleOption {
  roleName: string;
  rootLabel: string;
}

@Component({
  selector: 'app-report',
  standalone: true,
  imports: [FormsModule, TreeTableComponent, BreadcrumbComponent, CompanyHeaderComponent],
  templateUrl: './report.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./report.component.css']
})
export class ReportComponent implements OnInit {
  cik = '';
  submissionId = 0;
  concept = '';
  breadcrumbSegments: BreadcrumbSegment[] = [];
  selectedYear: number | null = null;
  selectedRole: string | null = null;
  yearOptions = Array.from({ length: 15 }, (_, i) => 2025 - i);

  company = signal<CompanyDetail | null>(null);
  treeData = signal<StatementTreeNode | null>(null);
  treeNodes = signal<StatementTreeNode[]>([]);
  availableRoles = signal<RoleOption[]>([]);
  noData = signal(false);
  error = signal<string | null>(null);

  constructor(
    private route: ActivatedRoute,
    private api: ApiService,
    private titleService: Title
  ) {}

  ngOnInit(): void {
    const params = this.route.snapshot.paramMap;
    this.cik = params.get('cik') ?? '';
    this.submissionId = parseInt(params.get('submissionId') ?? '0', 10);
    this.concept = params.get('concept') ?? '';
    this.breadcrumbSegments = [
      { label: 'Home', route: '/dashboard' },
      { label: this.cik, route: ['/company', this.cik] },
      { label: this.concept }
    ];

    const queryParams = this.route.snapshot.queryParamMap;
    const roleName = queryParams.get('roleName');
    if (roleName) {
      this.selectedRole = roleName;
    }

    this.api.getCompany(this.cik).subscribe({
      next: data => {
        this.company.set(data);
        const ticker = data.tickers.length > 0 ? data.tickers[0].ticker : ('CIK ' + data.cik);
        this.titleService.setTitle('Stocks - ' + ticker);
      }
    });

    this.loadStatement();
  }

  onYearChange(): void {
    this.treeData.set(null);
    this.treeNodes.set([]);
    this.noData.set(false);
    this.error.set(null);
    this.loadStatement();
  }

  selectRole(roleName: string): void {
    this.selectedRole = roleName;
    this.availableRoles.set([]);
    this.loadStatement();
  }

  private loadStatement(): void {
    this.api.getStatement(this.cik, this.submissionId, this.concept,
      this.selectedYear ?? undefined, this.selectedRole ?? undefined
    ).subscribe({
      next: data => {
        const isEmpty = !data || (!data.value && (!data.children || data.children.length === 0));
        if (isEmpty) {
          this.noData.set(true);
          return;
        }
        this.treeData.set(data);
        this.treeNodes.set(data.children ?? [data]);
      },
      error: (err: HttpErrorResponse) => {
        if (err.status === 300 && err.error?.roles) {
          this.availableRoles.set(err.error.roles);
        } else {
          this.error.set('Failed to load statement.');
        }
      }
    });
  }
}
