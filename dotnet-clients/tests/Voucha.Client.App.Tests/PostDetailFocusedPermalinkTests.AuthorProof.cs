using System.Net;
using Microsoft.Maui.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PostDetailFocusedPermalinkTests
{
  [Fact]
  public async Task RemovingVerifiedProofClearsTheBadgeEvenWhenTheStatusReloadFails()
  {
    PrepareCollapseResources();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    var session = new SessionStore(new(new User("author", "author")));
    var post = new Post("post", "review", null, "Text", "author");
    var service = new ThreadService(new PostResponse(post), Response([]), Response([]));
    var binding = new PostDetailPageBinding(new CommentThreadViewModel(service, post.Id, "author"), session);
    await binding.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
    using var handler = new RecordingHandler([
        new("""{"hasProof":true,"proofVerified":true,"canVerify":false,"legalHold":false}"""),
        new("", HttpStatusCode.NoContent), new("", HttpStatusCode.ServiceUnavailable)]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = AuthorProofViewModel.ForPost(post, session, new VouchaApiClient(http))!;
    var panel = new AuthorProofPanel(model, () => Task.FromResult(true));
    var page = new PostDetailPage { BindingContext = binding };
    page.FindByName<ContentView>("AuthorProofHost").Content = panel;
    var badge = Assert.Single(page.GetVisualTreeDescendants().OfType<Label>(), label => label.AutomationId == "proof-verified");
    await panel.LoadAsync();
    Assert.True(badge.IsVisible);
    Assert.Single(panel.Children.OfType<Button>()).SendClicked();
    await PageTestWait.WaitUntilAsync(() => !model.Busy);
    Assert.Equal(UiMessageKey.SharedProofRemoved, model.Message?.Key);
    Assert.Null(model.Status);
    Assert.False(badge.IsVisible);
    binding.RefreshRows();
    Assert.False(badge.IsVisible);
  }

  [Fact]
  public async Task ProofActionsExplainARefusalWithoutLosingTheRefreshedStatus()
  {
    PrepareCollapseResources();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    var requested = new RecordedResponse(ApiFixtureLoader.LoadResponse("native.posts.author-proof.requested"));
    var attached = new RecordedResponse(ApiFixtureLoader.LoadResponse("native.posts.author-proof.attached"));
    using var handler = new RecordingHandler([requested,
        new("""{"message":"Proof is already attached or the deadline has passed"}""", HttpStatusCode.Conflict), attached,
        new("""{"error":{"message":"Only approved members may contribute."}}""", HttpStatusCode.Forbidden), attached]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new SessionStore(new(new User("author", "author")));
    var model = AuthorProofViewModel.ForPost(new Post("post", "review", null, "Text", "author"), session, new VouchaApiClient(http))!;
    var panel = new AuthorProofPanel(model, () => Task.FromResult(true),
        () => Task.FromResult<Stream?>(new MemoryStream("%PDF-proof"u8.ToArray())));
    var page = new PostDetailPage();
    page.FindByName<ContentView>("AuthorProofHost").Content = panel;
    await panel.LoadAsync();
    Assert.Single(panel.Children.OfType<Button>()).SendClicked();
    await PageTestWait.WaitUntilAsync(() => model.CanRemove);
    Assert.Contains(panel.Children.OfType<Label>(), label => label.Text == "Proof is already attached or the deadline has passed");

    Assert.Single(panel.Children.OfType<Button>()).SendClicked();
    await PageTestWait.WaitUntilAsync(() => !model.Busy);
    Assert.Contains(panel.Children.OfType<Label>(), label => label.Text == "Only approved members may contribute.");
    Assert.DoesNotContain(panel.Children.OfType<Label>(), label => label.Text == "Proof is already attached or the deadline has passed");
    Assert.Equal([HttpMethod.Get, HttpMethod.Post, HttpMethod.Get, HttpMethod.Delete, HttpMethod.Get], handler.Requests.Select(r => r.Method));
  }

  [Fact]
  public async Task AuthorProofActionsRequireAPickAndConfirmationAndReflectFreshStatus()
  {
    PrepareCollapseResources();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    var requested = new RecordedResponse(ApiFixtureLoader.LoadResponse("native.posts.author-proof.requested"));
    var attached = new RecordedResponse(ApiFixtureLoader.LoadResponse("native.posts.author-proof.attached"));
    using var handler = new RecordingHandler([new("", HttpStatusCode.ServiceUnavailable),
        requested, new("", HttpStatusCode.NoContent), attached, new("", HttpStatusCode.NoContent), requested]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new SessionStore(new(new User("author", "author")));
    var model = AuthorProofViewModel.ForPost(new Post("post", "review", null, "Text", "author"), session, new VouchaApiClient(http))!;
    var confirmed = false;
    var picks = 0;
    var panel = new AuthorProofPanel(model, () => Task.FromResult(confirmed), () =>
    {
      picks++;
      return Task.FromResult<Stream?>(new MemoryStream("%PDF-"u8.ToArray()));
    });
    var page = new PostDetailPage();
    page.FindByName<ContentView>("AuthorProofHost").Content = panel;
    Button Action(UiMessageKey key)
    {
      var button = Assert.Single(panel.GetVisualTreeDescendants().OfType<Button>());
      Assert.Equal(key.Value, button.AutomationId);
      return button;
    }

    await panel.LoadAsync();
    Action(UiMessageKey.SharedProofRetryLoad).SendClicked();
    await PageTestWait.WaitUntilAsync(() => model.CanUpload);
    Assert.Contains(panel.Children.OfType<Label>(), l => l.Text?.Contains("2026", StringComparison.Ordinal) == true);
    Assert.Equal(0, picks);
    Action(UiMessageKey.SharedProofUpload).SendClicked();
    await PageTestWait.WaitUntilAsync(() => model.CanRemove);
    Assert.Equal(1, picks);
    Action(UiMessageKey.SharedProofRemove).SendClicked();
    Assert.Equal(4, handler.Requests.Count);
    confirmed = true;
    Action(UiMessageKey.SharedProofRemove).SendClicked();
    await PageTestWait.WaitUntilAsync(() => model.CanUpload);
    Assert.Equal(HttpMethod.Delete, handler.Requests[4].Method);
    Assert.Equal(6, handler.Requests.Count);
    panel.Close();
    Assert.Empty(panel.Children);
  }
}
