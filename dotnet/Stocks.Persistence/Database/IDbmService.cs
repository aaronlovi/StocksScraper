using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Stocks.DataModels;
using Stocks.DataModels.Scoring;
using Stocks.Persistence.Database.DTO.Taxonomies;
using Stocks.Shared;

namespace Stocks.Persistence.Database;

public record CompaniesWithoutSharesDataResult(
    IReadOnlyCollection<Company> Companies,
    IReadOnlyCollection<ulong> MultiTickerCompanyIds);

public interface IDbmService {
    // Utilities

    Task<Result> DropAllTables(CancellationToken ct);

    // Id generator

    ValueTask<ulong> GetNextId64(CancellationToken ct);
    ValueTask<ulong> GetIdRange64(uint count, CancellationToken ct);

    // Companies

    Task<Result<Company>> GetCompanyById(ulong companyId, CancellationToken ct);
    Task<Result<IReadOnlyCollection<Company>>> GetAllCompaniesByDataSource(
        string dataSource, CancellationToken ct);
    Task<Result<PagedCompanies>> GetPagedCompaniesByDataSource(
        string dataSource, PaginationRequest pagination, CancellationToken ct);
    Task<Result> EmptyCompaniesTables(CancellationToken ct);
    Task<Result> BulkInsertCompanies(List<Company> companies, CancellationToken ct);
    Task<Result> BulkInsertCompanyNames(List<CompanyName> companyNames, CancellationToken ct);
    Task<Result<Company>> GetCompanyByCik(string cik, CancellationToken ct);
    Task<Result<PagedResults<CompanySearchResult>>> SearchCompanies(string query, PaginationRequest pagination, CancellationToken ct);

    // Company names

    Task<Result<IReadOnlyCollection<CompanyName>>> GetAllCompanyNames(CancellationToken ct);
    Task<Result<IReadOnlyCollection<CompanyName>>> GetCompanyNamesByCompanyId(ulong companyId, CancellationToken ct);

    // Company SIC codes

    Task<Result> UpdateCompanySic(IReadOnlyCollection<CompanySic> sics, CancellationToken ct);
    Task<Result<IReadOnlyCollection<CompanySic>>> GetCompanySics(CancellationToken ct);
    /// <summary>One company's SIC code; null when it has none.</summary>
    Task<Result<CompanySic?>> GetCompanySic(ulong companyId, CancellationToken ct);

    // Company tickers

    Task<Result> BulkInsertCompanyTickers(List<CompanyTicker> tickers, CancellationToken ct);
    Task<Result<IReadOnlyCollection<CompanyTicker>>> GetCompanyTickersByCompanyId(ulong companyId, CancellationToken ct);
    Task<Result<IReadOnlyCollection<CompanyTicker>>> GetAllCompanyTickers(CancellationToken ct);

    // Data points and data point units

    Task<Result<IReadOnlyCollection<DataPointUnit>>> GetDataPointUnits(CancellationToken ct);
    Task<Result> InsertDataPointUnit(DataPointUnit dataPointUnit, CancellationToken ct);
    Task<Result> BulkInsertDataPoints(List<DataPoint> dataPoints, CancellationToken ct);
    Task<Result> UpsertDataPoints(List<DataPoint> dataPoints, CancellationToken ct);
    Task<Result<CompaniesWithoutSharesDataResult>> GetCompaniesWithoutSharesData(string[] sharesConcepts, DateTime recentCutoff, CancellationToken ct);
    Task<Result> BulkInsertTaxonomyConcepts(List<ConceptDetailsDTO> taxonomyConcepts, CancellationToken ct);
    Task<Result<IReadOnlyCollection<ConceptDetailsDTO>>> GetTaxonomyConceptsByTaxonomyType(
        int taxonomyTypeId, CancellationToken ct);
    Task<Result> BulkInsertTaxonomyPresentations(List<PresentationDetailsDTO> taxonomyPresentations, CancellationToken ct);

    // Taxonomy presentation hierarchy
    Task<Result<IReadOnlyCollection<PresentationDetailsDTO>>> GetTaxonomyPresentationsByTaxonomyType(int taxonomyTypeId, CancellationToken ct);

    // Data points for a company and submission
    Task<Result<IReadOnlyCollection<DataPoint>>> GetDataPointsForSubmission(ulong companyId, ulong submissionId, CancellationToken ct);

    // Scoring data points (10-K filings, up to 5 most recent years)
    Task<Result<IReadOnlyCollection<ScoringConceptValue>>> GetScoringDataPoints(
        ulong companyId, string[] conceptNames, CancellationToken ct);

    // Scoring data points with configurable year limit
    Task<Result<IReadOnlyCollection<ScoringConceptValue>>> GetScoringDataPoints(
        ulong companyId, string[] conceptNames, int yearLimit, CancellationToken ct);

    // Batch scoring data (all companies, 10-K filings, up to 5 most recent years per company)
    Task<Result<IReadOnlyCollection<BatchScoringConceptValue>>> GetAllScoringDataPoints(
        string[] conceptNames, CancellationToken ct);

    // Batch scoring data with configurable year limit
    Task<Result<IReadOnlyCollection<BatchScoringConceptValue>>> GetAllScoringDataPoints(
        string[] conceptNames, int yearLimit, CancellationToken ct);

