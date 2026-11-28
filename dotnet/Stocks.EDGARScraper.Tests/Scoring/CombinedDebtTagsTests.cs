using System.Collections.Generic;
using Stocks.Persistence.Services;

namespace Stocks.EDGARScraper.Tests.Scoring;

/// <summary>
/// E16: combined debt tags in net cash flow. The repayment totals that include finance-lease
/// principal nest over the debt lines plus the lease, and the lease is taken out again (leases
/// stay outside net cash flow). Debt proceeds net of issuance costs, and net debt flows, count
/// only when no other line of that kind is reported.
/// </summary>
public class CombinedDebtTagsTests {
    private const decimal CashChange = 1000m;

    // Net cash flow is the cash change minus net financing, so this is the net financing stripped.
    private static decimal Stripped(Dictionary<string, decimal> data) =>
        CashChange - ScoringService.ComputeYearNetCashFlow(data, CashChange);

    [Theory]
    [InlineData("RepaymentsOfLongTermDebtAndCapitalSecurities")]
    [InlineData("RepaymentsOfDebtAndCapitalLeaseObligations")]
    public void CombinedRepaymentAlone_AddedBack_AndFetched(string concept) {
        Assert.Equal(-40m, Stripped(new Dictionary<string, decimal> { [concept] = 40m }));
        Assert.Contains(concept, ScoringService.AllConceptNames);
    }

    [Theory]
    [InlineData("FinanceLeasePrincipalPayments")]
    [InlineData("RepaymentsOfLongTermCapitalLeaseObligations")]
    public void LeaseTags_Fetched_ButNotStrippedAlone(string concept) {
        Assert.Contains(concept, ScoringService.AllConceptNames);
        Assert.Equal(0m, Stripped(new Dictionary<string, decimal> { [concept] = 40m }));
    }

    [Fact]
    public void LongTermAndCapitalSecurities_CoversLongTermPlusLease_DebtPartOnly() {
        // 130 = 100 long-term + 30 lease: the lease is taken out, so 100 is repaid debt.
        Assert.Equal(-100m, Stripped(new Dictionary<string, decimal> {
            ["RepaymentsOfLongTermDebtAndCapitalSecurities"] = 130m,
            ["RepaymentsOfLongTermDebt"] = 100m,
            ["FinanceLeasePrincipalPayments"] = 30m,
        }));
    }

    [Fact]
    public void LongTermAndCapitalSecurities_LargerThanLines_ParentLessLease() {
        // 150 covers 100 + 30; the parent holds 20 more debt than the lines show.
        Assert.Equal(-120m, Stripped(new Dictionary<string, decimal> {
            ["RepaymentsOfLongTermDebtAndCapitalSecurities"] = 150m,
            ["RepaymentsOfLongTermDebt"] = 100m,
            ["FinanceLeasePrincipalPayments"] = 30m,
        }));
    }

    [Fact]
    public void LongTermAndCapitalSecurities_SmallerThanLines_BothCounted() {
        // 50 < 100 + 30: a separate line, so both count.
        Assert.Equal(-150m, Stripped(new Dictionary<string, decimal> {
            ["RepaymentsOfLongTermDebtAndCapitalSecurities"] = 50m,
            ["RepaymentsOfLongTermDebt"] = 100m,
            ["FinanceLeasePrincipalPayments"] = 30m,
        }));
    }

    [Fact]
    public void LongTermAndCapitalSecurities_OtherLeaseTag_Used() {
        Assert.Equal(-100m, Stripped(new Dictionary<string, decimal> {
            ["RepaymentsOfLongTermDebtAndCapitalSecurities"] = 130m,
            ["RepaymentsOfLongTermDebt"] = 100m,
            ["RepaymentsOfLongTermCapitalLeaseObligations"] = 30m,
        }));
    }

    [Fact]
    public void LongTermAndCapitalSecurities_CoversInstrumentLines() {
        Assert.Equal(-100m, Stripped(new Dictionary<string, decimal> {
            ["RepaymentsOfLongTermDebtAndCapitalSecurities"] = 100m,
            ["RepaymentsOfSeniorDebt"] = 60m,
            ["RepaymentsOfConvertibleDebt"] = 40m,
        }));
    }

