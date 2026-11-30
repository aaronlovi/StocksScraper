using System;
using System.Collections.Generic;
using InnoAndLogic.Scoring.Rules.Aggregation;
using InnoAndLogic.Scoring.Rules.Common;
using InnoAndLogic.Scoring.Rules.Input;
using InnoAndLogic.Scoring.Rules.Options;
using Stocks.DataModels.Enums;
using Stocks.DataModels.Scoring;
using Stocks.Persistence.Services.Scoring;

namespace Stocks.EDGARScraper.Tests.Scoring;

/// <summary>EDGAR's facts → the shared core's <see cref="CompanyInput"/> (Shared Scoring LLD 14.2, E4).</summary>
public class ScoringCoreAdapterTests {
    private const ulong CompanyId = 42;
    private static readonly DateOnly Fy2024 = new(2024, 12, 31);
    private static readonly DateOnly Fy2023 = new(2023, 12, 31);
    private static readonly DateOnly Q2025 = new(2025, 3, 31);

    private static ScoringConceptValue TenK(string concept, decimal value, DateOnly date, string unit = "usd") =>
        new(concept, value, date, 1, (int)FilingType.TenK, unit);

    private static ScoringConceptValue TenQ(string concept, decimal value, DateOnly date, string unit = "usd") =>
        new(concept, value, date, 1, (int)FilingType.TenQ, unit);

    private static CompanyInputBuild Build(params ScoringConceptValue[] values) =>
        ScoringCoreAdapter.BuildCompanyInput(CompanyId, values);

    private static AnnualYear OnlyYear(params ScoringConceptValue[] values) => Assert.Single(Build(values).Input.Years);

    private static BalanceSheet OnlySheet(params ScoringConceptValue[] values) => Assert.Single(Build(values).Input.AnnualBalanceSheets);

    #region Years and sheets

    [Fact]
    public void BuildCompanyInput_WhenSixTenKDates_GivesSixYearsAndSixSheetsNewestFirst() {
        var values = new List<ScoringConceptValue>();
        for (int i = 0; i < 6; i++)
            values.Add(TenK("NetIncomeLoss", 100m + i, new DateOnly(2019 + i, 12, 31)));

        CompanyInput input = ScoringCoreAdapter.BuildCompanyInput(CompanyId, values).Input;

        Assert.Equal(6, input.Years.Count);
        Assert.Equal(6, input.AnnualBalanceSheets.Count);
        for (int i = 0; i < 6; i++) {
            Assert.Equal(new DateOnly(2024 - i, 12, 31), input.Years[i].YearEnd);
            Assert.Equal(new DateOnly(2024 - i, 12, 31), input.AnnualBalanceSheets[i].ReportDate);
            Assert.True(input.Years[i].ValidForNetCashFlow);
            Assert.True(input.Years[i].ValidForOwnerEarnings);
        }
        Assert.Equal(105m, input.Years[0].NetIncome);
    }

    [Fact]
    public void BuildCompanyInput_WhenOnlyATenQ_GivesNoYearsButALatestSheet() {
        CompanyInput input = Build(TenQ("StockholdersEquity", 500m, Q2025)).Input;

        Assert.Empty(input.Years);
        Assert.Empty(input.AnnualBalanceSheets);
        Assert.Equal(500m, input.LatestBalanceSheet.Equity);
        Assert.Equal(Q2025, input.NewestReportDate);
    }

    [Fact]
    public void BuildCompanyInput_WhenThereAreNoFacts_GivesAnEmptyInputTheCoreAccepts() {
        CompanyInput input = Build().Input;

        Assert.Empty(input.Years);
        Assert.Null(input.NewestReportDate);
        Assert.Null(input.LatestBalanceSheet.Equity);
        Assert.Equal("USD", input.ReportingCurrency);
        Result valid = InputValidator.Validate(input);
        Assert.True(valid.IsSuccess, valid.ErrorMessage);
    }

    [Fact]
    public void BuildCompanyInput_WhenBuilt_LeavesTheFinancialFieldsForE5() {
        CompanyInput input = Build(TenK("NetIncomeLoss", 1m, Fy2024)).Input;

        Assert.Equal("42", input.CompanyKey);
        Assert.Equal(FinancialGroup.None, input.Group);
        Assert.False(input.ExcludeAociFromEconomicEarnings);
        Assert.Empty(input.FinancialYears);
        Assert.Null(input.LatestAnnualTotalAssets);
        Assert.Null(input.LatestAnnualSeparateAccountAssets);
        Assert.Null(input.TangibleEquityIntangibles);
    }

