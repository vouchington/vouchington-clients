using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Communities;

public enum ClassifierSlotChange { Claim, Release, Move }

public sealed record ClassifierSlotDecision(ClassifierSlotChange Change, CommunityClassifierSource? Source = null);

public sealed partial class CommunityDetailViewModel
{
  private int classifierSlotRevision;
  public string? PersonalEvalCommunity { get; private set; }
  public CommunityClassifierSlot? ClassifierSlot { get; private set; }
  public ClassifierSlotDecision? SlotConfirmation { get; private set; }
  public UiMessageKey? ClassifierSlotNotice { get; private set; }
  public bool IsClassifierSlotBusy { get; private set; }

  private bool CanReadClassifierSlot => !agentPromptDisposed && HasViewerDetail && IsCurrentAgentPromptSession &&
      SelectedSection == CommunityDetailSurfaceSection.AgentPrompts && !string.IsNullOrWhiteSpace(communityIdOrSlug);

  public Task LoadClassifierSlotAsync(CancellationToken token = default) =>
      !CanReadClassifierSlot || IsClassifierSlotBusy ? Task.CompletedTask : RunSlotOperationAsync(null, token);

  public void DismissClassifierSlot()
  {
    if (PersonalEvalCommunity is null && ClassifierSlot is null && ClassifierSlotNotice is null && !IsClassifierSlotBusy) return;
    classifierSlotRevision++;
    PersonalEvalCommunity = null;
    ClassifierSlot = null;
    SlotConfirmation = null;
    ClassifierSlotNotice = null;
    IsClassifierSlotBusy = false;
    OnPropertyChanged(nameof(ClassifierSlot));
  }

  private bool AllowsSlotChange(CommunityClassifierSlot snapshot, ClassifierSlotDecision decision) =>
      ReferenceEquals(snapshot, ClassifierSlot) && CanReadClassifierSlot && CanModerateCommunity &&
      !IsArchived && !IsLoading && !IsClassifierSlotBusy && decision.Change switch
      {
        ClassifierSlotChange.Claim => snapshot.CanClaim && decision.Source is null,
        ClassifierSlotChange.Release => snapshot.CanRelease && decision.Source is null,
        ClassifierSlotChange.Move => snapshot.CanMove && decision.Source is { } source &&
            !string.IsNullOrWhiteSpace(source.Slug) && snapshot.MoveSources.Contains(source),
        _ => false,
      };

  public Task RequestClassifierSlotChangeAsync(
      CommunityClassifierSlot snapshot, ClassifierSlotDecision decision, CancellationToken token = default)
  {
    ArgumentNullException.ThrowIfNull(snapshot);
    ArgumentNullException.ThrowIfNull(decision);
    if (SlotConfirmation is not null || !AllowsSlotChange(snapshot, decision)) return Task.CompletedTask;
    if (decision.Change == ClassifierSlotChange.Claim) return RunSlotOperationAsync(decision, token);
    SlotConfirmation = decision;
    OnPropertyChanged(nameof(ClassifierSlot));
    return Task.CompletedTask;
  }

  public Task ConfirmClassifierSlotChangeAsync(
      ClassifierSlotDecision decision, bool approved, CancellationToken token = default)
  {
    ArgumentNullException.ThrowIfNull(decision);
    if (!ReferenceEquals(SlotConfirmation, decision)) return Task.CompletedTask;
    SlotConfirmation = null;
    if (approved && ClassifierSlot is { } snapshot && AllowsSlotChange(snapshot, decision))
      return RunSlotOperationAsync(decision, token);
    OnPropertyChanged(nameof(ClassifierSlot));
    return Task.CompletedTask;
  }

  private async Task RunSlotOperationAsync(ClassifierSlotDecision? change, CancellationToken token)
  {
    var revision = ++classifierSlotRevision;
    var community = communityIdOrSlug;
    var context = Volatile.Read(ref communityContextRevision);
    var session = Volatile.Read(ref agentPromptSessionRevision);
    var owner = sessionStore?.Current.Identity?.Id;
    bool Current() => revision == classifierSlotRevision && IsCurrentAgentPromptContext(
        community, context, owner, CommunityDetailSurfaceSection.AgentPrompts, session);
    var previousOutcome = ClassifierSlot is null ? ClassifierSlotNotice : null;
    IsClassifierSlotBusy = true;
    PersonalEvalCommunity = null;
    ClassifierSlot = null;
    SlotConfirmation = null;
    ClassifierSlotNotice = null;
    OnPropertyChanged(nameof(ClassifierSlot));
    UiMessageKey? notice = null;
    try
    {
      if (change is not null && Current())
      {
        try
        {
          if (change.Change == ClassifierSlotChange.Release)
            await service.ReleaseClassifierSlotAsync(community, token).ConfigureAwait(true);
          else
            await service.ClaimClassifierSlotAsync(community, change.Source?.Slug, token).ConfigureAwait(true);
          notice = change.Change switch
          {
            ClassifierSlotChange.Move => UiMessageKey.ExtractedCommunitiesClassifierSlotMoved,
            ClassifierSlotChange.Release => UiMessageKey.ExtractedCommunitiesClassifierSlotReleased,
            _ => UiMessageKey.ExtractedCommunitiesClassifierSlotClaimed,
          };
        }
        catch (Exception ex) when (SlotFailure(ex))
        {
          notice = ex is VouchaApiException { ErrorCode: "CLASSIFIER_SLOT_PAUSED" }
              ? UiMessageKey.ExtractedCommunitiesClassifierSlotPausedAtLimit
              : UiMessageKey.ExtractedCommunitiesClassifierSlotFailed;
        }
      }
      // A rejected or interrupted change can race archival, membership loss, or another moderator.
      if (!Current()) return;
      var result = await service.FetchClassifierSlotAsync(community, token).ConfigureAwait(true);
      if (!Current()) return;
      if (CanModerateCommunity && !IsArchived && result.PersonalEvalsEnabled == true) PersonalEvalCommunity = community;
      if (CanModerateCommunity && !IsArchived && result.ClassifierSlot is { MoveSources: not null } slot)
      {
        ClassifierSlot = slot;
        ClassifierSlotNotice = notice;
      }
      else ClassifierSlotNotice = notice ?? previousOutcome ?? UiMessageKey.NativeDotnetGrowthUnavailable;
    }
    catch (Exception ex) when (SlotFailure(ex))
    {
      if (Current()) ClassifierSlotNotice = notice ?? previousOutcome ?? UiMessageKey.NativeDotnetGrowthUnavailable;
    }
    finally
    {
      if (Current())
      {
        IsClassifierSlotBusy = false;
        OnPropertyChanged(nameof(ClassifierSlot));
      }
    }
  }

  private static bool SlotFailure(Exception ex) =>
      ex is HttpRequestException or InvalidOperationException or OperationCanceledException or JsonException;
}
