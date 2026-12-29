using System.Globalization;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.ImportExport;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.SourceCreation;

public sealed partial class SourceCreationViewModel : ObservableObject, IDisposable, IUiLocaleChangeListener
{
  private readonly ISourceCreationService service;
  private readonly ISessionStore session;
  private readonly IDisposable? localeSubscription;
  private readonly IUiLocalization localization;
  private readonly Func<TimeSpan, CancellationToken, Task> delay;
  private CancellationTokenSource? cancellation;
  private int generation;
  private bool disposed;
  private bool busy;
  private string input = string.Empty;
  private string? importId;
  private Uri? origin;
  private RssFeedImportSummary? summary;
  private ImportResult? result;
  private UiText? error;
  private string? resolvedTopic;
  private bool validated;
  private bool submitted;
  private string? accountId;

  public SourceCreationViewModel(ISourceCreationService service, ISessionStore session,
      IUiLocalization localization, Func<TimeSpan, CancellationToken, Task>? delay = null, IUiLocaleController? localeController = null)
  {
    ArgumentNullException.ThrowIfNull(session);
    this.service = service;
    this.session = session;
    accountId = session.Current.Identity?.Id;
    this.localization = localization;
    this.delay = delay ?? Task.Delay;
    session.SessionChanged += OnSessionChanged;
    localeSubscription = localeController?.SubscribeLocaleChanges(this);
  }

  public string Input { get => input; set => SetProperty(ref input, value ?? string.Empty); }
  public bool IsBusy => busy;
  public bool CanCreate => !disposed && session.Current.IsAuthenticated && !busy && !submitted;
  public bool CanRetry => !disposed && !busy && validated && importId is not null && !CanOpen && result?.IsTerminalFailure() != true;
  public string? Error => error is { } value ? localization.Resolve(value) : null;
  public string? Status => result?.IsTerminalFailure() == true
      ? localization.Resolve(UiText.Localized(UiMessageKey.NativeSwiftImportExportFailed,
          ("error", UiText.Localized(result.ErrorCode == RssFeedImportErrorCode.InvalidUrl
              ? UiMessageKey.SharedImportResultInvalidUrl : UiMessageKey.NativeDotnetCsharpActionFailed))))
      : result is { } row
      ? new ImportResultPresentation(row, localization).LocalizedDisplayStatus
      : importId is null ? null : localization.Localize(UiMessageKey.NativeSwiftImportExportPending);
  public string? EntityId => result?.EntityId;
  public string? TopicSlug => IsTopicDestination(result?.TopicSlug) ? result?.TopicSlug
      : IsTopicDestination(resolvedTopic) ? resolvedTopic : null;
  public bool CanOpen => !disposed && origin == service.ApiOrigin &&
      accountId == session.Current.Identity?.Id && summary?.IsTerminal() == true && result is { Status: not ImportResultStatus.Pending } && !result.IsTerminalFailure() &&
      !string.IsNullOrWhiteSpace(EntityId) && IsTopicDestination(TopicSlug);

  private static bool IsTopicDestination(string? value) =>
      value is { Length: > 0 } && value is not "." and not ".." &&
      !value.Any(character => char.IsWhiteSpace(character) || char.IsControl(character) ||
          char.GetUnicodeCategory(character) == UnicodeCategory.Format || "/\\?#%".Contains(character, StringComparison.Ordinal));

  public void Cancel()
  {
    generation++;
    cancellation?.Cancel();
    cancellation?.Dispose();
    cancellation = null;
    busy = false;
    Publish();
  }

  private void OnSessionChanged(object? sender, SessionChangedEventArgs args)
  {
    if (args.Snapshot.Identity?.Id == accountId) return;
    accountId = args.Snapshot.Identity?.Id;
    ResetIdentity();
  }

  private void ResetIdentity()
  {
    Cancel();
    importId = null;
    validated = false;
    submitted = false;
    summary = null;
    result = null;
    resolvedTopic = null;
    error = null;
    Publish();
  }

  public void OnUiLocaleChanged() => Publish();

  public void Dispose()
  {
    disposed = true;
    localeSubscription?.Dispose();
    session.SessionChanged -= OnSessionChanged;
    Cancel();
  }

  private void Publish()
  {
    foreach (var property in new[] { nameof(IsBusy), nameof(CanCreate), nameof(CanRetry), nameof(Error),
        nameof(Status), nameof(EntityId), nameof(TopicSlug), nameof(CanOpen) }) OnPropertyChanged(property);
  }
}