    #endregion

    #region Year fields

    [Fact]
    public void Year_WhenNetIncomeLossIsMissing_FallsBackToContinuingOperations() {
        Assert.Equal(80m, OnlyYear(TenK("IncomeLossFromContinuingOperations", 80m, Fy2024), TenK("ProfitLoss", 90m, Fy2024)).NetIncome);
        Assert.Null(OnlyYear(TenK("Goodwill", 1m, Fy2024)).NetIncome);
    }

    [Fact]
    public void Year_WhenBothOcfTotalsAreReported_PrefersTheTotal() {
        AnnualYear year = OnlyYear(
            TenK("NetCashProvidedByUsedInOperatingActivities", 300m, Fy2024),
            TenK("NetCashProvidedByUsedInOperatingActivitiesContinuingOperations", 280m, Fy2024));

        Assert.Equal(300m, year.ReportedOperatingCashFlow);
    }

    [Fact]
    public void Year_WhenOnlyContinuingOcfIsReported_UsesIt() {
        Assert.Equal(280m, OnlyYear(TenK("NetCashProvidedByUsedInOperatingActivitiesContinuingOperations", 280m, Fy2024)).ReportedOperatingCashFlow);
        Assert.Null(OnlyYear(TenK("NetIncomeLoss", 1m, Fy2024)).ReportedOperatingCashFlow);
    }

    [Fact]
    public void Year_WhenDaIsCombinedWithDepletion_PutsItAllInDaWithDepletionZero() {
        AnnualYear year = OnlyYear(TenK("DepreciationDepletionAndAmortization", 70m, Fy2024), TenK("Depletion", 20m, Fy2024));

        Assert.Equal(70m, year.DepreciationAndAmortization);
        Assert.Equal(0m, year.Depletion);
    }

    [Fact]
    public void Year_WhenDaAndDepletionAreSeparate_SumsThemInDa() {
        AnnualYear year = OnlyYear(TenK("DepreciationAndAmortization", 50m, Fy2024), TenK("Depletion", 20m, Fy2024));

        Assert.Equal(70m, year.DepreciationAndAmortization);
        Assert.Equal(0m, year.Depletion);
    }

    [Fact]
    public void Year_WhenReconciliationItemsAreReported_UsesTodaysCashFlowSigns() {
        AnnualYear year = OnlyYear(
            TenK("DeferredIncomeTaxExpenseBenefit", 7m, Fy2024),
            TenK("OtherNoncashIncomeExpense", 10m, Fy2024),
            TenK("IncreaseDecreaseInOperatingCapital", 50m, Fy2024));

        Assert.Equal(7m, year.DeferredTax);
        Assert.Equal(-10m, year.OtherNonCash);
        Assert.Equal(-50m, year.WorkingCapitalChange);
    }

    [Fact]
    public void Year_WhenCapexIsReported_IsItsGrossPurchaseAsAPositive() {
        AnnualYear year = OnlyYear(TenK("PaymentsToAcquirePropertyPlantAndEquipment", -40m, Fy2024));

        Assert.Equal(40m, year.CapexPurchases);
        Assert.False(year.CapexIsNetOfSales);
    }

    [Fact]
    public void Year_WhenNoCapexTag_IsNullCapex() {
        Assert.Null(OnlyYear(TenK("NetIncomeLoss", 1m, Fy2024)).CapexPurchases);
    }

    [Fact]
    public void Year_WhenTheFirstSaleTagIsZero_TakesTheFirstNonZeroAsAPositive() {
        AnnualYear year = OnlyYear(
            TenK("ProceedsFromSaleOfPropertyPlantAndEquipment", 0m, Fy2024),
            TenK("ProceedsFromSaleOfProductiveAssets", -12m, Fy2024),
            TenK("ProceedsFromSaleOfOtherPropertyPlantAndEquipment", 5m, Fy2024));

        Assert.Equal(12m, year.PpeSales);
    }

    [Fact]
    public void Year_WhenNoSaleTag_HasZeroSales() {
        Assert.Equal(0m, OnlyYear(TenK("NetIncomeLoss", 1m, Fy2024)).PpeSales);
    }

