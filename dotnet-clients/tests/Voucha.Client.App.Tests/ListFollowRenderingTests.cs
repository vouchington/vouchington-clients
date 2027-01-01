using System.Net;
using Voucha.Client.Core.Api;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Lists;
using Voucha.Client.Core.Localization;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PublicEntityProvenanceRenderingTests
{
  [Fact]
  public async Task PublicReaderUsesViewerWhoSignedInDuringListLoad()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    foreach (var key in UiMessageKey.All) Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    using var model = new ListsViewModel(Client(
        """{"list":{"id":"l1","visibility":"public","owner_user_id":"writer","name":"Outdoors"}}""",
        Fixture("native.list-items.default"), """{"bookmarks":{"follow":true}}"""), publicListId: "l1");
    var session = new MutableStaffSessionStore();
    var member = session.Current with { Identity = session.Current.Identity! with { Roles = [] } };
    session.SetCurrentWithoutNotification(SessionSnapshot.Anonymous);
    var page = new ListsPage(model, session);
    Task? changed = null;
    model.PropertyChanged += (_, change) =>
    {
      if (change.PropertyName != nameof(model.IsLoading) || !model.IsLoading) return;
      session.SetCurrentWithoutNotification(member);
      changed = ((ListsPageBinding)page.BindingContext).RefreshAfterSessionChangedAsync();
    };
    await page.LoadPageAsync();
    Assert.NotNull(changed);
    await changed;
    var unfollow = UiCopy.Localize(UiMessageKey.NativeDotnetDynamicUnfollow);
    Assert.Contains(VisualTreeElements.Descendants<Button>(page), button => button.Text == unfollow);
  }

  [Fact]
  public async Task PublicReaderShowsCurrentBookmarkAndHidesItAfterSignOut()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    foreach (var key in UiMessageKey.All) Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    using var model = new ListsViewModel(Client(
        """{"list":{"id":"l1","visibility":"public","owner_user_id":"writer","name":"Outdoors"}}""",
        Fixture("native.list-items.default"), """{"bookmarks":{"follow":true}}"""), publicListId: "l1");
    var session = new MutableStaffSessionStore();
    var page = new ListsPage(model, session);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    await page.LoadFollowsAsync(session.Current);
    var unfollow = UiCopy.Localize(UiMessageKey.NativeDotnetDynamicUnfollow);
    Assert.Contains(VisualTreeElements.Descendants<Button>(page), button => button.Text == unfollow);
    session.SetCurrentWithoutNotification(SessionSnapshot.Anonymous);
    await page.LoadFollowsAsync(session.Current);
    Assert.DoesNotContain(VisualTreeElements.Descendants<Button>(page), button => button.Text == unfollow);
  }

  [Fact]
  public async Task RefusedUnfollowLeavesLoadMoreAndPageFailureOffersRetry()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    foreach (var key in UiMessageKey.All) Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    using var http = new HttpClient(new RefusedUnfollowHandler()) { BaseAddress = new Uri("https://api.test") };
    using var model = new ListsViewModel(new VouchaApiClient(http));
    var session = new MutableStaffSessionStore();
    var page = new ListsPage(model, session);
    await page.LoadFollowsAsync(session.Current);
    var controls = page.FindByName<VerticalStackLayout>("FollowControls");
    Button Find(string text) => Assert.Single(VisualTreeElements.Descendants<Button>(controls), button => button.Text == text);
    ((IButtonController)Find("Unfollow unavailable list 1")).SendClicked();
    Assert.Equal(UiCopy.Localize(UiMessageKey.NativeDotnetCsharpActionFailed),
        Assert.IsType<Label>(controls.Children[2]).Text);
    Assert.True(Find("Unfollow unavailable list 2").IsEnabled);
    ((IButtonController)Find(UiCopy.Localize(UiMessageKey.NativeSwiftCommonLoadMore))).SendClicked();
    Assert.True(Find(UiCopy.Localize(UiMessageKey.NativeCommonRetry)).IsEnabled);
    Assert.True(Find("Unfollow unavailable list 1").IsEnabled);
  }

  [Fact]
  public async Task ReturningDuringUnfollowKeepsThePendingRemoval()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    foreach (var key in UiMessageKey.All) Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    using var handler = new HeldUnfollowHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new ListsViewModel(new VouchaApiClient(http));
    var session = new MutableStaffSessionStore();
    var page = new ListsPage(model, session);
    await page.LoadFollowsAsync(session.Current);
    var controls = page.FindByName<VerticalStackLayout>("FollowControls");
    Button? Remove() => VisualTreeElements.Descendants<Button>(controls)
        .SingleOrDefault(button => button.Text == "Unfollow unavailable list 1");
    ((IButtonController)Remove()!).SendClicked();
    page.LeaveFollows();
    Assert.Empty(controls.Children);
    try
    {
      await page.LoadFollowsAsync(session.Current);
      Assert.False(Remove()!.IsEnabled);
    }
    finally
    {
      handler.Removal.SetResult(new HttpResponseMessage(HttpStatusCode.NoContent));
    }
    await PageTestWait.WaitUntilAsync(() => Remove() is null);
    Assert.Equal(2, handler.Reads);
  }

  private sealed class HeldUnfollowHandler : HttpMessageHandler
  {
    public TaskCompletionSource<HttpResponseMessage> Removal { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Reads { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Delete) return Removal.Task.WaitAsync(cancellationToken);
      Reads++;
      return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = new StringContent("""
            {"results":[],"lists":{},"unavailable_list_ids":["a"],"page_info":{"has_next_page":false}}
            """)
      });
    }
  }

  private sealed class RefusedUnfollowHandler : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Delete)
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Conflict));
      if (request.RequestUri!.Query.Contains("after=later", StringComparison.Ordinal))
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
      return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = new StringContent("""
            {"results":[],"lists":{},"unavailable_list_ids":["a","b"],"page_info":{"has_next_page":true,"end_cursor":"later"}}
            """)
      });
    }
  }

  [Fact]
  public async Task FollowedLibraryOpensSeparateReaderAndOffersRemovalForHiddenLists()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    foreach (var key in UiMessageKey.All) Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    using var model = new ListsViewModel(Client("""
        {"results":[{"id":"list-2"}],"lists":{"list-2":{"id":"list-2","visibility":"public",
        "owner_user_id":"writer","name":"Travel"}},"unavailable_list_ids":["secret"],"page_info":{"has_next_page":true,"end_cursor":"later"}}
        """, "{}"));
    var session = new MutableStaffSessionStore();
    var page = new ListsPage(model, session);
    var navigation = new NavigationPage(page);
    await page.LoadFollowsAsync(session.Current);
    var buttons = VisualTreeElements.Descendants<Button>(page).ToList();
    Assert.Contains(buttons, button => button.Text == "Unfollow unavailable list 1");
    Assert.Contains(buttons, button => button.Text == UiCopy.Localize(UiMessageKey.NativeSwiftCommonLoadMore));
    var open = Assert.Single(buttons, button => button.Text == "Travel");
    ((IButtonController)open).SendClicked();
    var detail = Assert.IsType<ListsPage>(navigation.Navigation.NavigationStack.Last());
    var reader = Assert.IsType<ListsPageBinding>(detail.BindingContext);
    Assert.True(reader.IsPublicList);
    Assert.False(reader.CanSaveSelectedList);
    Assert.Null(model.SelectedList);
    session.SetCurrentWithoutNotification(SessionSnapshot.Anonymous);
    await page.LoadFollowsAsync(session.Current);
    Assert.DoesNotContain(VisualTreeElements.Descendants<Button>(page), button => button.Text == "Travel");
  }
}
