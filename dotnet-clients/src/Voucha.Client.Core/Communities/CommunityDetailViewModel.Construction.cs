using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  private readonly TimeProvider clock;

  public CommunityDetailViewModel(
      ICommunitiesService service,
      ISessionStore? sessionStore = null,
      IUiLocalization? localization = null,
      IUiLocaleController? localeController = null,
      IUiThreadDispatcher? uiDispatcher = null,
      TimeProvider? timeProvider = null)
  {
    this.service = service ?? throw new ArgumentNullException(nameof(service));
    this.sessionStore = sessionStore;
    clock = timeProvider ?? TimeProvider.System;

    this.localization = localization ?? UiLocalization.English;
    localeSubscription = localeController?.SubscribeLocaleChanges(this);
    if (sessionStore is not null) agentPromptSessionObserver = new(this, sessionStore, uiDispatcher);
  }
}