    [Theory]
    [InlineData("ProceedsFromDivestitureOfBusinessesNetOfCashDivested")]
    [InlineData("ProceedsFromDivestitureOfBusinesses")]
    [InlineData("ProceedsFromDivestitureOfBusinessesAndInterestsInAffiliates")]
    public void Year_WhenOneBusinessSaleTag_TakesItsProceeds(string concept) {
        Assert.Equal(40m, OnlyYear(TenK(concept, 40m, Fy2024)).BusinessSaleProceeds);
    }

    [Fact]
    public void Year_WhenSeveralBusinessSaleTags_TakesTheFirstInChainOrder() {
        AnnualYear year = OnlyYear(
            TenK("ProceedsFromDivestitureOfBusinessesAndInterestsInAffiliates", 70m, Fy2024),
            TenK("ProceedsFromDivestitureOfBusinesses", 60m, Fy2024),
            TenK("ProceedsFromDivestitureOfBusinessesNetOfCashDivested", 50m, Fy2024));

        Assert.Equal(50m, year.BusinessSaleProceeds);
    }

    [Fact]
    public void Year_WhenTheFirstBusinessSaleTagIsZero_TakesTheNextNonZero() {
        AnnualYear year = OnlyYear(
            TenK("ProceedsFromDivestitureOfBusinessesNetOfCashDivested", 0m, Fy2024),
            TenK("ProceedsFromDivestitureOfBusinesses", 60m, Fy2024));

        Assert.Equal(60m, year.BusinessSaleProceeds);
    }

    [Fact]
    public void Year_WhenTheBusinessSaleProceedsAreNegative_IsZero() {
        AnnualYear year = OnlyYear(
            TenK("ProceedsFromDivestitureOfBusinessesNetOfCashDivested", -26m, Fy2024),
            TenK("ProceedsFromDivestitureOfBusinesses", 60m, Fy2024));

        Assert.Equal(0m, year.BusinessSaleProceeds);
    }

    [Fact]
    public void Year_WhenOnlyAnInterestInConsolidatedSubsidiariesIsSold_HasZeroBusinessSaleProceeds() {
        AnnualYear year = OnlyYear(TenK("ProceedsFromDivestitureOfInterestInConsolidatedSubsidiaries", 200m, Fy2024));

        Assert.Equal(0m, year.BusinessSaleProceeds);
    }

    [Fact]
    public void Year_WhenNoBusinessSaleTag_HasZeroBusinessSaleProceeds() {
        Assert.Equal(0m, OnlyYear(TenK("NetIncomeLoss", 1m, Fy2024)).BusinessSaleProceeds);
    }

    [Fact]
    public void Year_WhenNoCashChange_IsNullChangeInCash() {
        Assert.Null(OnlyYear(TenK("NetIncomeLoss", 1m, Fy2024)).ChangeInCash);
        Assert.Equal(-9m, OnlyYear(TenK("CashAndCashEquivalentsPeriodIncreaseDecrease", -9m, Fy2024)).ChangeInCash);
    }

    [Fact]
    public void Year_WhenIssuanceLinesAreReported_NetsEachClass() {
        AnnualYear year = OnlyYear(
            TenK("ProceedsFromIssuanceOfLongTermDebt", 100m, Fy2024),
            TenK("RepaymentsOfLongTermDebt", 30m, Fy2024),
            TenK("ProceedsFromIssuanceOfCommonStock", 20m, Fy2024),
            TenK("PaymentsForRepurchaseOfCommonStock", 50m, Fy2024),
            TenK("ProceedsFromIssuanceOfPreferredStockAndPreferenceStock", 8m, Fy2024),
            TenK("PaymentsForRepurchaseOfPreferredStockAndPreferenceStock", 3m, Fy2024));

        Assert.Equal(70m, year.NetDebtIssuance);
        Assert.Equal(-30m, year.NetCommonIssuance);
        Assert.Equal(5m, year.NetPreferredIssuance);
    }

    [Fact]
    public void Year_WhenDividendsAreNegativeOrMissing_IsTheirSizeOrZero() {
        Assert.Equal(15m, OnlyYear(TenK("PaymentsOfDividends", -15m, Fy2024)).DividendsPaid);
        Assert.Equal(0m, OnlyYear(TenK("NetIncomeLoss", 1m, Fy2024)).DividendsPaid);
    }

