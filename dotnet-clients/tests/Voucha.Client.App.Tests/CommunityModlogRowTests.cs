using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class CommunityModlogRowTests
{
  [Fact]
  public void ShowsTheLinkedTitleRuleAndReinstateButton()
  {
    var view = Render(new CommunityModlogDetails(
        UiText.UserContent("**Bold** title"), "ar", null, "/discussion/open-post",
        UiText.Verbatim("No links"), "source-1"));

    var title = Find<Button>(view, "community-modlog-post");
    Assert.Equal("**Bold** title", title.Text);
    Assert.Equal(FlowDirection.RightToLeft, title.FlowDirection);
    Assert.Equal("No links", Find<Label>(view, "community-modlog-rule").Text);
    var reinstate = Find<Button>(view, "community-modlog-reinstate");
    Assert.Equal("Reinstate", reinstate.Text);
    Assert.True(reinstate.IsEnabled);
  }

  [Fact]
  public void ShowsAnUnlinkedTitleWithoutAButtonOrRule()
  {
    var view = Render(new CommunityModlogDetails(
        UiText.Localized(UiMessageKey.ModerationModlogPostDeleted), null, null, null, null, null));

    Assert.Equal("This post was deleted.", Find<Label>(view, "community-modlog-post").Text);
    Assert.Empty(VisualTreeElements.Descendants<Button>(view));
    Assert.DoesNotContain(
        VisualTreeElements.Descendants<Label>(view), label => label.AutomationId == "community-modlog-rule");
  }

  [Fact]
  public void ALinkedTitleAsksTheAppForItsShellWhenClicked()
  {
    var services = new RecordingServices();
    var view = Render(new CommunityModlogDetails(
        UiText.UserContent("Title"), null, null, "/discussion/open-post", null, null), services);

    Find<Button>(view, "community-modlog-post").SendClicked();

    Assert.Equal([typeof(AppShell)], services.Requested);
  }

  [Fact]
  public async Task AnotherAccountReadsTheHistoryAgain()
  {
    Render(new CommunityModlogDetails(null, null, null, null, null, null));
    var session = new SessionStore();
    var model = new CommunityDetailViewModel(DispatchProxy.Create<ICommunitiesService, CommunityServiceProxy>(), session);
    var page = new CommunityModlogPage(model, session) { Slug = "community-1" };
    var loads = 0;
    model.PropertyChanged += (_, changed) =>
    {
      if (changed.PropertyName == nameof(model.State) && model.State == LoadState.Loading) loads++;
    };

    await RefreshAfterSessionChangedAsync(page);
    Assert.Equal(0, loads);

    session.Current = new(new User("user-2", "other", Roles: ["user"]));
    await RefreshAfterSessionChangedAsync(page);
    Assert.Equal(1, loads);
  }

  private static Task RefreshAfterSessionChangedAsync(CommunitySectionPage page) =>
      (Task)typeof(CommunitySectionPage).GetMethod("RefreshAfterSessionChangedAsync",
          BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, null)!;

  private static View Render(CommunityModlogDetails details, IServiceProvider? services = null)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    UiCopy.UseLocalization(UiLocalization.English);
    _ = new Application { Resources = { ["UiLocaleVersion"] = 0 } };
    foreach (var key in UiMessageKey.All)
      Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    var session = new SessionStore();
    var model = new CommunityDetailViewModel(DispatchProxy.Create<ICommunitiesService, CommunityServiceProxy>(), session);
    var page = new CommunityModlogPage(model, session, serviceProvider: services);
    var view = (View)typeof(CommunitySectionPage).GetMethod("ModlogRowTemplate",
        BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, null)!;
    view.BindingContext = new CommunitySummaryRow("entry-1", "remove", "Moderator", "") { Modlog = details };
    return view;
  }

  private static T Find<T>(Element root, string id) where T : Element =>
      Assert.Single(VisualTreeElements.Descendants<T>(root), element => element.AutomationId == id);

  private sealed class RecordingServices : IServiceProvider
  {
    public List<Type> Requested { get; } = [];

    public object? GetService(Type serviceType)
    {
      Requested.Add(serviceType);
      return null;
    }
  }

  private sealed class SessionStore : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; set; } = SessionSnapshot.Anonymous;
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
