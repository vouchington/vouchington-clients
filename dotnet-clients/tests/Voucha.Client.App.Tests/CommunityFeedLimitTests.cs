using System.Net;
using System.Reflection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class CommunityFeedLimitTests
{
  [Fact]
  public async Task AddingSourceShowsConfiguredLimitAndRelocalizesWithoutAnotherWrite()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    UiCopy.UseLocalization(UiLocalization.English);
    var app = new Application();
    foreach (var key in UiMessageKey.All) app.Resources[key.Value] = UiLocalization.English.Localize(key);
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(locale);
    var session = new Session();
    var service = DispatchProxy.Create<ICommunitiesService, FeedService>();
    var feeds = (FeedService)(object)service;
    using var model = new CommunityDetailViewModel(service, session, localization, locale);
    var page = new CommunityListsPage(model, session) { Slug = "builders" };
    await model.LoadSurfaceAsync("builders", CommunityDetailSurfaceSection.Lists, TestContext.Current.CancellationToken);
    var picker = Assert.Single(VisualTreeElements.Descendants<Picker>(page));
    picker.SelectedIndex = picker.Items.IndexOf(localization.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesSources));
    Assert.Single(VisualTreeElements.Descendants<Entry>(page)).Text = "feed-id";
    Assert.Single(VisualTreeElements.Descendants<Button>(page),
        button => button.Text == localization.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesAdd)).SendClicked();

    const string expected = "This list allows up to 17 feeds. Remove feeds until the list is below the limit, then try again.";
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.IsVisible && label.Text == expected);
    locale.ApplySavedLocale("es");
    var translated = localization.Format(UiMessageKey.ExtractedCommunitiesAddCommunityListItemFormFeedLimitReachedF93c20b1, ("limit", 17));
    Assert.NotEqual(expected, translated);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.IsVisible && label.Text == translated);
    Assert.Equal(new CommunityListItemRequest(RssFeedId: "feed-id"), Assert.Single(feeds.Writes));
  }

  public class FeedService : CommunityServiceProxy
  {
    public List<CommunityListItemRequest> Writes { get; } = [];

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
      if (targetMethod?.Name != nameof(ICommunitiesService.AddListItemAsync)) return base.Invoke(targetMethod, args);
      Writes.Add((CommunityListItemRequest)args![1]!);
      return Task.FromException(new VouchaApiException(HttpStatusCode.UnprocessableEntity,
          """{"code":"community_list_feed_limit_reached","limit":17}"""));
    }
  }

  private sealed class Session : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; } = new(new User("moderator-1", "viewer", Roles: ["user"]));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