    #endregion

    #region Balance sheets

    [Fact]
    public void Sheet_WhenTotalsAreReported_DerivesEquityAsToday() {
        BalanceSheet sheet = OnlySheet(
            TenK("LiabilitiesAndStockholdersEquity", 1000m, Fy2024),
            TenK("Liabilities", 600m, Fy2024),
            TenK("MinorityInterest", 50m, Fy2024));

        Assert.Equal(350m, sheet.Equity);
    }

    [Fact]
    public void Sheet_WhenDebtHasACurrentPart_PutsTheTotalInLongTermDebt() {
        BalanceSheet sheet = OnlySheet(
            TenK("LongTermDebtNoncurrent", 400m, Fy2024),
            TenK("LongTermDebtCurrent", 40m, Fy2024),
            TenK("ShortTermBorrowings", 10m, Fy2024));

        Assert.Equal(450m, sheet.LongTermDebt);
        Assert.Equal(0m, sheet.CurrentDebt);
    }

    [Fact]
    public void Sheet_WhenFieldsAreReported_CarriesThem() {
        BalanceSheet sheet = OnlySheet(
            TenK("StockholdersEquity", 900m, Fy2024),
            TenK("Goodwill", 60m, Fy2024),
            TenK("IntangibleAssetsNetExcludingGoodwill", 30m, Fy2024),
            TenK("RetainedEarningsAccumulatedDeficit", 250m, Fy2024),
            TenK("PreferredStockValue", 25m, Fy2024),
            TenK("AccumulatedOtherComprehensiveIncomeLossNetOfTax", -14m, Fy2024));

        Assert.Equal(Fy2024, sheet.ReportDate);
        Assert.Equal(900m, sheet.Equity);
        Assert.Equal(60m, sheet.Goodwill);
        Assert.Equal(30m, sheet.Intangibles);
        Assert.Equal(250m, sheet.RetainedEarnings);
        Assert.False(sheet.RetainedEarningsEstimated);
        Assert.Equal(25m, sheet.PreferredValue);
        Assert.Equal(-14m, sheet.Aoci);
    }

    [Fact]
    public void Sheet_WhenFieldsAreMissing_UsesZeroOrNullAsTheContractSays() {
        BalanceSheet sheet = OnlySheet(TenK("NetIncomeLoss", 1m, Fy2024));

        Assert.Null(sheet.Equity);
        Assert.Equal(0m, sheet.Goodwill);
        Assert.Equal(0m, sheet.Intangibles);
        Assert.Equal(0m, sheet.LongTermDebt);
        Assert.Null(sheet.RetainedEarnings);
        Assert.Null(sheet.PreferredValue);
        Assert.Null(sheet.Aoci);
    }

    [Fact]
    public void LatestSheet_WhenATenQIsNewer_IsTheTenQWithGapsFilledFromTheTenK() {
        CompanyInput input = Build(
            TenK("StockholdersEquity", 900m, Fy2024),
            TenK("Goodwill", 60m, Fy2024),
            TenQ("StockholdersEquity", 950m, Q2025)).Input;

        Assert.Equal(Q2025, input.LatestBalanceSheet.ReportDate);
        Assert.Equal(950m, input.LatestBalanceSheet.Equity);
        Assert.Equal(60m, input.LatestBalanceSheet.Goodwill);
        Assert.Equal(Q2025, input.NewestReportDate);
        Assert.Single(input.Years);
    }

    #endregion

    #region Reporting currency

    [Fact]
    public void Currency_WhenMostEquityNiAndOcfFactsAreCad_IsCadAndDropsTheUsdOnes() {
        CompanyInputBuild build = Build(
            TenK("StockholdersEquity", 900m, Fy2024, "cad"),
            TenK("NetIncomeLoss", 90m, Fy2024, "cad"),
            TenK("NetCashProvidedByUsedInOperatingActivities", 120m, Fy2024, "usd"),
            TenK("Goodwill", 7m, Fy2024, "usd"),
            TenK("EarningsPerShareDiluted", 1.5m, Fy2024, "cad/shares"),
            TenK("CommonStockSharesOutstanding", 60m, Fy2024, "shares"));

        Assert.Equal("CAD", build.Input.ReportingCurrency);
        Assert.Equal(2, build.DroppedForeignCurrencyFacts);
        AnnualYear year = Assert.Single(build.Input.Years);
        Assert.Null(year.ReportedOperatingCashFlow);
        Assert.Equal(0m, Assert.Single(build.Input.AnnualBalanceSheets).Goodwill);
    }

