using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

public sealed class CommunityClassifierSlotView : VerticalStackLayout
{
  private readonly CommunityDetailViewModel model;

  private readonly Func<string, Task>? openEvals;

  public CommunityClassifierSlotView(CommunityDetailViewModel model, Func<string, Task>? openEvals = null)
  {
    ArgumentNullException.ThrowIfNull(model);
    this.model = model;
    this.openEvals = openEvals;
    Spacing = 6;
    model.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(model.ClassifierSlot)) Render();
    };
    Render();
  }

  private void Render()
  {
    Children.Clear();
    var slot = model.ClassifierSlot;
    if (slot is not null || model.ClassifierSlotNotice is not null)
      Copy(UiMessageKey.ExtractedCommunitiesClassifierSlotTitle);
    var open = Action("open", UiText.Localized(slot is null && model.ClassifierSlotNotice is null
        ? UiMessageKey.ExtractedCommunitiesClassifierSlotTitle : UiMessageKey.NativeDotnetCommonRefresh),
        () => model.LoadClassifierSlotAsync());
    open.IsEnabled = !model.IsClassifierSlotBusy;
    if (model.ClassifierSlotNotice is { } notice)
    {
      if (notice != UiMessageKey.NativeDotnetGrowthUnavailable) Copy(notice);
      if (slot is null && model.PersonalEvalCommunity is null)
      {
        var status = UiText.Joined(" · ", [
            UiText.Localized(UiMessageKey.NativeDotnetResidualStatus),
            UiText.Localized(UiMessageKey.NativeDotnetGrowthUnavailable),
        ]);
        Children.Add(new Label { Text = UiCopy.Resolve(status) });
      }
    }
    if (openEvals is not null && model.PersonalEvalCommunity is { } community)
      Action("evals", UiText.Localized(UiMessageKey.ExtractedCommunitiesPersonalEvalsTitle),
          () => model.PersonalEvalCommunity == community ? openEvals(community) : Task.CompletedTask);
    if (slot is null) return;

    Copy(slot.Active ? UiMessageKey.ExtractedCommunitiesClassifierSlotActive :
        !slot.Owned ? UiMessageKey.ExtractedCommunitiesClassifierSlotPaused :
        slot.BlockedReason == "limit_reached" ? UiMessageKey.ExtractedCommunitiesClassifierSlotPausedAtLimit :
        UiMessageKey.ExtractedCommunitiesClassifierSlotPausedOwned);
    Children.Add(new Label
    {
      AutomationId = "classifier-slot-usage",
      Text = UiCopy.Resolve(UiText.Localized(UiMessageKey.ExtractedCommunitiesClassifierSlotUsage,
          ("used", UiText.Number(slot.Used)), ("limit", UiText.Number(slot.Limit)))),
    });
    if (slot.BlockedReason == "membership_required") Copy(UiMessageKey.ExtractedCommunitiesClassifierSlotMembership);
    if (!slot.Owned && slot.BlockedReason == "limit_reached") Copy(UiMessageKey.ExtractedCommunitiesClassifierSlotLimit);
    if (!slot.Owned && slot.BlockedReason == "already_active") Copy(UiMessageKey.ExtractedCommunitiesClassifierSlotCovered);

    if (model.SlotConfirmation is { } pending)
    {
      if (pending.Source is { } source) Source(source);
      if (pending.Source is not null) Copy(UiMessageKey.ExtractedCommunitiesClassifierSlotMoveWarning);
      else if (slot.Active) Copy(UiMessageKey.ExtractedCommunitiesClassifierSlotReleaseWarning);
      Children.Add(new Label { Text = pending.Source is { } move ? UiCopy.Resolve(MoveLabel(move)) :
          UiCopy.Localize(UiMessageKey.ExtractedCommunitiesClassifierSlotRelease) });
      Action("confirm", UiText.Localized(UiMessageKey.ExtractedVotesSemanticVoteConfirm),
          () => model.ConfirmClassifierSlotChangeAsync(pending, true));
      Action("cancel", UiText.Localized(UiMessageKey.CommonCancel),
          () => model.ConfirmClassifierSlotChangeAsync(pending, false));
      return;
    }

    if (slot.CanClaim)
      Action("claim", UiText.Localized(UiMessageKey.ExtractedCommunitiesClassifierSlotClaim),
          () => model.RequestClassifierSlotChangeAsync(slot, new(ClassifierSlotChange.Claim)));
    if (slot.CanRelease)
    {
      if (slot.Active) Copy(UiMessageKey.ExtractedCommunitiesClassifierSlotReleaseWarning);
      Action("release", UiText.Localized(UiMessageKey.ExtractedCommunitiesClassifierSlotRelease),
          () => model.RequestClassifierSlotChangeAsync(slot, new(ClassifierSlotChange.Release)));
    }
    if (!slot.CanMove) return;
    Copy(UiMessageKey.ExtractedCommunitiesClassifierSlotMoveWarning);
    foreach (var source in slot.MoveSources)
    {
      Source(source);
      Action("move", MoveLabel(source),
          () => model.RequestClassifierSlotChangeAsync(slot, new(ClassifierSlotChange.Move, source)));
    }
  }

  private static UiText MoveLabel(CommunityClassifierSource source) =>
      UiText.Localized(UiMessageKey.ExtractedCommunitiesClassifierSlotMoveLabel, ("slug", UiText.Verbatim(source.Slug)));

  private void Source(CommunityClassifierSource source) =>
      Children.Add(new Label { Text = UiCopy.Resolve(UiText.Verbatim(source.Name)) });

  private void Copy(UiMessageKey key) => Children.Add(new Label { Text = UiCopy.Localize(key) });

  private Button Action(string id, UiText title, Func<Task> action)
  {
    var button = new Button { AutomationId = $"classifier-slot-{id}", Text = UiCopy.Resolve(title) };
    button.Clicked += async (_, _) => await action().ConfigureAwait(true);
    Children.Add(button);
    return button;
  }
}
