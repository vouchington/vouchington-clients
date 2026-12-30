using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

public sealed partial class ModerationReportsPage
{
  private readonly StaffReviewAccess? reviewAccess;
  private readonly Button matchQueue = new() { AutomationId = "copyright-staydown-matches" };

  private void ConfigureStaffReading()
  {
    UiCopy.Bind(matchQueue, Button.TextProperty, UiMessageKey.NativeCopyrightNoticesStaydownMatches);
    matchQueue.IsVisible = reviewAccess?.Authorized == true;
    matchQueue.Clicked += (_, _) => OpenStaffReader(null);
  }

  private void OnStaffSessionChanged(object? sender, SessionChangedEventArgs args) =>
      Dispatcher.Dispatch(RefreshStaffLinks);

  private void RefreshStaffLinks()
  {
    var allowed = reviewAccess?.Authorized == true;
    if (allowed == matchQueue.IsVisible) return;
    matchQueue.IsVisible = allowed;
    RenderQueue();
  }

  private void AddModeratorNotesLink(VerticalStackLayout content, StaffModerationReport report)
  {
    if (reviewAccess?.Authorized != true || report.EntityType != "user" ||
        string.IsNullOrWhiteSpace(report.EntityId)) return;
    var notes = UiCopy.Bind(new Button { AutomationId = "report-moderator-notes" }, Button.TextProperty,
        UiMessageKey.ExtractedModerationUserModNotesCellViewModeratorNotesC7c79aa4);
    notes.Clicked += (_, _) => OpenStaffReader(report.EntityId);
    content.Add(notes);
  }

  private void OpenStaffReader(string? userId)
  {
    if (reviewAccess?.Authorized != true) return;
    _ = PageLoadGuard.RunAsync(() => Navigation.PushAsync(new StaffReviewReaderPage(reviewAccess, userId)));
  }
}
