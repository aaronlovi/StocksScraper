using System;

namespace Stocks.DataModels.Scoring;

/// <summary>
/// A balance-sheet fact for the prior year end as a later 10-K reports it (its comparative column): the opening
/// sheet as restated. The LDTI flag compares it with the opening as first reported (Q-35).
/// </summary>
/// <param name="CompanyId">The company.</param>
/// <param name="ReportDate">The report date of the 10-K that reports it (the year whose opening it is).</param>
/// <param name="OpeningDate">The prior 10-K's report date, the fact's instant.</param>
/// <param name="ConceptName">The us-gaap concept.</param>
/// <param name="Value">The fact's value, in <paramref name="Unit"/>.</param>
/// <param name="Unit">The fact's unit as stored, lower-case: <c>usd</c>, <c>cad</c>, …</param>
public record RestatedOpeningValue(
    ulong CompanyId,
    DateOnly ReportDate,
    DateOnly OpeningDate,
    string ConceptName,
    decimal Value,
    string Unit);
