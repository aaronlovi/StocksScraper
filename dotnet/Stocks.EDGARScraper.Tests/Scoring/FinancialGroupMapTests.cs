using System.Collections.Generic;
using InnoAndLogic.Scoring.Rules.Common;
using InnoAndLogic.Scoring.Rules.Input;
using Stocks.DataModels.Enums;
using Stocks.DataModels.Scoring;
using Stocks.Persistence.Services.Scoring;

namespace Stocks.EDGARScraper.Tests.Scoring;

/// <summary>EDGAR's SIC → financial group map and the AOCI rule (Shared Scoring LLD 14.2, E5b; Q-16, Q-26).</summary>
public class FinancialGroupMapTests {
    [Theory]
    [InlineData(6021, FinancialGroup.Bank)]
    [InlineData(6022, FinancialGroup.Bank)]
    [InlineData(6029, FinancialGroup.Bank)]
    [InlineData(6035, FinancialGroup.Bank)]
    [InlineData(6036, FinancialGroup.Bank)]
    [InlineData(6111, FinancialGroup.Lender)]
    [InlineData(6141, FinancialGroup.Lender)]
    [InlineData(6153, FinancialGroup.Lender)]
    [InlineData(6159, FinancialGroup.Lender)]
    [InlineData(6162, FinancialGroup.Lender)]
    [InlineData(6163, FinancialGroup.Lender)]
    [InlineData(6172, FinancialGroup.Lender)]
    [InlineData(6199, FinancialGroup.Lender)]
    [InlineData(6311, FinancialGroup.Insurer)]
    [InlineData(6321, FinancialGroup.Insurer)]
    [InlineData(6331, FinancialGroup.Insurer)]
    [InlineData(6351, FinancialGroup.Insurer)]
    [InlineData(6361, FinancialGroup.Insurer)]
    [InlineData(6399, FinancialGroup.Insurer)]
    [InlineData(6189, FinancialGroup.Investment)]
    [InlineData(6221, FinancialGroup.Investment)]
    [InlineData(6799, FinancialGroup.Investment)]
    public void ForSic_WhenTheCodeIsMapped_GivesItsGroup(int sic, FinancialGroup expected) {
        Assert.Equal(expected, FinancialGroupMap.ForSic(sic));
    }

    [Theory]
    [InlineData(6211)]
    [InlineData(6282)]
    [InlineData(6324)]
    [InlineData(6411)]
    [InlineData(6000)]
    [InlineData(6798)]
    [InlineData(3711)]
    public void ForSic_WhenTheCodeIsNotMapped_IsNone(int sic) {
        Assert.Equal(FinancialGroup.None, FinancialGroupMap.ForSic(sic));
    }

    [Fact]
    public void ForSic_WhenThereIsNoSic_IsNone() {
        Assert.Equal(FinancialGroup.None, FinancialGroupMap.ForSic(null));
    }

    [Fact]
    public void Codes_WhenListed_AppearInExactlyOneGroup() {
        var seen = new HashSet<int>();
        foreach (int[] codes in new[] { FinancialGroupMap.BankSics, FinancialGroupMap.LenderSics, FinancialGroupMap.InsurerSics, FinancialGroupMap.InvestmentSics }) {
            foreach (int code in codes)
                Assert.True(seen.Add(code), $"SIC {code} is in two groups");
        }
        Assert.Equal(22, seen.Count);
    }

    [Theory]
    [InlineData(FinancialGroup.Bank, true)]
    [InlineData(FinancialGroup.Lender, true)]
    [InlineData(FinancialGroup.Insurer, true)]
    [InlineData(FinancialGroup.Investment, false)]
    [InlineData(FinancialGroup.None, false)]
    public void ExcludesAoci_WhenGivenAGroup_IsTrueForBanksLendersAndInsurers(FinancialGroup group, bool expected) {
        Assert.Equal(expected, FinancialGroupMap.ExcludesAoci(group));
    }

    [Theory]
    [InlineData(FinancialGroup.Bank, true)]
    [InlineData(FinancialGroup.Investment, false)]
    [InlineData(FinancialGroup.None, false)]
    public void BuildCompanyInput_WhenGivenAGroup_SetsTheAociFlagFromTheMap(FinancialGroup group, bool expected) {
        var values = new[] { new ScoringConceptValue("NetIncomeLoss", 1m, new System.DateOnly(2024, 12, 31), 1, (int)FilingType.TenK, "usd") };

        CompanyInput input = ScoringCoreAdapter.BuildCompanyInput(1, values, group, 100).Input;

        Assert.Equal(expected, input.ExcludeAociFromEconomicEarnings);
    }
}
