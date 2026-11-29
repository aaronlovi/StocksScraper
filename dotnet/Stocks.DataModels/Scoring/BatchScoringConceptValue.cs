using System;

namespace Stocks.DataModels.Scoring;

/// <summary>One scoring fact of one company's filing, from the batch scoring fetch.</summary>
/// <param name="CompanyId">The company.</param>
/// <param name="ConceptName">The us-gaap or dei concept.</param>
/// <param name="Value">The fact's value, in <paramref name="Unit"/>.</param>
/// <param name="ReportDate">The filing's report (period end) date.</param>
/// <param name="BalanceTypeId">Taxonomy balance type: 1=credit, 2=debit, 3=not applicable.</param>
/// <param name="FilingTypeId">The filing type (<c>FilingType</c>: 10-K or 10-Q).</param>
/// <param name="Unit">The fact's unit as stored, lower-case: <c>usd</c>, <c>cad</c>, <c>shares</c>, <c>usd/shares</c>, …</param>
public record BatchScoringConceptValue(
    ulong CompanyId,
    string ConceptName,
    decimal Value,
    DateOnly ReportDate,
    int BalanceTypeId,
    int FilingTypeId,
    string Unit);
