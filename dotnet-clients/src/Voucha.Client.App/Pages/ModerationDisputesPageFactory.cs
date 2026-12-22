using Voucha.Client.Core;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Navigation;

namespace Voucha.Client.App.Pages;

public sealed class ModerationDisputesPageFactory(
    IModerationDisputesService service,
    INavigationViewerProvider viewerProvider,
    IUiLocaleController localeController,
    ReportJudgementAdmissionStore admissionStore,
    AppConfig config)
{
  public ModerationDisputesPage Create() =>
      new(new ModerationDisputesViewModel(
          service,
          viewerProvider.CurrentViewer,
          localeController,
          viewerProvider,
          admissionStore,
          config.ApiBaseUrl));
}
