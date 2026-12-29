using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Moderation;

public sealed partial class ModerationReportsViewModelTests
{
  [Fact]
  public async Task FlatQueueShowsFailedTargetsAfterBulkRemovalReloadsPageOne()
  {
    var token = TestContext.Current.CancellationToken;
    var first = WithPageInfo(
        StaffReports(Ordinary("first", "post-first"), Ordinary("second", "post-second"),
            Ordinary("duplicate", "post-stale"), Ordinary("dismiss", "post-dismiss")), "next", true);
    var next = StaffReports(Ordinary("ok", "post-ok"), Ordinary("failed", "post-failed"), Ordinary("stale", "post-stale"));
    var handler = Handler(
        new RecordedResponse(first),
        new RecordedResponse(next),
        Fixture("native.moderation.delete-post.removed-from-community"),
        new RecordedResponse("{}", HttpStatusCode.InternalServerError),
        new RecordedResponse("{}", HttpStatusCode.Conflict),
        new RecordedResponse(first),
        Fixture("native.moderation.report-resolution.reviewed"),
        Fixture("native.moderation.delete-post.deleted"),
        Fixture("native.moderation.delete-post.deleted"),
        Fixture("native.moderation.delete-post.deleted"),
        new RecordedResponse(next));
    var model = ViewModel(handler, "administrator");
    await model.SetFiltersAsync(
        ModerationReportStatus.Pending, ModerationReportsMode.Flat, ModerationReportSort.CreatedAtDesc, token);
    await model.LoadMoreAsync(token);
    foreach (var id in new[] { "ok", "failed", "stale" }) model.ToggleSelection(id);

    await model.RemoveSelectedTargetsAsync(token);

    Assert.Equal(3, handler.Requests.Count(request => request.Method == HttpMethod.Delete));
    Assert.False(model.IsSelected("stale"));
    Assert.True(model.IsSelected("failed"));
    var errors = model.MissingDeletionFailures.Select(text => UiLocalization.English.Resolve(text)).ToArray();
    Assert.Equal(2, errors.Length);
    Assert.Contains(errors, text => text.Contains("post-failed", StringComparison.Ordinal));
    Assert.Contains(errors, text => text.Contains("post-stale", StringComparison.Ordinal));

    model.ToggleSelection("dismiss");
    Assert.Equal(new ModerationBulkResult(1, 0, 1), await model.DismissSelectedAsync(token));
    Assert.Equal(errors, model.MissingDeletionFailures.Select(text => UiLocalization.English.Resolve(text)));

    Assert.True(await model.RemoveTargetAsync("first", token));
    Assert.Equal(errors, model.MissingDeletionFailures.Select(text => UiLocalization.English.Resolve(text)));
    model.ToggleSelection("second");
    await model.RemoveSelectedTargetsAsync(token);
    Assert.Equal(errors, model.MissingDeletionFailures.Select(text => UiLocalization.English.Resolve(text)));
    Assert.Equal(5, handler.Requests.Count(request => request.Method == HttpMethod.Delete));

    model.ToggleSelection("duplicate");
    await model.RemoveSelectedTargetsAsync(token);
    Assert.Contains("post-failed", UiLocalization.English.Resolve(Assert.Single(model.MissingDeletionFailures)), StringComparison.Ordinal);
    Assert.False(model.RowErrors.ContainsKey("stale"));
    await model.LoadMoreAsync(token);
    Assert.Empty(model.MissingDeletionFailures);
  }
}
