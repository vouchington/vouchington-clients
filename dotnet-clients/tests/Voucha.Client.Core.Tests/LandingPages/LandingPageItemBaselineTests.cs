using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.LandingPages;
using Xunit;

namespace Voucha.Client.Core.Tests.LandingPages;

public sealed class LandingPageItemBaselineTests
{
  [Fact]
  public async Task ConsecutiveSavesUseEmptyThenOrderedServerIdsDespiteDraftChanges()
  {
    var cancellationToken = TestContext.Current.CancellationToken;
    var service = new LandingPagesFeatureService();
    using var model = new LandingPagesViewModel(service);
    await model.LoadAsync(cancellationToken);
    Assert.True(model.AddLink("B", "https://example.com/B"));
    Assert.True(model.AddLink("A", "https://example.com/A"));
    service.Page = service.Page with { Items = [Link("B"), Link("A")] };

    Assert.True(await model.SaveContentAsync(cancellationToken));
    Assert.Empty(service.LastReplaceBody!.ExpectedItemIds);
    model.MoveItem(model.DraftItems[1], -1);
    Assert.True(model.AddLink("C", "https://example.com/C"));
    service.Page = service.Page with { Items = [Link("A"), Link("B"), Link("C")] };

    Assert.True(await model.SaveContentAsync(cancellationToken));
    Assert.Equal(["id-B", "id-A"], service.LastReplaceBody.ExpectedItemIds);
    Assert.Equal(["A", "B", "C"], service.LastReplaceBody.Items.Select(item => item.Label));
  }

