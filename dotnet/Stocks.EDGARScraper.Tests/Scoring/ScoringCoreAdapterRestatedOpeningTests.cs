using System;
using System.Collections.Generic;
using InnoAndLogic.Scoring.Rules.Common;
using InnoAndLogic.Scoring.Rules.Input;
using Stocks.DataModels.Enums;
using Stocks.DataModels.Scoring;
using Stocks.Persistence.Services.Scoring;

namespace Stocks.EDGARScraper.Tests.Scoring;

/// <summary>
/// The LDTI flag (Q-35): an insurer's year whose own 10-K restated the opening equity less AOCI by more than 2% has
/// no usable economic earnings.
/// </summary>
public class ScoringCoreAdapterRestatedOpeningTests {
    private const ulong CompanyId = 7;
    private const string Equity = "StockholdersEquity";
    private const string Aoci = "AccumulatedOtherComprehensiveIncomeLossNetOfTax";
    private static readonly DateOnly Fy2022 = new(2022, 12, 31);
    private static readonly DateOnly Fy2023 = new(2023, 12, 31);
    private static readonly DateOnly Fy2024 = new(2024, 12, 31);

    // The opening (2023) as first reported: equity 1,000, AOCI −100, so equity less AOCI 1,100
    private static List<ScoringConceptValue> TwoTenKs() => [
        TenK(Equity, 1_000m, Fy2023), TenK(Aoci, -100m, Fy2023), TenK("NetIncomeLoss", 80m, Fy2023),
        TenK(Equity, 1_200m, Fy2024), TenK(Aoci, -50m, Fy2024), TenK("NetIncomeLoss", 90m, Fy2024),
    ];

    [Theory]
    [InlineData(1_022, false)]   // 1,122 against 1,100: exactly 2%
    [InlineData(1_023, true)]    // 1,123: just above 2%
    [InlineData(977, true)]      // 1,077: down by more than 2%
    [InlineData(1_000, false)]   // unchanged
    public void Insurer_WhenItsTenKRestatesTheOpening_IsUnusableOnlyAbove2Percent(decimal restatedEquity, bool flagged) {
        CompanyInputBuild build = Build(FinancialGroup.Insurer, Restated(Equity, restatedEquity), Restated(Aoci, -100m));

        DateOnly[] expectedYears = flagged ? [Fy2024] : [];
        Assert.Equal(!flagged, Newest(build).EconomicEarningsUsable);
        Assert.Equal(expectedYears, build.RestatedOpeningYears);
    }

    [Fact]
    public void Insurer_WhenOnlyTheAociIsRestated_IsUsable() {
        // LDTI's discount-rate effect: equity and AOCI both up by 300, equity less AOCI unchanged
        CompanyInputBuild build = Build(FinancialGroup.Insurer, Restated(Equity, 1_300m), Restated(Aoci, 200m));

        Assert.True(Newest(build).EconomicEarningsUsable);
    }

    [Fact]
    public void Insurer_WhenTheLaterTenKDoesNotRepeatTheAoci_UsesTheOriginalAoci() {
        // Equity unchanged and no restated AOCI: the original −100 applies, so nothing moved (0 would read as −9%)
        CompanyInputBuild build = Build(FinancialGroup.Insurer, Restated(Equity, 1_000m));

        Assert.True(Newest(build).EconomicEarningsUsable);
    }

    [Fact]
    public void Insurer_WhenTheLaterTenKDoesNotRepeatTheRedeemableMinorityInterest_UsesTheOriginal() {
        // FNF's case: equity derived as liabilities and equity − liabilities − minority interests; the later 10-K
        // repeats everything but the redeemable minority interest (344), which must not read as a +344 restatement
        List<ScoringConceptValue> values = [
            TenK("LiabilitiesAndStockholdersEquity", 50_455m, Fy2023), TenK("Liabilities", 42_063m, Fy2023),
            TenK("MinorityInterest", 41m, Fy2023), TenK("RedeemableNoncontrollingInterestEquityCarryingAmount", 344m, Fy2023),
            TenK(Aoci, 1_304m, Fy2023), TenK("NetIncomeLoss", 80m, Fy2023),
            TenK(Equity, 9_414m, Fy2024), TenK(Aoci, 779m, Fy2024), TenK("NetIncomeLoss", 90m, Fy2024),
        ];

        CompanyInputBuild build = ScoringCoreAdapter.BuildCompanyInput(CompanyId, values, FinancialGroup.Insurer, 100, [
            Restated("LiabilitiesAndStockholdersEquity", 50_455m), Restated("Liabilities", 42_063m),
            Restated("MinorityInterest", 41m), Restated(Aoci, 1_304m),
        ]);

        Assert.True(Newest(build).EconomicEarningsUsable);
    }

