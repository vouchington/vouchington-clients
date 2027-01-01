using Voucha.Client.App;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

internal static class NativeReportPrompt
{
  private static readonly IReadOnlyList<UiProtocolOptionDefinition> ReportReasons =
  [
    new("spam", UiMessageKey.NativeDotnetCsharpDialogsSpam),
    new("harassment", UiMessageKey.NativeDotnetCsharpDialogsHarassment),
    new("illegal_content", UiMessageKey.NativeDotnetCsharpDialogsIllegalContent),
    new("misinformation", UiMessageKey.NativeDotnetCsharpDialogsMisinformation),
    new("other", UiMessageKey.NativeDotnetCsharpDialogsOther),
  ];

  public static async Task ShowAsync(
      Page page,
      UiText reportTitle,
      ITurnstileTokenProvider turnstileTokenProvider,
      Func<string, string?, string, Task<NativeReportSubmissionResult>> submit,
      Func<bool>? isCurrent = null)
  {
    var reason = await SelectReasonAsync(page, reportTitle).ConfigureAwait(true);
    if (reason is null || isCurrent?.Invoke() == false) return;

    var note = await page.DisplayPromptAsync(
        UiCopy.Resolve(reportTitle),
        UiCopy.Localize(UiMessageKey.NativeDotnetCsharpDialogsAddContext),
        accept: UiCopy.Localize(UiMessageKey.NativeDotnetCsharpDialogsContinue),
        cancel: UiCopy.Localize(UiMessageKey.CommonCancel),
        placeholder: UiCopy.Localize(UiMessageKey.NativeDotnetCsharpDialogsOptionalNote),
        maxLength: 1000).ConfigureAwait(true);
    if (note is null) return;
    note = TrimmedText.NonEmpty(note);

    while (isCurrent?.Invoke() != false)
    {
      string token;
      try
      {
        token = await turnstileTokenProvider.GetTokenAsync("reports.create").ConfigureAwait(true);
      }
      catch (OperationCanceledException)
      {
        return;
      }
      catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or VouchaApiException)
      {
        if (isCurrent?.Invoke() == false) return;
        if (await ShouldRetryAsync(page, isCurrent is null ? UiText.ExternalContent(ex.Message)
            : UiText.Localized(UiMessageKey.ExtractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96)).ConfigureAwait(true))
        {
          continue;
        }
        return;
      }

      if (isCurrent?.Invoke() == false) return;
      var result = await SubmitAsync(() => submit(reason, note, token), isCurrent is not null).ConfigureAwait(true);
      if (result is null || isCurrent?.Invoke() == false) return;
      if (result is NativeReportSubmissionResult.Failed failure)
      {
        if (await ShouldRetryAsync(page, failure.Message, failure.RetryAt).ConfigureAwait(true)) continue;
        return;
      }

      if (result is NativeReportSubmissionResult.Unavailable unavailable)
      {
        await page.DisplayAlertAsync(
            UiCopy.Localize(UiMessageKey.NativeDotnetCsharpActionFailed),
            UiCopy.Resolve(unavailable.Message),
            UiCopy.Localize(UiMessageKey.NativeDotnetCsharpOk)).ConfigureAwait(true);
        return;
      }

      await page.DisplayAlertAsync(
          UiCopy.Localize(UiMessageKey.NativeSwiftModerationReportsReportSubmitted),
          UiCopy.Localize(UiMessageKey.NativeSwiftModerationReportsReportSubmittedMessage),
          UiCopy.Localize(UiMessageKey.NativeDotnetCsharpOk)).ConfigureAwait(true);
      return;
    }
  }

  internal static async Task<NativeReportSubmissionResult?> SubmitAsync(
      Func<Task<NativeReportSubmissionResult>> submit, bool delivery)
  {
    try { return await submit().ConfigureAwait(true); }
    catch (OperationCanceledException ex) when (ex.InnerException is not TimeoutException) { return null; }
    catch (Exception ex) when (ex is IOException or OperationCanceledException { InnerException: TimeoutException })
    {
      return NativeReportSubmissionResult.Failure(
          UiText.Localized(UiMessageKey.ExtractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233));
    }
    catch (HttpRequestException ex)
    {
      return NativeReportSubmissionResult.Failure(delivery
          ? UiText.Localized(UiMessageKey.NativeSwiftModerationReportsActionFailed)
          : UiText.ExternalContent(ex.Message));
    }
  }

  internal static string RetryMessage(UiText message, DateTimeOffset? retryAt) =>
      retryAt is { } time ? UiCopy.Resolve(message) + " " + time.ToString("G", UiCopy.CurrentLocalization.Culture) : UiCopy.Resolve(message);

  private static Task<bool> ShouldRetryAsync(Page page, UiText message, DateTimeOffset? retryAt = null) =>
      page.DisplayAlertAsync(
          UiCopy.Localize(UiMessageKey.NativeDotnetCsharpActionFailed),
          RetryMessage(message, retryAt),
          UiCopy.Localize(UiMessageKey.NativeCommonRetry),
          UiCopy.Localize(UiMessageKey.CommonCancel));

  private static async Task<string?> SelectReasonAsync(Page page, UiText reportTitle)
  {
    var reasons = ReportReasons
        .Select(definition => UiProtocolOption.From(definition, UiCopy.CurrentLocalization))
        .ToArray();
    var action = await page.DisplayActionSheetAsync(
        UiCopy.Resolve(reportTitle),
        UiCopy.Localize(UiMessageKey.CommonCancel),
        null,
        reasons.Select(reason => reason.DisplayLabel).ToArray()).ConfigureAwait(true);
    return reasons.FirstOrDefault(reason => reason.DisplayLabel == action)?.ProtocolValue;
  }
}

internal abstract class NativeReportSubmissionResult
{
  private NativeReportSubmissionResult() { }

  public static NativeReportSubmissionResult Success { get; } = new Successful();

  public static NativeReportSubmissionResult Failure(UiText message, DateTimeOffset? retryAt = null)
  {
    return new Failed(message, retryAt);
  }

  public static NativeReportSubmissionResult NotSubmitted(UiText message)
  {
    return new Unavailable(message);
  }

  private sealed class Successful : NativeReportSubmissionResult { }

  internal sealed class Failed(UiText message, DateTimeOffset? retryAt) : NativeReportSubmissionResult
  {
    public DateTimeOffset? RetryAt { get; } = retryAt;
    public UiText Message { get; } = message;
  }

  internal sealed class Unavailable(UiText message) : NativeReportSubmissionResult
  {
    public UiText Message { get; } = message;
  }
}
