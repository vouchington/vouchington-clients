using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

public sealed partial class PostComposeViewModel
{
  private sealed record ProfileSaves(long Epoch, IReadOnlyDictionary<string, JsonElement?>? Profile, bool Approval);

  private ProfileSaves? CaptureProfileSaves(CreatePostBody body)
  {
    if (!CanSaveProfile || body.ExpectedSessionEpoch is not { } epoch || body.StructuredData is not JsonElement data)
      return null;
    return new(epoch, SaveProfile ? Fields.ProfileUpdate(data) : null, SaveApproval);
  }

  private async Task<string?> SaveProfileAsync(
      ProfileSaves? saves, string postId, int generation, CancellationToken cancellationToken)
  {
    if (saves is null || experienceClient is null) return null;
    List<string> errors = [];
    if (saves.Profile is { Count: > 0 } fields && AcceptsFollowUpResult(generation))
      await AttemptAsync(() => experienceClient.UpdateExperienceProfileAsync(postId, fields, saves.Epoch, cancellationToken),
          UiMessageKey.ExtractedActionsThePostWasSavedTheFinancialEc6289ad).ConfigureAwait(true);
    if (saves.Approval && AcceptsFollowUpResult(generation))
      await AttemptAsync(() => experienceClient.SaveExperienceRecordAsync(postId, saves.Epoch, cancellationToken),
          UiMessageKey.ExtractedActionsThePostWasSavedTheCardAbfaafff).ConfigureAwait(true);
    return errors.Count == 0 ? null : string.Join(Environment.NewLine, errors);

    async Task AttemptAsync(Func<Task> save, UiMessageKey warning)
    {
      try
      {
        await save().ConfigureAwait(true);
      }
      catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or OperationCanceledException
          or JsonException or IOException or ArgumentException)
      {
        errors.Add(localization.Localize(warning));
      }
    }
  }
}
