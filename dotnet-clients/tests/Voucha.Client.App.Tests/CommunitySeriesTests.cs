using System.Reflection;
using System.Text.Json;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class CommunitySeriesTests
{
  [Fact]
  public async Task PostsLinkToSiblingsByIdWithoutRevealingRejectedOrSingleEntryPreviews()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var service = DispatchProxy.Create<ICommunitiesService, SeriesService>();
    var model = new CommunityDetailViewModel(service, new AnonymousSessionStore());
    await model.LoadAsync("community-1", TestContext.Current.CancellationToken);
    Assert.Equal(3, model.Posts.Count);
    var page = new CommunityDetailPage(model, new AnonymousSessionStore());
    var links = Assert.Single(VisualTreeElements.Descendants<ExperienceSeriesLinksView>(page));
    Assert.Contains(VisualTreeElements.Descendants<Label>(links), label => label.Text == "Current");
    Assert.Equal("Next experience", Assert.Single(VisualTreeElements.Descendants<Button>(links)).Text);
    Assert.Equal("/experience/two", Assert.Single(links.Rows!, row => row.IsLink).Path);
  }

  public class SeriesService : CommunityServiceProxy
  {
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
      if (targetMethod?.Name != nameof(ICommunitiesService.FetchPostsAsync)) return base.Invoke(targetMethod, args);
      const string body = """
          {"results":[{"id":"one"},{"id":"removed"},{"id":"only"}],"posts":{
            "one":{"id":"one","post_type":"experience","title":"First",
                   "experience_series_preview":[{"id":"one","title":"Current"},
                                                {"id":"two","title":"Next experience","slug":"next"}]},
            "removed":{"id":"removed","post_type":"experience","clearance_status":"rejected",
                       "experience_series_preview":[{"id":"hidden","title":"Hidden"}]},
            "only":{"id":"only","post_type":"experience",
                    "experience_series_preview":[{"id":"only","title":"No siblings"}]}
          },"posts_metrics":{},"communities":{},"page_info":{"has_next_page":false}}
          """;
      return Task.FromResult(JsonSerializer.Deserialize<CommunityPostsResponse>(body, VouchaApiJson.Options)!);
    }
  }
}