    [Fact]
    public void Currency_WhenEquityNiAndOcfFactsTie_IsUsd() {
        CompanyInputBuild build = Build(
            TenK("StockholdersEquity", 900m, Fy2024, "cad"),
            TenK("NetIncomeLoss", 90m, Fy2024, "usd"));

        Assert.Equal("USD", build.Input.ReportingCurrency);
        Assert.Equal(1, build.DroppedForeignCurrencyFacts);
    }

    [Fact]
    public void Currency_WhenTwoForeignCurrenciesTie_IsTheAlphabeticallyFirst() {
        CompanyInputBuild build = Build(
            TenK("StockholdersEquity", 900m, Fy2024, "gbp"),
            TenK("NetIncomeLoss", 90m, Fy2024, "eur"));

        Assert.Equal("EUR", build.Input.ReportingCurrency);
    }

    [Fact]
    public void Currency_WhenNoEquityNiOrOcfFacts_IsTheMajorityOfAllCurrencyFacts() {
        CompanyInputBuild build = Build(
            TenK("Goodwill", 7m, Fy2024, "jpy"),
            TenK("PaymentsOfDividends", 3m, Fy2024, "jpy"),
            TenK("RetainedEarningsAccumulatedDeficit", 9m, Fy2024, "usd"));

        Assert.Equal("JPY", build.Input.ReportingCurrency);
        Assert.Equal(1, build.DroppedForeignCurrencyFacts);
    }

    [Fact]
    public void Currency_WhenNoFactHasACurrency_IsUsd() {
        CompanyInputBuild build = Build(TenK("CommonStockSharesOutstanding", 60m, Fy2024, "shares"));

        Assert.Equal("USD", build.Input.ReportingCurrency);
        Assert.Equal(0, build.DroppedForeignCurrencyFacts);
    }

    [Theory]
    [InlineData("usd", "USD")]
    [InlineData("cad", "CAD")]
    [InlineData("cad/shares", "CAD")]
    [InlineData("usd/shares", "USD")]
    [InlineData("shares", null)]
    [InlineData("pure", null)]
    [InlineData("usd/per_unit", null)]
    [InlineData("u2", null)]
    public void CurrencyOfUnit_WhenGivenAStoredUnit_GivesItsCurrencyOrNull(string unit, string? expected) {
        Assert.Equal(expected, ScoringCoreAdapter.CurrencyOfUnit(unit));
    }

    #endregion

    #region Contract

    [Fact]
    public void BuildCompanyInput_WhenSignsAreWrongInTheFacts_StillPassesTheCoresValidationAndAggregates() {
        var values = new List<ScoringConceptValue>();
        for (int i = 0; i < 6; i++) {
            var date = new DateOnly(2019 + i, 12, 31);
            values.Add(TenK("StockholdersEquity", 1000m + 100m * i, date));
            values.Add(TenK("NetIncomeLoss", 120m, date));
            values.Add(TenK("NetCashProvidedByUsedInOperatingActivities", 150m, date));
            values.Add(TenK("PaymentsToAcquirePropertyPlantAndEquipment", -40m, date));
            values.Add(TenK("ProceedsFromSaleOfPropertyPlantAndEquipment", -5m, date));
            values.Add(TenK("PaymentsOfDividends", -20m, date));
            values.Add(TenK("CashAndCashEquivalentsPeriodIncreaseDecrease", 10m, date));
            values.Add(TenK("RetainedEarningsAccumulatedDeficit", 400m + 50m * i, date));
        }

        CompanyInput input = ScoringCoreAdapter.BuildCompanyInput(CompanyId, values).Input;

        Result valid = InputValidator.Validate(input);
        Assert.True(valid.IsSuccess, valid.ErrorMessage);
        Result<CompanyFigures> figures = Aggregator.Aggregate(input, new AggregationRules());
        Assert.True(figures.IsSuccess, figures.ErrorMessage);
        Assert.Equal(5, figures.Value!.HistoryYears);
    }

    #endregion
}