    // Batch scoring data as of a historical date: only filings accepted by that date are used
    Task<Result<IReadOnlyCollection<BatchScoringConceptValue>>> GetAllScoringDataPointsAsOf(
        string[] conceptNames, DateOnly asOfDate, CancellationToken ct);

    // The same, with a configurable 10-K limit (the shared scoring core reads 6, SharedScoringInputs.AnnualReportLimit)
    Task<Result<IReadOnlyCollection<BatchScoringConceptValue>>> GetAllScoringDataPointsAsOf(
        string[] conceptNames, int yearLimit, DateOnly asOfDate, CancellationToken ct);

    // The opening balance-sheet facts as each 10-K restates them (Q-35): all companies of the request's SIC codes,
    // or one; with an as-of date, only filings accepted by that date
    Task<Result<IReadOnlyCollection<RestatedOpeningValue>>> GetRestatedOpenings(
        RestatedOpeningsRequest request, DateOnly? asOfDate, ulong? companyId, CancellationToken ct);
    Task<Result<IReadOnlyCollection<LatestPrice>>> GetAllLatestPrices(CancellationToken ct);
    Task<Result<IReadOnlyCollection<LatestPrice>>> GetAllPricesNearDate(DateOnly targetDate, CancellationToken ct);
    Task<Result<IReadOnlyCollection<LatestPrice>>> GetPricesNearDateForTickers(
        DateOnly targetDate, string[] tickers, CancellationToken ct);

    // Company scores persistence
    Task<Result> TruncateCompanyScores(CancellationToken ct);
    Task<Result> BulkInsertCompanyScores(List<CompanyScoreSummary> scores, CancellationToken ct);
    Task<Result<PagedResults<CompanyScoreSummary>>> GetCompanyScores(
        PaginationRequest pagination, ScoresSortBy sortBy, SortDirection sortDir,
        ScoresFilter? filter, CancellationToken ct);

    // Graham score snapshots (point-in-time scores for backtesting)
    Task<Result> DeleteGrahamScoreSnapshotsByDate(DateOnly asOfDate, CancellationToken ct);
    Task<Result> BulkInsertGrahamScoreSnapshots(DateOnly asOfDate, List<CompanyScoreSummary> scores, CancellationToken ct);
    Task<Result<IReadOnlyCollection<DateOnly>>> GetGrahamScoreSnapshotDates(CancellationToken ct);
    Task<Result<PagedResults<CompanyScoreSummary>>> GetGrahamScoreSnapshots(
        DateOnly asOfDate, PaginationRequest pagination, ScoresFilter? filter, CancellationToken ct);
    Task<Result<IReadOnlyCollection<GrahamSnapshotConstituent>>> GetGrahamSnapshotConstituents(
        int minScore, CancellationToken ct);
    Task<Result<IReadOnlyCollection<GrahamSnapshotFundamentals>>> GetGrahamSnapshotFundamentals(
        IReadOnlyCollection<ulong> companyIds, CancellationToken ct);

    // Company moat scores persistence
    Task<Result> TruncateCompanyMoatScores(CancellationToken ct);
    Task<Result> BulkInsertCompanyMoatScores(List<CompanyMoatScoreSummary> scores, CancellationToken ct);
    Task<Result<PagedResults<CompanyMoatScoreSummary>>> GetCompanyMoatScores(
        PaginationRequest pagination, MoatScoresSortBy sortBy, SortDirection sortDir,
        ScoresFilter? filter, CancellationToken ct);

    // Dashboard
    Task<Result<DashboardStats>> GetDashboardStats(CancellationToken ct);

    // Company submissions

    Task<Result<IReadOnlyCollection<Submission>>> GetSubmissions(CancellationToken ct);
    Task<Result<IReadOnlyCollection<Submission>>> GetSubmissionsByCompanyId(ulong companyId, CancellationToken ct);
    Task<Result> BulkInsertSubmissions(List<Submission> batch, CancellationToken none);

    // Prices

    Task<Result<IReadOnlyCollection<PriceImportStatus>>> GetPriceImportStatuses(CancellationToken ct);
    Task<Result<IReadOnlyCollection<PriceRow>>> GetPricesByTicker(string ticker, CancellationToken ct);
    Task<Result> UpsertPriceImport(PriceImportStatus status, CancellationToken ct);
    Task<Result> DeletePricesForTicker(string ticker, CancellationToken ct);
    Task<Result> BulkInsertPrices(List<PriceRow> prices, CancellationToken ct);

    // Price downloads

    Task<Result> UpsertPriceDownload(PriceDownloadStatus status, CancellationToken ct);

    // Taxonomy types

    Task<Result<TaxonomyTypeInfo>> GetTaxonomyTypeByNameVersion(string name, int version, CancellationToken ct);

    // Latest available version at or before the requested one (e.g. 2026 filings fall back
    // to the 2025 taxonomy until the 2026 taxonomy is published and imported)
    Task<Result<TaxonomyTypeInfo>> GetTaxonomyTypeByNameVersionAtOrBefore(string name, int version, CancellationToken ct);
    Task<Result<TaxonomyTypeInfo>> EnsureTaxonomyType(string name, int version, CancellationToken ct);
    Task<Result<int>> GetTaxonomyConceptCountByType(int taxonomyTypeId, CancellationToken ct);
    Task<Result<int>> GetTaxonomyPresentationCountByType(int taxonomyTypeId, CancellationToken ct);
}
