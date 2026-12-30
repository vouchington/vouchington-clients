using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Navigation;

namespace Voucha.Client.Core.Moderation;

public sealed partial class ModerationAppealsViewModel
{
  public ModerationAppealsViewModel(
      IModerationAppealsService service,
      NavigationViewer viewer,
      IUiLocaleController? localeController = null,
      INavigationViewerProvider? viewerProvider = null,
      AppealAIRerunAdmissionStore? admissionStore = null,
      Uri? apiBaseUrl = null,
      IUiThreadDispatcher? uiDispatcher = null,
      IModerationService? classifierService = null)
      : this(
          service,
          viewer,
          20,
          token => Task.Delay(TimeSpan.FromSeconds(3), token),
          localeController,
          viewerProvider,
          admissionStore,
          apiBaseUrl,
          uiDispatcher)
  {
    if (classifierService is null || !CanAccess) return;
    var owner = Volatile.Read(ref accountRevision);
    Classifiers = new ModerationViewModel(classifierService, localization, localeController)
    {
      CanReadClassifiers = () => CanAccess && owner == Volatile.Read(ref accountRevision) &&
          Volatile.Read(ref admissionObserverDisposed) == 0,
    };
    Classifiers.SetContext(new("/appeals", UiMessageKey.EvalsClassifier, ModerationRouteKind.Classifiers));
  }

  public ModerationViewModel? Classifiers { get; }

  internal ModerationAppealsViewModel(
      IModerationAppealsService service,
      NavigationViewer viewer,
      int rerunPollAttempts,
      Func<CancellationToken, Task> rerunPollDelay,
      IUiLocaleController? localeController = null,
      INavigationViewerProvider? viewerProvider = null,
      AppealAIRerunAdmissionStore? admissionStore = null,
      Uri? apiBaseUrl = null,
      IUiThreadDispatcher? uiDispatcher = null)
  {
    this.service = service ?? throw new ArgumentNullException(nameof(service));
    ArgumentNullException.ThrowIfNull(viewer);
    localization = localeController is null ? UiLocalization.English : new UiLocalization(localeController);
    this.viewer = viewer;
    this.viewerProvider = viewerProvider;
    this.uiDispatcher = uiDispatcher;
    if (viewerProvider is not null) viewerProvider.ViewerChanged += OnViewerChanged;
    this.admissionStore = admissionStore ?? new AppealAIRerunAdmissionStore();
    admissionOwner = admissionStore is null && apiBaseUrl is null
        ? new AppealAIRerunAdmissionStore.OwnerKey(Guid.NewGuid().ToString(), "", "", 0, "")
        : AppealAIRerunAdmissionStore.ForOwner(viewer.IdentityId, apiBaseUrl);
    this.admissionStore.Changed += OnAdmissionChanged;
    IsSignedIn = viewer.IsAuthenticated;
    IsAdministrator = viewer.Roles.Contains("administrator", StringComparer.Ordinal);
    IsModerator = viewer.Roles.Contains("moderator", StringComparer.Ordinal);
    this.rerunPollAttempts = rerunPollAttempts;
    this.rerunPollDelay = rerunPollDelay;
    localeSubscription = localeController?.SubscribeLocaleChanges(this);
  }
}
