import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { SearchComponent } from './search.component';

describe('SearchComponent', () => {
  let httpMock: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [SearchComponent],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting()
      ]
    }).compileComponents();
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('should create', () => {
    const fixture = TestBed.createComponent(SearchComponent);
    expect(fixture.componentInstance).toBeTruthy();
  });

  it('should render table rows for results', async () => {
    const fixture = TestBed.createComponent(SearchComponent);
    const component = fixture.componentInstance;

    component.query = 'Apple';
    fixture.detectChanges();

    component.doSearch();
    await fixture.whenStable();

    const req = httpMock.expectOne(r => r.url.includes('/api/search'));
    req.flush({
      items: [
        { companyId: 1, cik: '320193', companyName: 'Apple Inc', ticker: 'AAPL', exchange: 'NASDAQ', latestPrice: 197.25, latestPriceDate: '2025-06-13' },
        { companyId: 2, cik: '789019', companyName: 'Apple Hospitality', ticker: null, exchange: null, latestPrice: null, latestPriceDate: null }
      ],
      pagination: { pageNumber: 1, totalItems: 2, totalPages: 1 }
    });

    fixture.detectChanges();

    const rows = fixture.nativeElement.querySelectorAll('tbody tr');
    expect(rows.length).toBe(2);
  });

  it('should show no results message', async () => {
    const fixture = TestBed.createComponent(SearchComponent);
    const component = fixture.componentInstance;

    component.query = 'NonExistent';
    fixture.detectChanges();

    component.doSearch();
    await fixture.whenStable();

    const req = httpMock.expectOne(r => r.url.includes('/api/search'));
    req.flush({
      items: [],
      pagination: { pageNumber: 1, totalItems: 0, totalPages: 0 }
    });

    fixture.detectChanges();

    const noResults = fixture.nativeElement.querySelector('.no-results');
    expect(noResults?.textContent).toContain('No results found');
  });

  describe('requests', () => {
    const emptyPage = { items: [], pagination: { pageNumber: 1, totalItems: 0, totalPages: 0 } };
    const searchRequests = () => httpMock.match(r => r.url.includes('/api/search'));
    const param = (url: string, name: string) => new URL(url, 'http://localhost').searchParams.get(name);

    it('sends one request per search', async () => {
      const fixture = TestBed.createComponent(SearchComponent);
      fixture.detectChanges();
      fixture.componentInstance.query = 'Apple';

      fixture.componentInstance.doSearch();
      await fixture.whenStable();

      const requests = searchRequests();
      expect(requests.length).toBe(1);
      expect(param(requests[0].request.urlWithParams, 'q')).toBe('Apple');
      requests[0].flush(emptyPage);
    });

    it('sends one request per page change', async () => {
      const fixture = TestBed.createComponent(SearchComponent);
      fixture.detectChanges();
      fixture.componentInstance.query = 'Apple';
      fixture.componentInstance.doSearch();
      await fixture.whenStable();
      searchRequests().forEach(r => r.flush(emptyPage));

      fixture.componentInstance.goToPage(2);
      await fixture.whenStable();

      const requests = searchRequests();
      expect(requests.length).toBe(1);
      expect(param(requests[0].request.urlWithParams, 'page')).toBe('2');
      requests[0].flush(emptyPage);
    });

    it('searches again when the same query is submitted again', async () => {
      const fixture = TestBed.createComponent(SearchComponent);
      fixture.detectChanges();
      fixture.componentInstance.query = 'Apple';
      fixture.componentInstance.doSearch();
      await fixture.whenStable();
      searchRequests().forEach(r => r.flush(emptyPage));

      fixture.componentInstance.doSearch();
      await fixture.whenStable();

      const requests = searchRequests();
      expect(requests.length).toBe(1);
      requests[0].flush(emptyPage);
    });

    it('fetches once when opened with a query in the URL', async () => {
      await TestBed.inject(Router).navigateByUrl('/?q=Apple&page=3');
      const fixture = TestBed.createComponent(SearchComponent);
      fixture.detectChanges();
      await fixture.whenStable();

      const requests = searchRequests();
      expect(requests.length).toBe(1);
      expect(param(requests[0].request.urlWithParams, 'page')).toBe('3');
      requests[0].flush(emptyPage);
    });
  });
});
