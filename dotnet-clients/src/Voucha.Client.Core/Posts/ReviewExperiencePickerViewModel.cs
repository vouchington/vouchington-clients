using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.ExperienceSeries;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

/// <summary>
/// The experiences a new review links to, chosen from the member's own. Named and anonymous choices
/// are kept apart, because a review links only experiences that share its anonymity.
/// </summary>
public sealed class ReviewExperiencePickerViewModel(
    IPostsService postsService,
    Func<string?> viewerId,
    IUiLocalization localization)
{
  private readonly Dictionary<bool, List<ReviewExperienceOption>> selections = [];
  private readonly List<ReviewExperienceOption> candidates = [];
  private bool isAnonymous;
  private string? cursor;
  private string? loadedViewerId;
  private int? linkLimit;
  private bool hasLinkLimit;
  private int generation;

  public event EventHandler? Changed;

  public bool IsAvailable => viewerId() is not null;

  public bool HasLoaded { get; private set; }

  public bool HasMore { get; private set; } = true;

  public bool IsLoading { get; private set; }

  public bool LoadFailed { get; private set; }

  public bool IsEmpty => HasLoaded && !HasMore && Choices.Count == 0;

  private List<ReviewExperienceOption> Selected =>
      selections.TryGetValue(isAnonymous, out var selected) ? selected : selections[isAnonymous] = [];

  public IReadOnlyList<string>? SubmittedIds =>
      loadedViewerId == viewerId() && Selected.Count > 0 ? Selected.Select(option => option.Id).ToArray() : null;

  /// <summary>Chosen experiences first, so a choice stays listed while more pages arrive.</summary>
  public IReadOnlyList<ReviewExperienceChoiceRow> Choices =>
      Selected.Concat(candidates).DistinctBy(option => option.Id).Select(option =>
      {
        var chosen = Selected.Any(selected => selected.Id == option.Id);
        return new ReviewExperienceChoiceRow(
            option.Id,
            localization.Resolve(ReviewLinkedExperienceRow.TitleText(option.Title)),
            ExperienceSeriesLinkRow.Direction(null, option.DetectedLanguage),
            chosen,
            chosen || linkLimit is null || Selected.Count < linkLimit);
      }).ToArray();

  public void SetSelected(string id, bool isSelected)
  {
    var choice = Choices.FirstOrDefault(row => row.Id == id);
    if (choice is null || choice.IsSelected == isSelected) return;
    if (!isSelected) Selected.RemoveAll(option => option.Id == id);
    else if (choice.CanChange) Selected.Add(Selected.Concat(candidates).First(option => option.Id == id));
    Refresh();
  }

  public async Task LoadMoreAsync(CancellationToken cancellationToken = default)
  {
    var viewer = viewerId();
    if (viewer is null) return;
    if (viewer != loadedViewerId)
    {
      Reset();
      loadedViewerId = viewer;
    }
    if (IsLoading || !HasMore) return;
    var requested = generation;
    var anonymous = isAnonymous;
    IsLoading = true;
    LoadFailed = false;
    Refresh();
    try
    {
      await LoadLinkLimitAsync(cancellationToken).ConfigureAwait(true);
      var page = await postsService.FetchPostsAsync(
          new FetchPostsRequest(
              Creator: viewer, PostTypes: "experience", Sort: "new", After: cursor, TimeRange: "all"),
          cancellationToken).ConfigureAwait(true);
      if (requested != generation) return;
      candidates.AddRange(page.Results
          .Select(result => result.Id is { } id && page.Posts.TryGetValue(id, out var post) ? post : null)
          .Where(post => post is not null && (post.IsAnonymous == true) == anonymous)
          .Select(post => new ReviewExperienceOption(post!.Id, post.Title, post.LinguaRsDetectedLanguage)));
      cursor = page.PageInfo.EndCursor;
      HasMore = page.PageInfo.HasNextPage;
      HasLoaded = true;
    }
    catch (OperationCanceledException)
    {
      // Leaving the form is not a failed load.
    }
    catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException)
    {
      if (requested != generation) return;
      LoadFailed = true;
    }
    if (requested != generation) return;
    IsLoading = false;
    Refresh();
  }

  /// <summary>Another anonymity lists other experiences, so the pages start over.</summary>
  public void UseAudience(bool anonymous)
  {
    if (anonymous == isAnonymous) return;
    isAnonymous = anonymous;
    ClearPages();
    Refresh();
  }

  public void Reset()
  {
    selections.Clear();
    ClearPages();
    Refresh();
  }

  public void Refresh() => Changed?.Invoke(this, EventArgs.Empty);

  private void ClearPages()
  {
    generation++;
    candidates.Clear();
    cursor = null;
    HasLoaded = false;
    HasMore = true;
    IsLoading = false;
    LoadFailed = false;
  }

  private async Task LoadLinkLimitAsync(CancellationToken cancellationToken)
  {
    if (hasLinkLimit) return;
    try
    {
      linkLimit = await postsService.FetchReviewExperienceLinkLimitAsync(cancellationToken).ConfigureAwait(true);
      hasLinkLimit = true;
    }
    catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException)
    {
      // Uncapped until a later page reads it; the server refuses an over-cap review.
    }
  }

  private sealed record ReviewExperienceOption(string Id, string? Title, string? DetectedLanguage);
}

public sealed record ReviewExperienceChoiceRow(
    string Id,
    string Title,
    bool? IsRightToLeft,
    bool IsSelected,
    bool CanChange);
