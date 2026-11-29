using System;
using System.Collections.Generic;
using Stocks.DataModels.Scoring;

namespace Stocks.EDGARScraper.Tests.Scoring;

public class ScoringModelTests {
    [Fact]
    public void DerivedMetrics_AllFieldsNullable() {
        var metrics = new DerivedMetrics(
            BookValue: null,
            MarketCap: null,
            DebtToEquityRatio: null,
            PriceToBookRatio: null,
            DebtToBookRatio: null,
            AdjustedRetainedEarnings: null,
            OldestRetainedEarnings: null,
            AverageNetCashFlow: null,
            AverageOwnerEarnings: null,
            AverageRoeCF: null,
            AverageRoeOE: null,
            EstimatedReturnCF: null,
            EstimatedReturnOE: null,
            CurrentDividendsPaid: null);

        Assert.Null(metrics.BookValue);
        Assert.Null(metrics.MarketCap);
        Assert.Null(metrics.DebtToEquityRatio);
        Assert.Null(metrics.PriceToBookRatio);
        Assert.Null(metrics.DebtToBookRatio);
        Assert.Null(metrics.AdjustedRetainedEarnings);
        Assert.Null(metrics.OldestRetainedEarnings);
        Assert.Null(metrics.AverageNetCashFlow);
        Assert.Null(metrics.AverageOwnerEarnings);
        Assert.Null(metrics.AverageRoeCF);
        Assert.Null(metrics.AverageRoeOE);
        Assert.Null(metrics.EstimatedReturnCF);
        Assert.Null(metrics.EstimatedReturnOE);
        Assert.Null(metrics.CurrentDividendsPaid);
    }
}
