using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

public sealed partial class PostComposeViewModel
{
  private string? followUpAnchorId;
  private string? followUpAccountId;
  private ExperienceFollowUp? followUp;
  private bool followUpPublished;
  private bool followUpFailed;
  private int followUpGeneration;

  public bool IsFollowUp => followUpAnchorId is not null;

  /// <summary>False until the anchor is loaded, so a follow-up never shows a form without its series link.</summary>
  public bool ShowsForm => !IsFollowUp || IsFollowUpReady;

  public bool HasFollowUpError => followUpFailed;

  public string? FollowUpError =>
      followUpFailed ? localization.Localize(UiMessageKey.NativeDotnetCsharpActionFailed) : null;

  public bool IsFollowUpBlocked => !ShowsForm;

  public bool IsFollowUpLoading => IsFollowUpBlocked && !followUpFailed;

  /// <summary>A follow-up is its own author's global post, so anonymity and community stay fixed.</summary>
  public bool CanChooseAudience => !IsFollowUp;

  private bool IsFollowUpReady => followUp is not null && followUpAccountId == sessionStore?.Current.Identity?.Id;

  public async Task BeginFollowUpAsync(string anchorId, CancellationToken cancellationToken = default)
  {
    followUpAnchorId = anchorId;
    followUp = null;
    followUpPublished = false;
    followUpFailed = false;
    followUpAccountId = sessionStore?.Current.Identity?.Id;
    var generation = ++followUpGeneration;
    ResetDraft();
    NotifyFollowUp();

    ExperienceFollowUp? loaded = null;
    try
    {
      loaded = ExperienceFollowUp.From(
          await postsService.FetchPostAsync(anchorId, cancellationToken).ConfigureAwait(true));
    }
    catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException or OperationCanceledException)
    {
      // Reported below, like a post that offers no follow-up.
    }
    if (generation != followUpGeneration) return;
    followUp = loaded;
    followUpFailed = loaded is null;
    ApplyFollowUp();
    NotifyFollowUp();
  }

  public Task RetryFollowUpAsync(CancellationToken cancellationToken = default) =>
      followUpAnchorId is { } anchorId ? BeginFollowUpAsync(anchorId, cancellationToken) : Task.CompletedTask;

  private void ApplyFollowUp()
  {
    if (!IsFollowUp) return;
    PostType = PostComposeTypes.Experience;
    if (followUp is null) return;
    ExperienceTemplateKey = followUp.TemplateKey ?? "";
    IsAnonymous = followUp.IsAnonymous;
  }

  private void NotifyFollowUp()
  {
    OnPropertyChanged(nameof(IsFollowUp));
    OnPropertyChanged(nameof(ShowsForm));
    OnPropertyChanged(nameof(HasFollowUpError));
    OnPropertyChanged(nameof(FollowUpError));
    OnPropertyChanged(nameof(IsFollowUpBlocked));
    OnPropertyChanged(nameof(IsFollowUpLoading));
    OnPropertyChanged(nameof(CanChooseAudience));
    OnPropertyChanged(nameof(CanChooseTemplate));
    OnPropertyChanged(nameof(AvailablePostTypes));
    OnPropertyChanged(nameof(PostType));
  }
}
