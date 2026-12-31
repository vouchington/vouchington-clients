using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

public abstract partial class CommunitySectionPage
{
  private long lastModerationAccessRevision;
  private bool lastLoadedAsStaff;
  private string? lastLoadedViewerId;
  private readonly Label staffChannelLabel = new() { AutomationId = "CommunitySectionStaffChannel" };
  private readonly Label staffClientLabel = new() { AutomationId = "CommunitySectionStaffClient" };
  private readonly Label staffVerificationLabel = new() { AutomationId = "CommunitySectionStaffVerification" };

  protected override async void OnAppearing()
  {
    base.OnAppearing();
    sessionStore.SessionChanged += sessionChangedHandler;
    await LoadOnAppearingAsync().ConfigureAwait(true);
  }

  internal async Task LoadOnAppearingAsync()
  {
    Render();
    if (!string.IsNullOrWhiteSpace(Slug))
    {
      // Recorded before the load, so a change while it runs still reads as a change.
      RememberViewer();
      await LoadAsync(Slug).ConfigureAwait(true);
    }
  }

  private async Task RefreshAfterSessionChangedAsync()
  {
    Render();
    var viewerChanged = lastLoadedViewerId != ViewerId;
    var queueInvalidated = section == CommunityDetailSurfaceSection.Moderation &&
        lastModerationAccessRevision != viewModel.ModerationAccessRevision;
    if (string.IsNullOrWhiteSpace(Slug) || (!queueInvalidated && !viewerChanged && lastLoadedAsStaff == IsStaffViewer())) return;
    RememberViewer();
    await LoadAsync(Slug).ConfigureAwait(true);
  }

  private void RememberViewer()
  {
    lastLoadedViewerId = ViewerId;
    lastLoadedAsStaff = IsStaffViewer();
    lastModerationAccessRevision = viewModel.ModerationAccessRevision;
  }

  private string? ViewerId => sessionStore.Current.Identity?.Id;

  private bool IsStaffViewer() => sessionStore.Current.Identity?.Roles?.Any(role =>
      role is "administrator" or "moderator") == true;

  protected override void OnDisappearing()
  {
    if (section == CommunityDetailSurfaceSection.AgentPrompts) viewModel.DismissClassifierSlot();
    sessionStore.SessionChanged -= sessionChangedHandler;
    base.OnDisappearing();
  }

  private void RenderStaffProvenance()
  {
    var staff = viewModel.Community?.StaffProvenance;
    var isStaffViewer = IsStaffViewer();
    staffChannelLabel.Text = StaffProvenanceLabels.Channel(staff, isStaffViewer, UiCopy.CurrentLocalization);
    staffClientLabel.Text = StaffProvenanceLabels.Client(staff, isStaffViewer, true, UiCopy.CurrentLocalization);
    staffVerificationLabel.Text = StaffProvenanceLabels.Verification(staff, isStaffViewer, true, UiCopy.CurrentLocalization);
    staffChannelLabel.IsVisible = staffChannelLabel.Text is not null;
    staffClientLabel.IsVisible = staffClientLabel.Text is not null;
    staffVerificationLabel.IsVisible = staffVerificationLabel.Text is not null;
  }
}
