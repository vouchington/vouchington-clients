using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Settings;
using Xunit;

namespace Voucha.Client.Core.Tests.Settings;

public sealed partial class SettingsViewModelActionsTests
{
  private const string ResultUnknownText =
      "We could not confirm the result. Check your API keys: if a new one is listed, revoke it and create another.";

  public enum LostAnswer
  {
    Connection,
    Timeout,
    Cancellation,
    BrokenBody,
    ServerError,
    Unavailable,
    UnreadableSuccess,
    EmptySuccess,
  }

  public static TheoryData<bool, LostAnswer> LostAnswers()
  {
    var data = new TheoryData<bool, LostAnswer>();
    foreach (var answer in Enum.GetValues<LostAnswer>())
    {
      data.Add(false, answer);
      data.Add(true, answer);
    }
    return data;
  }

  [Theory]
  [MemberData(nameof(LostAnswers))]
  public async Task AnApiKeyRequestWithoutAUsableAnswerSaysTheResultIsUnknown(bool rotate, LostAnswer answer)
  {
    using var harness = await ApiKeyConfirmationHarness.CreateAsync();
    Arrange(harness.Handler, answer);
    var listReads = harness.Service.FetchApiKeysCount;

    await harness.IssueAsync(rotate);

    Assert.Equal(ResultUnknownText, harness.Model.ErrorMessage);
    Assert.Single(harness.Handler.Proofs);
    Assert.Equal(listReads + 1, harness.Service.FetchApiKeysCount);
    Assert.Null(harness.Model.ApiKeySecret);
  }

  [Theory]
  [InlineData(false, HttpStatusCode.BadRequest)]
  [InlineData(true, HttpStatusCode.BadRequest)]
  [InlineData(false, HttpStatusCode.Forbidden)]
  [InlineData(true, HttpStatusCode.Forbidden)]
  [InlineData(false, HttpStatusCode.UnprocessableEntity)]
  [InlineData(true, HttpStatusCode.UnprocessableEntity)]
  [InlineData(false, HttpStatusCode.TooManyRequests)]
  [InlineData(true, HttpStatusCode.TooManyRequests)]
  public async Task ARefusedApiKeyRequestKeepsTheServersError(bool rotate, HttpStatusCode status)
  {
    using var harness = await ApiKeyConfirmationHarness.CreateAsync();
    harness.Handler.Answer = (status, new StringContent("{}"));
    var listReads = harness.Service.FetchApiKeysCount;

    await harness.IssueAsync(rotate);

    Assert.Equal($"Vouchington API request failed with HTTP {(int)status}.", harness.Model.ErrorMessage);
    Assert.Equal(listReads, harness.Service.FetchApiKeysCount);
  }

  [Theory]
  [InlineData(false, HttpRequestError.NameResolutionError)]
  [InlineData(true, HttpRequestError.ConnectionError)]
  [InlineData(false, HttpRequestError.SecureConnectionError)]
  public async Task AnApiKeyRequestThatNeverLeftKeepsItsError(bool rotate, HttpRequestError error)
  {
    using var harness = await ApiKeyConfirmationHarness.CreateAsync();
    harness.Handler.LostResponse = new HttpRequestException(error, "unreachable");

    await harness.IssueAsync(rotate);

    Assert.Equal("unreachable", harness.Model.ErrorMessage);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task AFailedConfirmationSendsNothingAndKeepsItsError(bool rotate)
  {
    using var harness = await ApiKeyConfirmationHarness.CreateAsync();
    harness.Confirmation.OnConfirm = () => throw new HttpRequestException("confirmation unreachable");
    var listReads = harness.Service.FetchApiKeysCount;

    await harness.IssueAsync(rotate);

    Assert.Equal("confirmation unreachable", harness.Model.ErrorMessage);
    Assert.Empty(harness.Handler.Proofs);
    Assert.Equal(listReads, harness.Service.FetchApiKeysCount);
  }

  [Theory]
  [InlineData(false, false)]
  [InlineData(true, false)]
  [InlineData(false, true)]
  [InlineData(true, true)]
  public async Task AFailedListReadKeepsTheUnknownResultText(bool rotate, bool brokenBody)
  {
    using var harness = await ApiKeyConfirmationHarness.CreateAsync();
    harness.Handler.LostResponse = new HttpRequestException("lost");
    harness.Service.FetchApiKeysOverride = _ => Task.FromException<ApiKeyListResponse>(
        brokenBody ? new IOException("reread lost") : new HttpRequestException("reread lost"));
    var listReads = harness.Service.FetchApiKeysCount;

    await harness.IssueAsync(rotate);

    Assert.Equal(listReads + 1, harness.Service.FetchApiKeysCount);
    Assert.Equal(ResultUnknownText, harness.Model.ErrorMessage);
  }

  [Fact]
  public async Task TheUnknownResultTextFollowsALocaleChange()
  {
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var service = new RecordingSettingsService
    {
      CreateApiKeyOverride = () => Task.FromException<ApiKeyCreationResponse>(new HttpRequestException("lost")),
    };
    using var model = new SettingsViewModel(
        service, uiLocaleController: controller, localization: new UiLocalization(controller))
    {
      ApiKeyLabel = "Reader",
      ApiKeyType = "mcp",
    };
    await model.LoadAsync(TestContext.Current.CancellationToken);
    model.SetApiKeyScopeSelected("mcp.user:read", true);
    await model.CreateApiKeyAsync(TestContext.Current.CancellationToken);

    controller.ApplySavedLocale("fr");

    Assert.StartsWith("Nous n’avons pas pu confirmer le résultat.", model.ErrorMessage, StringComparison.Ordinal);
  }

  private static void Arrange(ApiKeyIssueHandler handler, LostAnswer answer)
  {
    switch (answer)
    {
      case LostAnswer.Connection:
        handler.LostResponse = new HttpRequestException("lost");
        break;
      case LostAnswer.Timeout:
        handler.LostResponse = new TaskCanceledException("timed out", new TimeoutException());
        break;
      case LostAnswer.Cancellation:
        handler.LostResponse = new TaskCanceledException();
        break;
      case LostAnswer.BrokenBody:
        handler.Answer = (HttpStatusCode.Created, new BrokenContent());
        break;
      case LostAnswer.ServerError:
        handler.Answer = (HttpStatusCode.InternalServerError, new StringContent("{}"));
        break;
      case LostAnswer.Unavailable:
        handler.Answer = (HttpStatusCode.ServiceUnavailable, new StringContent("busy"));
        break;
      case LostAnswer.UnreadableSuccess:
        handler.Answer = (HttpStatusCode.Created, new StringContent("not json"));
        break;
      case LostAnswer.EmptySuccess:
        handler.Answer = (HttpStatusCode.Created, new StringContent(string.Empty));
        break;
    }
  }

  /// <summary>A success whose connection drops while the body is read.</summary>
  private sealed class BrokenContent : HttpContent
  {
    protected override Task<Stream> CreateContentReadStreamAsync() =>
        Task.FromException<Stream>(new IOException("connection reset"));

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
        Task.FromException(new IOException("connection reset"));

    protected override bool TryComputeLength(out long length)
    {
      length = 0;
      return false;
    }
  }
}
