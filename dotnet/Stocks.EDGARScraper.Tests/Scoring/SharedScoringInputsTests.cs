using System.Collections.Generic;
using Stocks.Persistence.Database.Statements;
using Stocks.Persistence.Services;
using Stocks.Persistence.Services.Scoring;

namespace Stocks.EDGARScraper.Tests.Scoring;

/// <summary>What the shared scoring core's path fetches (Shared Scoring LLD 14.2, E3a).</summary>
public class SharedScoringInputsTests {
    [Fact]
    public void ConceptNames_WhenComparedWithTodaysList_HoldsEveryOneOfThemOnce() {
        var names = new HashSet<string>();
        foreach (string name in SharedScoringInputs.ConceptNames)
            Assert.True(names.Add(name), $"duplicate concept {name}");

        foreach (string name in ScoringService.AllConceptNames)
            Assert.Contains(name, names);
    }

    [Theory]
    [InlineData("NetCashProvidedByUsedInOperatingActivities")]
    [InlineData("NetCashProvidedByUsedInOperatingActivitiesContinuingOperations")]
    [InlineData("ProceedsFromSaleOfPropertyPlantAndEquipment")]
    [InlineData("ProceedsFromSaleOfProductiveAssets")]
    [InlineData("ProceedsFromSaleOfOtherPropertyPlantAndEquipment")]
    [InlineData("NetIncomeLossAvailableToCommonStockholdersBasic")]
    [InlineData("PreferredStockDividendsIncomeStatementImpact")]
    [InlineData("EarningsPerShareDiluted")]
    [InlineData("EarningsPerShareBasic")]
    [InlineData("WeightedAverageNumberOfDilutedSharesOutstanding")]
    [InlineData("PreferredStockValue")]
    [InlineData("SeparateAccountAssets")]
    [InlineData("GainLossOnSaleOfBusiness")]
    [InlineData("DisposalGroupNotDiscontinuedOperationGainLossOnDisposal")]
    [InlineData("GainLossOnSaleOfPropertyPlantEquipment")]
    [InlineData("GainLossOnDispositionOfAssets1")]
    [InlineData("GainLossOnDispositionOfAssets")]
    [InlineData("AccumulatedOtherComprehensiveIncomeLossNetOfTax")]
    [InlineData("ProceedsFromDivestitureOfBusinessesNetOfCashDivested")]
    [InlineData("ProceedsFromDivestitureOfBusinesses")]
    [InlineData("ProceedsFromDivestitureOfBusinessesAndInterestsInAffiliates")]
    public void ConceptNames_WhenChecked_HasTheCoresNewInput(string concept) {
        Assert.Contains(concept, SharedScoringInputs.ConceptNames);
        Assert.DoesNotContain(concept, ScoringService.AllConceptNames);
    }

    [Theory]
    [InlineData("ProfitLoss")]
    [InlineData("NetIncomeLoss")]
    [InlineData("Assets")]
    [InlineData("PaymentsOfDividendsCommonStock")]
    [InlineData("DividendsCommonStockCash")]
    [InlineData("WeightedAverageNumberOfSharesOutstandingBasic")]
    [InlineData("CommonStockSharesOutstanding")]
    public void ConceptNames_WhenChecked_KeepsTheV5TagsTodaysListAlreadyHas(string concept) {
        Assert.Contains(concept, SharedScoringInputs.ConceptNames);
    }

    [Fact]
    public void AnnualReportLimit_WhenRead_IsFiveWindowYearsPlusAnOpeningSheet() {
        Assert.Equal(6, SharedScoringInputs.AnnualReportLimit);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BatchSql_WhenBuilt_SelectsEachFactsUnit(bool asOf) {
        Assert.Contains("u.data_point_unit_name AS unit", GetAllScoringDataPointsStmt.BuildSql(asOf));
    }

    [Fact]
    public void SingleSql_WhenRead_SelectsEachFactsUnit() {
        Assert.Contains("u.data_point_unit_name AS unit", GetScoringDataPointsStmt.Sql);
        Assert.StartsWith("\nSELECT concept_name, value, report_date, balance_type_id, filing_type, unit", GetScoringDataPointsStmt.Sql.Replace("\r", ""));
    }
}
