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
