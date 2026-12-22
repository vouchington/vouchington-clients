using System.Net;
using Voucha.Client.Core.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Api;

public sealed partial class VouchaApiClientTests
{
  [Fact]
  public async Task FetchGrowthMetricsAsyncUsesSharedFixture()
  {
    var (client, handler) = CreateClient("web.growth-metrics.default");

    var response = await client.FetchGrowthMetricsAsync(
        GrowthMetricsRange.ThirtyDays,
        TestContext.Current.CancellationToken);

    AssertRequest(handler, HttpMethod.Get, "/api/v1/growth-metrics?range=30d");
    Assert.Equal("30d", response.Range);
    Assert.Equal(1200, response.UserGrowth.TotalUsers);
    Assert.Equal(80, response.ContentProduction.PostsByType.Experience);
    Assert.Equal(2100, response.Engagement.VotesCast);
    Assert.Equal(2.4, response.NetworkEffects.ReferralCoefficient);
    Assert.Equal(60, response.Revenue.MembershipsByTier["plus"]);
  }

  [Theory]
  [InlineData("today")]
  [InlineData("7d")]
  [InlineData("30d")]
  [InlineData("90d")]
  [InlineData("all")]
  public void GrowthMetricsRangeTryParseAcceptsKnownRanges(string value)
  {
    Assert.True(GrowthMetricsRange.TryParse(value, out var range));
    Assert.Equal(value, range.Value);
  }

  [Fact]
  public void GrowthMetricsRangeTryParseRejectsUnknownRanges()
  {
    Assert.False(GrowthMetricsRange.TryParse("365d", out var range));
    Assert.True(string.IsNullOrWhiteSpace(range.Value));
  }

  [Fact]
  public async Task FetchGrowthMetricsAsyncDefaultsToThirtyDays()
  {
    var (client, handler) = CreateClient("web.growth-metrics.default");

    await client.FetchGrowthMetricsAsync(cancellationToken: TestContext.Current.CancellationToken);

    AssertRequest(handler, HttpMethod.Get, "/api/v1/growth-metrics?range=30d");
  }

  [Fact]
  public async Task FetchGrowthMetricsAsyncForwardsRange()
  {
    var (client, handler) = CreateClient("web.growth-metrics.default");

    await client.FetchGrowthMetricsAsync(
        GrowthMetricsRange.SevenDays,
        TestContext.Current.CancellationToken);

    AssertRequest(handler, HttpMethod.Get, "/api/v1/growth-metrics?range=7d");
  }
}
