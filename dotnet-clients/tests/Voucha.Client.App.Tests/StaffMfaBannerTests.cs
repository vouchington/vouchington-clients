using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Controls;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class StaffMfaBannerTests
{
  public StaffMfaBannerTests()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application
    {
      Resources =
      {
        ["shared.staffMfaBanner.title"] = "Title",
        ["shared.staffMfaBanner.body"] = "Body",
        ["shared.staffMfaBanner.link"] = "Link",
      },
    };
  }

  [Theory]
  [InlineData(true, true)]
  [InlineData(false, false)]
  [InlineData(null, false)]
  public void ShowsOnlyForATrueField(bool? field, bool visible)
  {
    var view = new StaffMfaBannerView(new Session(field), _ => Task.CompletedTask);

    Assert.Equal(visible, view.IsVisible);
  }

  [Fact]
  public void LinkOpensSignInSettings()
  {
    var opened = new List<string>();
    var view = new StaffMfaBannerView(new Session(true), path =>
    {
      opened.Add(path);
      return Task.CompletedTask;
    });

    var link = Assert.IsType<Button>(((VerticalStackLayout)view.Content).Children[^1]);
    link.SendClicked();

    Assert.Equal("Link", link.Text);
    Assert.Equal(["/my/identity"], opened);
  }

  [Fact]
  public void FollowsTheLiveSessionWhileThePageIsShown()
  {
    var session = new Session(true);
    var view = new StaffMfaBannerView(session, _ => Task.CompletedTask);

    session.Publish(false);
    Assert.False(view.IsVisible);

    view.Detach();
    session.Publish(true);
    Assert.False(view.IsVisible);

    view.Attach();
    Assert.True(view.IsVisible);
  }

  [Fact]
  public void HostPutsTheBannerAboveTheContentAndKeepsItsBindings()
  {
    var label = new Label();
    label.SetBinding(Label.TextProperty, static (Model model) => model.Name);
    var page = new ContentPage { Content = label, BindingContext = new Model("kept") };

    StaffMfaBannerHost.Attach(page, new Session(true), _ => Task.CompletedTask);
    var template = page.ControlTemplate;
    StaffMfaBannerHost.Attach(page, new Session(true), _ => Task.CompletedTask);

    Assert.NotNull(template);
    Assert.Same(template, page.ControlTemplate);
    Assert.Same(label, page.Content);
    Assert.Equal("kept", label.Text);
    page.BindingContext = new Model("later");
    Assert.Equal("later", label.Text);
    var layout = Assert.IsType<Grid>(((IVisualTreeElement)page).GetVisualChildren()[0]);
    Assert.IsType<StaffMfaBannerView>(layout.Children[0]);
    Assert.IsType<ContentPresenter>(layout.Children[1]);
  }

  [Fact]
  public void HostLeavesAPageAloneUntilTheSessionNeedsTheBanner()
  {
    var page = new ContentPage { Content = new Label() };
    var session = new Session(null);

    StaffMfaBannerHost.Attach(page, session, _ => Task.CompletedTask);
    Assert.Null(page.ControlTemplate);

    session.Publish(true);
    Assert.NotNull(page.ControlTemplate);
  }

  internal sealed record Model(string Name);

  private sealed class Session(bool? required) : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;

    public SessionSnapshot Current { get; private set; } = Snapshot(required);

    public void Publish(bool? field)
    {
      Current = Snapshot(field);
      SessionChanged?.Invoke(this, new SessionChangedEventArgs(Current));
    }

    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    private static SessionSnapshot Snapshot(bool? field) =>
        new(new User("member", "member", StaffMfaRequired: field));
  }
}
