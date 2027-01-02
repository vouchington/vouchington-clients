using Voucha.Client.Core.Api;
using Voucha.Client.Core.Bookmarks;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Topics;

namespace Voucha.Client.Core.Fediverse;

public sealed class FediverseInstanceDetailViewModel : ObservableObject, IDisposable, IUiLocaleChangeListener
{
  private readonly VouchaApiClient client;
  private readonly IUiLocalization localization;
  private readonly IDisposable? localeSubscription;
  private FediverseInstanceResponse? response;
  private string? errorMessage;
  private int generation;
  private UiMessageKey? decision;
  public string? IntegrationLabel => decision is { } key ? localization.Localize(key) : null;
  public bool HasIntegrationLabel => decision is not null;

  public void ClearIntegrationStatus()
  {
    generation++;
    decision = null;
    OnPropertyChanged(nameof(IntegrationLabel));
    OnPropertyChanged(nameof(HasIntegrationLabel));
  }

  public FediverseInstanceDetailViewModel(
      VouchaApiClient client,
      IBookmarkService? bookmarks = null,
      IUiLocalization? localization = null,
      ITopicsService? topics = null,
      IUiLocaleController? localeController = null)
  {
    this.client = client ?? throw new ArgumentNullException(nameof(client));
    this.localization = localization ?? UiLocalization.English;
    Actions = new TopicDetailViewModel(
        topics ?? new ApiTopicsService(client),
        bookmarks ?? new ApiBookmarkService(client),
        localization,
        localeController);
    localeSubscription = localeController?.SubscribeLocaleChanges(this);
  }

  public TopicDetailViewModel Actions { get; }

  public void OnUiLocaleChanged() => OnPropertyChanged(string.Empty);

  public void Dispose()
  {
    localeSubscription?.Dispose();
    Actions.Dispose();
  }

  public string? Name => response?.Topic.Name;
  public string? Description => response?.Topic.Markdown;
  public string Software => Join(response?.Instance?.Software, response?.Instance?.SoftwareVersion);
  public string LocalizedSoftwareLabel => IsClassified ? Software : localization.Localize(UiMessageKey.NativeSwiftRouteSurfaceUnclassified);
  public bool IsClassified => Software.Length > 0;
  public string? Protocol => response?.Instance?.Protocol;
  public string ProtocolLabel => Protocol ?? localization.Localize(UiMessageKey.NativeSwiftRouteSurfaceUnknown);
  public string LocalizedTotalUsers => Number(response?.Instance?.TotalUsers);
  public string LocalizedMonthlyActiveUsers => Number(response?.Instance?.MonthlyActiveUsers);
  public bool? OpenRegistrations => response?.Instance?.OpenRegistrations;
  public FediverseTrustTier TrustTier => FediverseTrust.FromElection(response?.HostnameElection);
  public string LocalizedTrustLabel => localization.Localize(FediverseTrust.MessageKey(TrustTier));
  public string LocalizedRegistrationsLabel => localization.Localize(OpenRegistrations switch
  {
    true => UiMessageKey.NativeSwiftRouteSurfaceOpen,
    false => UiMessageKey.NativeSwiftRouteSurfaceClosed,
    null => UiMessageKey.NativeSwiftRouteSurfaceUnknown,
  });
  public string? ErrorMessage { get => errorMessage; private set => SetProperty(ref errorMessage, value); }

  public Task LoadAsync(string idOrSlug, CancellationToken cancellationToken = default) =>
      LoadAsync(idOrSlug, false, cancellationToken);

  public async Task LoadAsync(string idOrSlug, bool isAdministrator, CancellationToken cancellationToken = default)
  {
    ClearIntegrationStatus();
    var request = generation;
    ErrorMessage = null;
    try
    {
      var detail = await client.FetchFediverseInstanceAsync(idOrSlug, cancellationToken).ConfigureAwait(true);
      if (request != generation) return;
      response = detail;
      await Actions.LoadAsync(response.Topic.Id, followSource: false, cancellationToken).ConfigureAwait(true);
      if (request != generation) return;
      OnPropertyChanged(string.Empty);
      if (isAdministrator) await LoadDecisionAsync(detail.Topic.Id, request, cancellationToken).ConfigureAwait(true);
    }
    catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
    {
      if (request != generation) return;
      response = null;
      ErrorMessage = ex.Message;
      OnPropertyChanged(string.Empty);
    }
  }

  private async Task LoadDecisionAsync(string id, int request, CancellationToken token)
  {
    try
    {
      var result = await client.FetchFediverseIntegrationStatusAsync(id, token).ConfigureAwait(true);
      if (request != generation || token.IsCancellationRequested || result.TopicId != id) return;
      decision = result.IntegrationStatus switch
      {
        "allowed" => UiMessageKey.SharedModerationFederationAllowed,
        "blocked" => UiMessageKey.SharedModerationFederationBlocked,
        _ => null,
      };
      OnPropertyChanged(nameof(IntegrationLabel));
      OnPropertyChanged(nameof(HasIntegrationLabel));
    }
    catch (Exception ex) when (ex is HttpRequestException or IOException or System.Text.Json.JsonException
        || (ex is OperationCanceledException && !token.IsCancellationRequested))
    {
      // The private decision is optional. Keep the public profile available after a refusal.
    }
  }

  private static string Join(params string?[] values) =>
      string.Join(" ", values.Where(value => !string.IsNullOrWhiteSpace(value)));

  private string Number(int? value) => value is { } number
      ? localization.FormatNumber(number)
      : localization.Localize(UiMessageKey.NativeSwiftRouteSurfaceUnknown);
}
