using System.Net;
using System.Reflection;
using Microsoft.Maui.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PostComposeLocalPreviewPageTests
{
  [Fact]
  public async Task SignOutDuringPlanComparisonClearsRetainedPreviewsBeforeReturn()
  {
    using var refusal = new RecordingHandler(ApiFixtureLoader.LoadResponse("native.posts.create.quota"), HttpStatusCode.TooManyRequests);
    using var http = new HttpClient(refusal) { BaseAddress = new Uri("https://api.test") };
    using var catalog = new RecordingHandler(ApiFixtureLoader.LoadResponse("native.memberships.plans.default"), HttpStatusCode.OK);
    using var catalogHttp = new HttpClient(catalog) { BaseAddress = new Uri("https://api.test") };
    var session = new ComposerSession();
    var (page, model, locale) = CreatePage(posts: new ApiPostsService(new VouchaApiClient(http)),
        client: new VouchaApiClient(catalogHttp), session: session);
    using var controller = locale;
    using var composer = model;
    var navigation = new NavigationPage(page);
    model.AttachFollowUpSession();
    model.Title = "Travel plans";
    model.Markdown = "Where should we go?";
    model.TurnstileToken = "test-token";
    page.FindByName<Button>("PublishButton").SendClicked();
    Assert.True(model.TryAddImageDraft(new PostComposeImageDraft(
        "ready-image", 0, LocalPreviewBytes: new byte[] { 1, 2, 3 })));
    page.FindByName<Button>("ViewPlansButton").SendClicked();
    Assert.NotSame(page, navigation.CurrentPage);
    typeof(PostComposePage).GetMethod("OnDisappearing", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(page, null);
    Assert.NotNull(Assert.Single(model.Images).LocalPreviewBytes);
    await session.SignOutAsync(TestContext.Current.CancellationToken);
    Assert.Empty(model.Images);
    Assert.Empty(model.Title);
    await navigation.PopAsync();
    Assert.Same(page, navigation.CurrentPage);
    Assert.Single(refusal.Requests);
  }

  private sealed class ComposerSession : ISessionStore
  {
    public SessionSnapshot Current { get; private set; } = new(new User("member", "member"));
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;

    public Task SignOutAsync(CancellationToken cancellationToken = default)
    {
      Current = SessionSnapshot.Anonymous;
      SessionChanged?.Invoke(this, new SessionChangedEventArgs(Current));
      return Task.CompletedTask;
    }

    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