    [Fact]
    public void Insurer_WhenTheOpeningHasNoAociAtAll_ComparesEquity() {
        List<ScoringConceptValue> values = [
            TenK(Equity, 1_000m, Fy2023), TenK("NetIncomeLoss", 80m, Fy2023),
            TenK(Equity, 1_200m, Fy2024), TenK("NetIncomeLoss", 90m, Fy2024),
        ];

        CompanyInputBuild build = ScoringCoreAdapter.BuildCompanyInput(
            CompanyId, values, FinancialGroup.Insurer, 100, [Restated(Equity, 1_100m)]);

        Assert.False(Newest(build).EconomicEarningsUsable);
    }

    [Fact]
    public void Bank_WhenItsTenKRestatesTheOpening_IsUsable() {
        CompanyInputBuild build = Build(FinancialGroup.Bank, Restated(Equity, 1_500m), Restated(Aoci, -100m));

        Assert.True(Newest(build).EconomicEarningsUsable);
        Assert.Empty(build.RestatedOpeningYears);
    }

    [Fact]
    public void Insurer_WhenNoRestatedFacts_IsUsable() {
        Assert.True(Newest(Build(FinancialGroup.Insurer)).EconomicEarningsUsable);
    }

    [Fact]
    public void Insurer_WhenTheRestatedFactsAreForAnotherOpeningDate_IsUsable() {
        CompanyInputBuild build = Build(FinancialGroup.Insurer,
            new RestatedOpeningValue(CompanyId, Fy2024, Fy2022, Equity, 1_500m, "usd"));

        Assert.True(Newest(build).EconomicEarningsUsable);
    }

    [Fact]
    public void Insurer_WhenTheRestatedFactIsInAnotherCurrency_IgnoresIt() {
        CompanyInputBuild build = Build(FinancialGroup.Insurer,
            new RestatedOpeningValue(CompanyId, Fy2024, Fy2023, Equity, 1_500m, "eur"));

        Assert.True(Newest(build).EconomicEarningsUsable);
    }

    [Fact]
    public void Insurer_WhenTheOpeningEquityLessAociIsZero_IsUsable() {
        List<ScoringConceptValue> values = [
            TenK(Equity, -100m, Fy2023), TenK(Aoci, -100m, Fy2023), TenK("NetIncomeLoss", 80m, Fy2023),
            TenK(Equity, 1_200m, Fy2024), TenK(Aoci, -50m, Fy2024), TenK("NetIncomeLoss", 90m, Fy2024),
        ];

        CompanyInputBuild build = ScoringCoreAdapter.BuildCompanyInput(
            CompanyId, values, FinancialGroup.Insurer, 100, [Restated(Equity, 500m), Restated(Aoci, -100m)]);

        Assert.True(Newest(build).EconomicEarningsUsable);
    }

    [Fact]
    public void Insurer_WhenTheNewestYearIsRestated_LeavesTheOlderYearUsable() {
        CompanyInputBuild build = Build(FinancialGroup.Insurer, Restated(Equity, 1_500m), Restated(Aoci, -100m));

        Assert.False(build.Input.FinancialYears[0].EconomicEarningsUsable);
        Assert.True(build.Input.FinancialYears[1].EconomicEarningsUsable);
    }

    private static CompanyInputBuild Build(FinancialGroup group, params RestatedOpeningValue[] restated) =>
        ScoringCoreAdapter.BuildCompanyInput(CompanyId, TwoTenKs(), group, 100, restated);

    private static FinancialYear Newest(CompanyInputBuild build) => build.Input.FinancialYears[0];

    private static RestatedOpeningValue Restated(string concept, decimal value) =>
        new(CompanyId, Fy2024, Fy2023, concept, value, "usd");

    private static ScoringConceptValue TenK(string concept, decimal value, DateOnly date) =>
        new(concept, value, date, 1, (int)FilingType.TenK, "usd");
}
