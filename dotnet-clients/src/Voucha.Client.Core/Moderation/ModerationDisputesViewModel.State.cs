using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Moderation;

public sealed partial class ModerationDisputesViewModel
{
  private const int PublicResponseMaximumLength = 2000;

  private readonly Dictionary<string, string> publicResponseDrafts =
      new(StringComparer.Ordinal);
  private readonly HashSet<string> dirtyPublicResponseIds =
      new(StringComparer.Ordinal);
  private readonly HashSet<string> ambiguousMutationIds =
      new(StringComparer.Ordinal);

  public string PublicResponseDraftFor(ModerationDispute dispute)
  {
    ArgumentNullException.ThrowIfNull(dispute);
    return publicResponseDrafts.TryGetValue(dispute.Id, out var value)
        ? value
        : PublicResponseSeed(dispute);
  }

  public void SetPublicResponseDraft(ModerationDispute dispute, string value)
  {
    ArgumentNullException.ThrowIfNull(dispute);
    if (!CanEdit(dispute)) return;
    var draft = value ?? string.Empty;
    publicResponseDrafts[dispute.Id] = draft;
    if (string.Equals(draft, PublicResponseSeed(dispute), StringComparison.Ordinal))
      dirtyPublicResponseIds.Remove(dispute.Id);
    else
      dirtyPublicResponseIds.Add(dispute.Id);
    OnPropertyChanged(nameof(Disputes));
  }

  public bool IsMutationAmbiguous(ModerationDispute dispute)
  {
    ArgumentNullException.ThrowIfNull(dispute);
    return ambiguousMutationIds.Contains(dispute.Id) || TryGetPendingRerun(dispute.Id, out _);
  }

  public bool CanEdit(ModerationDispute dispute) =>
      CanMutate(dispute) && dispute.ApprovedAt is null && dispute.SentAt is null;

  private int PublicResponseLength(ModerationDispute dispute) =>
      PublicResponseDraftFor(dispute).EnumerateRunes().Count();

  public UiText PublicResponseLengthHint(ModerationDispute dispute) =>
      UiText.Joined(Environment.NewLine, [
          UiText.Localized(UiMessageKey.NativeDotnetSettingsCharacterCount, ("count", UiText.Number(PublicResponseLength(dispute)))),
          UiText.Localized(UiMessageKey.SharedCharacterLimit, ("max", UiText.Number(PublicResponseMaximumLength))),
      ]);

  public bool CanSave(ModerationDispute dispute) =>
      CanEdit(dispute) && PublicResponseLength(dispute) <= PublicResponseMaximumLength;

  public bool CanApprove(ModerationDispute dispute) =>
      CanSave(dispute) && !string.IsNullOrWhiteSpace(PublicResponseDraftFor(dispute));

  public bool CanDeliver(ModerationDispute dispute) =>
      CanMutate(dispute) &&
      dispute.ApprovedAt is not null &&
      dispute.SentAt is null &&
      string.Equals(
          PublicResponseDraftFor(dispute),
          dispute.PublicResponse ?? string.Empty,
          StringComparison.Ordinal);

  public bool CanRerun(ModerationDispute dispute) =>
      admissionOwner is not null && CanMutate(dispute) && dispute.ApprovedAt is null &&
      dispute.SentAt is null && !TryGetPendingRerun(dispute.Id, out _);

  public bool CanResolve(ModerationDispute dispute) =>
      CanMutate(dispute) && dispute.SentAt is not null;

  private bool CanMutate(ModerationDispute dispute)
  {
    ArgumentNullException.ThrowIfNull(dispute);
    return CanAccess && !NeedsApprovalRefresh(dispute.Id) && dispute.AiDraftRequestedRunId is not null &&
        !Disputes.Any(current => current.Id == dispute.Id &&
            (current.ApprovedAt != dispute.ApprovedAt || current.SentAt != dispute.SentAt ||
             current.Status != dispute.Status)) &&
        dispute.Status == ModerationDisputeStatus.Pending &&
        !IsMutating &&
        !ambiguousMutationIds.Contains(dispute.Id);
  }

  private void Replace(
      ModerationDispute dispute,
      bool preserveUnconfirmedDirtyDraft = false)
  {
    ReleaseRerun(dispute);
    _ = Interlocked.Increment(ref mutationOutcomeRevision);
    if (State == LoadState.Loading) State = LoadState.Loaded;
    var preserveDraft =
        preserveUnconfirmedDirtyDraft && dispute.ApprovedAt is null && dispute.SentAt is null &&
        dirtyPublicResponseIds.Contains(dispute.Id) &&
        !string.Equals(
            PublicResponseDraftFor(dispute),
            dispute.PublicResponse ?? string.Empty,
            StringComparison.Ordinal);
    if (!preserveDraft)
    {
      publicResponseDrafts[dispute.Id] = PublicResponseSeed(dispute);
      dirtyPublicResponseIds.Remove(dispute.Id);
    }
    var updated = Disputes.ToList();
    var index = updated.FindIndex(item => item.Id == dispute.Id);
    if (index >= 0)
      updated[index] = dispute;
    else
      updated.Insert(0, dispute);
    Disputes = updated;
    UpdateSummary(dispute);
  }

  private static string PublicResponseSeed(ModerationDispute dispute) =>
      dispute.PublicResponse ?? (dispute.ApprovedAt is null ? dispute.AiPublicResponse : null) ?? string.Empty;
}
