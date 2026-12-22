using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;
using Xunit;

namespace Voucha.Client.Core.Tests.Api;

public sealed class ModerationIndicatorTests
{
  [Theory]
  [InlineData("default", 4, true)]
  [InlineData("page-2", 3, false)]
  public void DecodesEntityAndDuplicateClusters(string page, int count, bool more)
  {
    var response = Decode<StaffClusteredModerationReportsResponse>("native.moderation.reports.clustered." + page);
    Assert.Equal(count, response.Clusters.Count);
    Assert.Equal(more, response.PageInfo.HasNextPage);
    var duplicate = Assert.Single(response.DuplicateClusters);
    Assert.Equal("content_hash_duplicate", duplicate.Signal);
    Assert.Equal(3, duplicate.Clusters.Count);
    Assert.All(duplicate.Clusters, cluster =>
    {
      Assert.True(cluster.Indicators.ContentHashDuplicate);
      Assert.False(cluster.Indicators.EmbeddingsSimilarity);
    });
  }

  [Fact]
  public void CommunityRestrictionsDecodeWithoutSuggestion()
  {
    var response = Decode<CommunityRestrictionsResponse>("web.communities.restrictions.default");
    Assert.Empty(response.Results);
    Assert.Empty(response.CommunityRestrictions);
    Assert.False(response.PageInfo.HasNextPage);
  }

  [Theory]
  [InlineData(true, false, "duplicate content")]
  [InlineData(false, true, "similar content")]
  [InlineData(true, true, "duplicate content, similar content")]
  public void ShowsOnlyActiveSignals(bool duplicate, bool similar, string expected)
  {
    var keys = ModerationLabels.IndicatorKeys(new ModerationReportIndicators(duplicate, similar));
    Assert.Equal(expected, string.Join(", ", keys.Select(UiLocalization.English.Localize)));
  }

  private static T Decode<T>(string id) =>
      JsonSerializer.Deserialize<T>(ApiFixtureLoader.LoadResponse(id), VouchaApiJson.Options)!;
}
