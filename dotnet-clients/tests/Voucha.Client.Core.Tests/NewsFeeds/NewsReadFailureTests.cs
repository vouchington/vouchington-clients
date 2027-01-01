using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.NewsFeeds;
using Xunit;

namespace Voucha.Client.Core.Tests.NewsFeeds;

public sealed partial class NewsFeedsViewModelTests
{
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task RefusedManualReadChangeKeepsReceiptAndReportsReasonAndDeadline(bool inline)
  {
    using var handler = new ReadBatchHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new ReaderSession { Current = new(new User("viewer", "viewer")) { NativeSessionEpoch = 4 } };
    using var model = new NewsFeedsViewModel(new ApiNewsFeedService(new(http)), NewsFeedScope.AllNews) { InlineReading = inline };
    var token = TestContext.Current.CancellationToken;
    model.UseViewer("viewer");
    model.BeginReading(session);
    await model.LoadAsync(token);
    var article = model.Items[0];
    article.ReadStatus.Confirm(true);
    var locale = UiLocalization.English;
    var deadline = new DateTimeOffset(2090, 2, 3, 4, 5, 6, TimeSpan.Zero);
    handler.Refusal = () => new(HttpStatusCode.TooManyRequests)
    {
      Headers = { RetryAfter = new(deadline) },
      Content = new StringContent("""{"message":"diagnostic"}"""),
    };
    await model.ToggleReadForViewerAsync(article, session.Current, token);
    Assert.True(article.IsRead);
    Assert.Equal(locale.Localize(UiMessageKey.SharedRateLimitRetryLater) + " " +
        locale.Format(UiMessageKey.SharedContributionRetryAt, ("wait", deadline.ToLocalTime().ToString("G", locale.Culture))),
        model.ErrorMessage);
    handler.Refusal = () => new(HttpStatusCode.Forbidden)
    {
      Content = new StringContent("""{"error":{"code":"STAFF_MFA_REQUIRED","message":"private"}}"""),
    };
    await model.ToggleReadForViewerAsync(article, session.Current, token);
    Assert.Equal(locale.Localize(UiMessageKey.SharedStaffMfaBannerBody), model.ErrorMessage);
    handler.Refusal = () => new(HttpStatusCode.UnprocessableEntity)
    {
      Content = new StringContent("""{"user_error_text":" This article is locked. ","message":"private"}"""),
    };
    await model.ToggleReadForViewerAsync(article, session.Current, token);
    Assert.Equal("This article is locked.", model.ErrorMessage);
    handler.Refusal = () => new(HttpStatusCode.BadRequest) { Content = new StringContent("""{"message":"private"}""") };
    await model.ToggleReadForViewerAsync(article, session.Current, token);
    Assert.Equal(locale.Localize(UiMessageKey.NativeDotnetCsharpActionFailed), model.ErrorMessage);
    Assert.True(article.IsRead);
    handler.Refusal = null;
    await model.ToggleReadForViewerAsync(article, session.Current, token);
    Assert.False(article.IsRead);
    Assert.Null(model.ErrorMessage);
  }

  [Theory]
  [InlineData(true, false, 180)]
  [InlineData(false, false, 300)]
  [InlineData(false, true, 300)]
  public async Task ArticleDetailKeepsTheRefusalAndRetryDelayUntilAConfirmedRetry(
      bool header, bool expired, int expectedSeconds)
  {
    var service = new FocusedReader();
    using var model = new RssFeedItemDetailViewModel(service, Article.Id, NewsFeedItemKind.Article, sessionStore: new ReaderSession());
    var token = TestContext.Current.CancellationToken;
    await model.LoadAsync(token);
    service.Write = Task.FromException(new VouchaApiException(HttpStatusCode.BadRequest,
        """{"error":{"user_error_text":"Check your subscription.","retry_after_seconds":300}}""",
        header ? TimeSpan.FromSeconds(180) : null)
    {
      RetryAfterDate = expired ? DateTimeOffset.UnixEpoch : null,
    });
    var start = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    await model.ChangeReadAsync(token);
    var end = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    var locale = UiLocalization.English;
    // The UI formats deadlines to whole seconds. Allow the response to cross a second boundary.
    var expected = Enumerable.Range(0, checked((int)(end - start + 1))).Select(offset =>
    {
      var time = DateTimeOffset.FromUnixTimeSeconds(start + offset + expectedSeconds);
      return "Check your subscription. " + locale.Format(UiMessageKey.SharedContributionRetryAt,
          ("wait", time.ToLocalTime().ToString("G", locale.Culture)));
    });
    Assert.Contains(model.ErrorMessage, expected);
    Assert.True(model.Detail!.Item.IsRead);
    service.Write = Task.CompletedTask;
    await model.RetryAsync(token);
    Assert.False(model.Detail.Item.IsRead);
    Assert.Null(model.ErrorMessage);
  }
}
