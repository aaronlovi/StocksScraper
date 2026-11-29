using Stocks.WebApi.Endpoints;

namespace Stocks.WebApi.Tests;

public class GrahamBacktestMinScoreTests {
    [Fact]
    public void ResolveMinScore_WhenNotGiven_IsAllSixteen() {
        Assert.Equal(16, GrahamBacktestEndpoints.ResolveMinScore(null));
    }

    [Theory]
    [InlineData(-3, 0)]
    [InlineData(0, 0)]
    [InlineData(14, 14)]
    [InlineData(16, 16)]
    [InlineData(17, 16)]
    public void ResolveMinScore_WhenGiven_ClampsToTheSixteenChecks(int given, int expected) {
        Assert.Equal(expected, GrahamBacktestEndpoints.ResolveMinScore(given));
    }
}
