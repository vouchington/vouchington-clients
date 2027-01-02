using System.Reflection;
using System.Text.Json;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.App.Support;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Images;
using Voucha.Client.Core.LandingPages;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Profiles;
using Voucha.Client.Core.Settings;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class ProfilePrivateMetricRenderingTests
{
  [Fact]
  public void ReadingCardReformatsCappedRepliesAfterLocaleChange()
  {
    using var controller = PrepareAdminProfile();
    using var localization = UiCopy.PushLocalization(new UiLocalization(controller));
    var card = new ReadingCardBody
    {
      Card = new(UiText.UserContent("Source"), null, null, null, 1000, true, null, null),
    };
    string? Count() => Assert.Single(VisualTreeElements.Descendants<Label>(card)).Text;
    var english = Count();
    Assert.Equal(UiCopy.CurrentLocalization.PostCount(1000, true, "comment"), english);

    controller.ApplySavedLocale("fr");

    Assert.NotEqual(english, Count());
    Assert.Equal(UiCopy.CurrentLocalization.PostCount(1000, true, "comment"), Count());
  }

  [Theory]
  [InlineData(true, true)]
  [InlineData(true, false)]
  [InlineData(false, false)]
  public async Task SharedProfileShowsNotesAndOnlyOwnerCanWithdraw(bool owner, bool unavailable)
  {
    using var controller = PrepareAdminProfile();
    using var model = new ProfileViewModel(
        DispatchProxy.Create<ISettingsService, MetricSettingsProxy>(),
        DispatchProxy.Create<ILandingPagesService, ProfilePageLocalAvatarPreviewTests.UnusedService>(),
        DispatchProxy.Create<IPostsService, ProfilePageLocalAvatarPreviewTests.PostsProxy>(),
        DispatchProxy.Create<IImageUploadService, ProfilePageLocalAvatarPreviewTests.UnusedService>(),
        new AppConfig(new Uri("https://api.test")), UiLocalization.English, controller);
    var store = new MetricSessionStore();
    if (!owner) store.ChangeIdentity("viewer");
    var handler = new SharesHandler(unavailable);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    model.ConfigureShares(new VouchaApiClient(http), store);
    var page = new ProfilePage(model);
    page.AttachMetricSession(store, "alice");
    await model.LoadPublicScopeAsync("alice", new(NativeUserProfileSection.Shares, NativeUserProfileCollectionKind.Shares),
        TestContext.Current.CancellationToken);
    Assert.Null(model.CollectionErrorMessage);
    Assert.True(Assert.Single(VisualTreeElements.Descendants<Button>(page), b => b.AutomationId == "profile-shared-rss").IsVisible);
    Assert.Equal("A note", Assert.Single(VisualTreeElements.Descendants<Label>(page), l => l.AutomationId == "profile-share-note" && l.IsVisible).Text);
    var action = unavailable ? "profile-share-remove" : "profile-share-delete";
    var delete = Assert.Single(VisualTreeElements.Descendants<Button>(page), b => b.AutomationId == action
        && b.CommandParameter is ProfileShareRow { HasNote: true });
    var row = Assert.IsType<ProfileShareRow>(delete.CommandParameter);
    if (unavailable)
    {
      Assert.Null(row.Card);
    }
    else
    {
      Assert.Equal("A hydrated post", row.Title);
      var card = Assert.Single(VisualTreeElements.Descendants<ReadingCardBody>(page), element => ReferenceEquals(element.Card, row.Card));
      Assert.Empty(VisualTreeElements.Descendants<NativeHtmlContentView>(card));
      var choices = VisualTreeElements.Descendants<RadioButton>(page).Where(button => button.Parent is FlexLayout).ToArray();
      Assert.Equal(3, choices.Length);
      choices[1].IsChecked = true;
      Assert.Equal(3, Assert.Single(VisualTreeElements.Descendants<NativeHtmlContentView>(card)).MaxLines);
      choices[2].IsChecked = true;
      Assert.Equal(-1, Assert.Single(VisualTreeElements.Descendants<NativeHtmlContentView>(card)).MaxLines);
    }
    Assert.Equal(unavailable, VisualTreeElements.Descendants<Label>(page)
        .Any(l => l.AutomationId == "profile-share-unavailable" && l.IsVisible));
    Assert.Equal(!unavailable, VisualTreeElements.Descendants<Button>(page)
        .Any(b => b.AutomationId == "profile-share-open" && b.IsVisible && ReferenceEquals(b.CommandParameter, row)));
    if (unavailable)
    {
      Assert.Null(row.Share.EntityId);
      Assert.Empty(row.Title);
      Assert.False(row.ShowDelete);
    }
    var other = Assert.Single(VisualTreeElements.Descendants<Button>(page),
        b => b.AutomationId == "profile-share-open" && b.Text == "Another post");
    var otherRow = Assert.IsType<ProfileShareRow>(other.CommandParameter);
    Assert.Equal(owner, delete.IsVisible);
    ((IButtonController)delete).SendClicked();
    if (owner)
    {
      try
      {
        Assert.True(handler.Deleted);
        Assert.False(delete.IsEnabled);
        Assert.True(other.IsEnabled);
        Assert.True(model.IsCurrentShare(otherRow));
      }
      finally
      {
        handler.Response.SetResult(new HttpResponseMessage(System.Net.HttpStatusCode.NoContent));
      }
      // The list changes before the page redraws; this turns true only after both.
      await PageTestWait.WaitUntilAsync(() => model.CanChangeShares);
      Assert.Single(model.ShareItems);
    }
    Assert.Equal(owner, handler.Deleted);
    Assert.False(model.ShowEmptyShares);
    Assert.Equal(owner, !VisualTreeElements.Descendants<Label>(page).Any(l => l.AutomationId == "profile-share-note" && l.IsVisible));
    Assert.True(model.IsCurrentShare(otherRow));
    store.ChangeIdentity("someone-else");
    Assert.False(model.IsCurrentShare(otherRow));
  }

  private sealed class SharesHandler(bool unavailable) : HttpMessageHandler
  {
    public TaskCompletionSource<HttpResponseMessage> Response { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool Deleted { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Delete)
      {
        Assert.Equal("/api/v1/shares/01900000-0000-7000-8000-000000000111", request.RequestUri?.AbsolutePath);
        Deleted = true;
        return Response.Task.WaitAsync(cancellationToken);
      }
      var source = unavailable ? "\"unavailable\":true" :
          """
          "entity_id":"01900000-0000-7000-8000-000000000112","entity_type":"post","post_type":"discussion","title":"A post"
          """;
      return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
      {
        Content = new StringContent($$$"""
          {"shares_visibility":"everyone","page_info":{"has_next_page":false},
           "posts":{"01900000-0000-7000-8000-000000000112":{
           "id":"01900000-0000-7000-8000-000000000112","title":"A hydrated post","post_type":"discussion",
           "markdown":"Shared text","created_at":"2026-01-01T00:00:00Z"}},
           "results":[{"id":"01900000-0000-7000-8000-000000000111","shared_at":"2026-01-01T00:00:00Z",
           {{{source}}},"note":"A note"},
           {"id":"01900000-0000-7000-8000-000000000113","shared_at":"2026-01-01T00:00:00Z",
           "entity_id":"01900000-0000-7000-8000-000000000114","entity_type":"post","post_type":"discussion",
           "title":"Another post"}]}
          """, System.Text.Encoding.UTF8, "application/json"),
      });
    }
  }
}