    [Fact]
    public void DebtAndCapitalLease_CoversAllDebtPlusLease_DebtPartOnly() {
        Assert.Equal(-200m, Stripped(new Dictionary<string, decimal> {
            ["RepaymentsOfDebtAndCapitalLeaseObligations"] = 230m,
            ["RepaymentsOfDebt"] = 200m,
            ["FinanceLeasePrincipalPayments"] = 30m,
        }));
    }

    [Fact]
    public void DebtAndCapitalLease_OverLongTermAndCapitalSecurities_CountedOnce() {
        // 230 = (100 long-term + 30 lease, as R1) + 100 more debt + the lease once.
        Assert.Equal(-200m, Stripped(new Dictionary<string, decimal> {
            ["RepaymentsOfDebtAndCapitalLeaseObligations"] = 230m,
            ["RepaymentsOfLongTermDebtAndCapitalSecurities"] = 130m,
            ["RepaymentsOfLongTermDebt"] = 100m,
            ["FinanceLeasePrincipalPayments"] = 30m,
        }));
    }

    [Fact]
    public void ProceedsNetOfIssuanceCosts_Alone_Counted_AndFetched() {
        Assert.Equal(98m, Stripped(new Dictionary<string, decimal> {
            ["ProceedsFromDebtNetOfIssuanceCosts"] = 98m,
        }));
        Assert.Contains("ProceedsFromDebtNetOfIssuanceCosts", ScoringService.AllConceptNames);
    }

    [Theory]
    [InlineData("ProceedsFromIssuanceOfDebt")]
    [InlineData("ProceedsFromIssuanceOfLongTermDebt")]
    [InlineData("ProceedsFromIssuanceOfSeniorLongTermDebt")]
    public void ProceedsNetOfIssuanceCosts_WithGrossLine_Ignored(string gross) {
        Assert.Equal(100m, Stripped(new Dictionary<string, decimal> {
            ["ProceedsFromDebtNetOfIssuanceCosts"] = 98m,
            [gross] = 100m,
        }));
    }

    [Fact]
    public void NetDebt_Alone_Counted_AndFetched() {
        Assert.Equal(-25m, Stripped(new Dictionary<string, decimal> {
            ["ProceedsFromRepaymentsOfDebt"] = -25m,
        }));
        Assert.Contains("ProceedsFromRepaymentsOfDebt", ScoringService.AllConceptNames);
    }

    [Theory]
    [InlineData("ProceedsFromIssuanceOfDebt", 10)]
    [InlineData("ProceedsFromDebtNetOfIssuanceCosts", 10)]
    [InlineData("RepaymentsOfDebt", -10)]
    [InlineData("RepaymentsOfDebtAndCapitalLeaseObligations", -10)]
    [InlineData("ProceedsFromRepaymentsOfSecuredDebt", 10)]
    [InlineData("ProceedsFromRepaymentsOfShortTermDebt", 10)]
    [InlineData("ProceedsFromShortTermDebt", 10)]
    [InlineData("RepaymentsOfShortTermDebt", -10)]
    [InlineData("ProceedsFromRepaymentsOfLinesOfCredit", 10)]
    [InlineData("ProceedsFromRepaymentsOfCommercialPaper", 10)]
    public void NetDebt_WithAnyOtherDebtLine_Ignored(string other, int expected) {
        Assert.Equal((decimal)expected, Stripped(new Dictionary<string, decimal> {
            ["ProceedsFromRepaymentsOfDebt"] = -25m,
            [other] = 10m,
        }));
    }

    [Fact]
    public void LongTermAndCapitalSecuritiesNet_NotFetched() {
        // P2 was measured and left out (spec 9.32).
        Assert.DoesNotContain("ProceedsFromIssuanceOfLongTermDebtAndCapitalSecuritiesNet", ScoringService.AllConceptNames);
    }
}