  [Fact]
  public async Task MatchingRemoteRemovalDoesNotChangeTheBaselineOfARetainedDraft()
  {
    var token = TestContext.Current.CancellationToken;
    var service = new LandingPagesFeatureService { Page = LandingPagesFeatureTestData.FixturePage([Link("A"), Link("B")]) };
    using var model = new LandingPagesViewModel(service);
    await model.LoadAsync(token);
    model.RemoveItem(model.DraftItems[1]);
    service.Page = service.Page with { Items = [Link("A")] };
    await model.LoadAsync(token);
    Assert.True(model.HasUnsavedItems);
    await model.LoadAsync(token);
    Assert.True(await model.SaveContentAsync(token));
    Assert.Equal(["id-A", "id-B"], service.LastReplaceBody!.ExpectedItemIds);
    Assert.False(model.HasUnsavedItems);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task NewAddressSurvivesAnEarlierDetailResponse(bool reselect)
  {
    var token = TestContext.Current.CancellationToken;
    var service = new LandingPagesFeatureService();
    using var model = new LandingPagesViewModel(service);
    var first = service.Page;
    var other = first with { Id = "other", Slug = "elsewhere", Title = "Elsewhere" };
    model.SetInitialSlug(first.Slug);
    await model.LoadAsync(token);
    service.PagesGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    service.PagesGate.SetResult(LandingPagesFeatureTestData.Pages(first, other));
    service.DetailGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    var pending = reselect ? model.SelectPageAsync(first.Id, token) : model.LoadAsync(token);
    Assert.False(pending.IsCompleted);
    model.SetInitialSlug(other.Slug);
    service.DetailGate.SetResult(new LandingPageDetailResponse(first));
    await pending;
    service.DetailGate = null;
    service.Page = other;
    await model.LoadAsync(token);
    Assert.Equal(other.Id, service.LastDetailPageId);
    Assert.Equal(other.Title, model.Title);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task RefreshAfterARemoteRenameKeepsTheDraftOnItsOriginalPage(bool reselect)
  {
    var token = TestContext.Current.CancellationToken;
    var service = new LandingPagesFeatureService { Page = LandingPagesFeatureTestData.FixturePage([Link("A")]) };
    using var model = new LandingPagesViewModel(service);
    model.SetInitialSlug(service.Page.Slug);
    await model.LoadAsync(token);
    var other = service.Page with { Id = "other" };
    service.Page = service.Page with { Slug = "renamed" };
    service.PagesGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    service.PagesGate.SetResult(LandingPagesFeatureTestData.Pages(other, service.Page));
    if (reselect) await model.SelectPageAsync(service.Page.Id, token);
    model.Title = "Draft title";
    model.Slug = "draft-slug";
    model.RemoveItem(Assert.Single(model.DraftItems));
    await model.LoadAsync(token);
    Assert.Equal(service.Page.Id, service.LastDetailPageId);
    await model.LoadAsync(token);
    Assert.Equal(service.Page.Id, service.LastDetailPageId);
    Assert.Equal(service.Page.Id, model.SelectedPage?.Id);
    Assert.Equal("Draft title", model.Title);
    Assert.Equal("draft-slug", model.Slug);
    Assert.True(model.HasUnsavedItems);
    Assert.Empty(model.DraftItems);
  }

  [Theory]
  [InlineData(HttpStatusCode.Conflict, "LANDING_PAGE_ITEMS_CHANGED", "This page changed elsewhere. Copy your edits and reload before saving again.")]
  [InlineData(HttpStatusCode.BadRequest, "LANDING_PAGE_SELECTION_UNAVAILABLE", "This entry is no longer available. Copy your changes before reloading.")]
  public async Task RemoteRemovalPreservesDraftAndOriginalPreconditionUntilExplicitReload(
      HttpStatusCode status, string code, string guidance)
  {
    var cancellationToken = TestContext.Current.CancellationToken;
    var service = new LandingPagesFeatureService { Page = LandingPagesFeatureTestData.FixturePage([Link("Old")]) };
    using var model = new LandingPagesViewModel(service);
    model.SetInitialSlug(service.Page.Slug);
    await model.LoadAsync(cancellationToken);
    Assert.True(model.AddLink("Draft", "https://example.com/Draft"));
    service.Page = service.Page with { Items = [] };
    service.ReplaceFailure = new VouchaApiException(status, $$"""{"code":"{{code}}","message":"raw failure"}""");
    await model.LoadAsync(cancellationToken);

    Assert.False(await model.SaveContentAsync(cancellationToken));
    Assert.Equal(["id-Old"], service.LastReplaceBody!.ExpectedItemIds);
    Assert.Equal(["Old", "Draft"], model.DraftItems.Cast<LandingPageLinkItem>().Select(item => item.Label));
    Assert.True(model.HasUnsavedItems);
    Assert.Equal(guidance, model.ErrorMessage);

    Assert.False(await model.SaveContentAsync(cancellationToken));
    Assert.Equal(["id-Old"], service.LastReplaceBody.ExpectedItemIds);
    model.Title = "Unsaved edits";
    await model.SelectPageAsync(service.Page.Id, cancellationToken);
    await model.LoadAsync(cancellationToken);
    Assert.Equal(2, model.DraftItems.Count);
    Assert.True(model.HasItemConflict);
    Assert.Equal(guidance, model.ErrorMessage);
    service.DetailFailure = new HttpRequestException("offline");
    await model.DiscardAndReloadItemsAsync(cancellationToken);
    Assert.Equal(2, model.DraftItems.Count);
    Assert.True(model.HasItemConflict);
    Assert.Equal(guidance, model.ItemConflictMessage);
    service.DetailFailure = null;
    service.Page = service.Page with { Slug = "renamed" };
    await model.DiscardAndReloadItemsAsync(cancellationToken);
    Assert.False(model.HasItemConflict);
    await model.LoadAsync(cancellationToken);
    Assert.Equal(service.Page.Id, model.SelectedPage?.Id);
    Assert.True(model.HasUnsavedMetadata);
    Assert.Equal("Unsaved edits", model.Title);
    Assert.Empty(model.DraftItems);
    Assert.Null(model.ErrorMessage);
    Assert.True(model.AddLink("New", "https://example.com/New"));
    service.ReplaceFailure = null;
    service.Page = service.Page with { Items = [Link("New")] };
    Assert.True(await model.SaveContentAsync(cancellationToken));
    Assert.Empty(service.LastReplaceBody.ExpectedItemIds);
  }

  private static LandingPageLinkItem Link(string name) => new($"id-{name}", name, new Uri($"https://example.com/{name}"));
}
