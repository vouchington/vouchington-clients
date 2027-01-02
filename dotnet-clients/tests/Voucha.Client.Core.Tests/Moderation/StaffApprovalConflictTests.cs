using System.Net;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Navigation;
using Xunit;

namespace Voucha.Client.Core.Tests.Moderation;

public sealed class StaffApprovalConflictTests
{
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task AppealConflictOnlyRetriesThePrimaryRead(bool wrongRow)
  {
    var token = TestContext.Current.CancellationToken;
    var service = new ModerationAppealsTestService();
    using var model = new ModerationAppealsViewModel(service, new NavigationViewer(true, ["administrator"]));
    await model.LoadWithDetailAsync(token);
    var item = Assert.Single(model.Appeals);
    const string reviewed = "  Exact text  ";
    model.SetDraft(item, reviewed);
    service.ApprovalFailure = new HttpRequestException("Changed", null, HttpStatusCode.Conflict);
    if (wrongRow) service.Details.Enqueue(item with { Id = "other" });
    service.Details.Enqueue(item with { PublicResponse = "Current", ApprovedAt = DateTimeOffset.UtcNow });
    service.Calls.Clear();

    await model.ApproveAsync(item, token);

    Assert.Equal(reviewed, service.ReviewedResponse);
    Assert.Equal([$"update:{item.Id}:{reviewed}", $"approve:{item.Id}", $"primary:{item.Id}"], service.Calls);
    if (wrongRow)
    {
      Assert.False(model.CanApprove(item));
      Assert.True(model.NeedsApprovalRefresh(item.Id));
      await model.ApproveAsync(item, token);
      await model.RefreshApprovalAsync(item.Id, token);
      Assert.Equal(4, service.Calls.Count);
      Assert.Equal($"primary:{item.Id}", service.Calls.Last());
    }
    var current = Assert.Single(model.Appeals);
    Assert.Equal("Current", model.DraftFor(current));
    Assert.False(model.NeedsApprovalRefresh(item.Id));
    Assert.False(model.CanApprove(current));
    Assert.NotNull(model.ErrorMessage);
  }

  [Fact]
  public async Task AppealSaveFailureKeepsDraftAndSkipsApproval()
  {
    var token = TestContext.Current.CancellationToken;
    var service = new ModerationAppealsTestService();
    using var model = new ModerationAppealsViewModel(service, new NavigationViewer(true, ["administrator"]));
    await model.LoadWithDetailAsync(token);
    var item = Assert.Single(model.Appeals);
    model.SetDraft(item, "Local");
    service.NextError = new HttpRequestException("Conflict", null, HttpStatusCode.Conflict);
    service.Calls.Clear();

    await model.ApproveAsync(item, token);

    Assert.Equal([$"update:{item.Id}:Local"], service.Calls);
    Assert.Equal("Local", model.DraftFor(item));
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task DisputeConflictOnlyRetriesThePrimaryRead(bool wrongRow)
  {
    var token = TestContext.Current.CancellationToken;
    var service = new ModerationDisputesTestService();
    using var model = new ModerationDisputesViewModel(service, new NavigationViewer(true, ["administrator"]));
    await model.LoadWithDetailAsync(token);
    var item = Assert.Single(model.Disputes);
    const string reviewed = "  Exact text  ";
    model.SetPublicResponseDraft(item, reviewed);
    service.ApprovalFailure = new HttpRequestException("Changed", null, HttpStatusCode.Conflict);
    if (wrongRow) service.Refreshes.Enqueue(item with { Id = "other" });
    service.Refreshes.Enqueue(item with { PublicResponse = "Current", ApprovedAt = DateTimeOffset.UtcNow });
    service.Calls.Clear();

    await model.ApproveAsync(item, token);

    Assert.Equal(reviewed, service.ReviewedResponse);
    Assert.Equal([$"update:{item.Id}:{reviewed}", $"approve:{item.Id}", $"primary:{item.Id}"], service.Calls);
    if (wrongRow)
    {
      Assert.False(model.CanApprove(item));
      Assert.True(model.NeedsApprovalRefresh(item.Id));
      await model.ApproveAsync(item, token);
      await model.RefreshApprovalAsync(item.Id, token);
      Assert.Equal(4, service.Calls.Count);
      Assert.Equal($"primary:{item.Id}", service.Calls.Last());
    }
    var current = Assert.Single(model.Disputes);
    Assert.Equal("Current", model.PublicResponseDraftFor(current));
    Assert.False(model.NeedsApprovalRefresh(item.Id));
    Assert.False(model.CanApprove(current));
    Assert.NotNull(model.ErrorMessage);
  }

  [Fact]
  public async Task DisputeSaveFailureKeepsDraftAndSkipsApproval()
  {
    var token = TestContext.Current.CancellationToken;
    var service = new ModerationDisputesTestService();
    using var model = new ModerationDisputesViewModel(service, new NavigationViewer(true, ["administrator"]));
    await model.LoadWithDetailAsync(token);
    var item = Assert.Single(model.Disputes);
    model.SetPublicResponseDraft(item, "Local");
    service.NextError = new HttpRequestException("Conflict", null, HttpStatusCode.Conflict);
    service.Calls.Clear();

    await model.ApproveAsync(item, token);

    Assert.Equal([$"update:{item.Id}:Local"], service.Calls);
    Assert.Equal("Local", model.PublicResponseDraftFor(item));
  }
}
