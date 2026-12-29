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
    var shell = new AppShell();
    var app = new SeriesApplication(shell);
    ((Microsoft.Maui.IApplication)app).CreateWindow(null!);
    Assert.Same(shell, Shell.Current);
    var service = DispatchProxy.Create<ICommunitiesService, SeriesService>();
    var model = new CommunityDetailViewModel(service, new AnonymousSessionStore());
    var page = new CommunityPostsPage(model, new AnonymousSessionStore());
    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.Posts, TestContext.Current.CancellationToken);
    Assert.Equal(3, model.Posts.Count);
    var collection = Assert.IsType<CollectionView>(typeof(CommunitySectionPage)
        .GetField("rowsView", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(page));
    var rows = Assert.IsAssignableFrom<IReadOnlyList<CommunitySummaryRow>>(collection.ItemsSource);
    var row = Assert.IsType<VerticalStackLayout>(collection.ItemTemplate!.CreateContent());
    row.BindingContext = rows.Single(item => item.Id == "one");
    var links = Assert.Single(VisualTreeElements.Descendants<ExperienceSeriesLinksView>(row));
    Assert.True(links.IsVisible);
    Assert.Contains(VisualTreeElements.Descendants<Label>(links), label => label.Text == "Current");
    var next = Assert.Single(VisualTreeElements.Descendants<Button>(links));
    Assert.Equal("Next experience", next.Text);
    ((IButtonController)next).SendClicked();
    Assert.Equal("/experience/two", shell.LastOpenedPath);
    foreach (var id in new[] { "removed", "only" })
    {
      row.BindingContext = rows.Single(item => item.Id == id);
      Assert.False(links.IsVisible);
      Assert.Empty(links.Children);
    }
  }

  private sealed class SeriesApplication(AppShell shell) : Application
  {
    protected override Window CreateWindow(Microsoft.Maui.IActivationState? activationState) => new(shell);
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
