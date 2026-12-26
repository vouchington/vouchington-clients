using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Pagination;
using Voucha.Client.Core.ExperienceSeries;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

/// <summary>
/// The experiences a new review links to, chosen from the member's own. Named and anonymous choices
/// are kept apart, because a review links only experiences that share its anonymity.
/// </summary>
public sealed class ReviewExperiencePickerViewModel(
    IPostsService postsService,
    ISessionStore? sessionStore,
    IUiLocalization localization)
{
  private readonly Dictionary<bool, List<ReviewExperienceOption>> selections = [];
  private readonly CursorPaginationState<ReviewExperienceOption, string> pages = new(option => option.Id);
  private readonly SessionChangedSubscription subscription = new();
  private SynchronizationContext? context;
  private (string? AccountId, long Epoch)? viewer = sessionStore?.Current.MemberBinding;
  private bool isAnonymous;
  private int? linkLimit;

  public event EventHandler? Changed;

  public bool IsAvailable => sessionStore?.Current.Identity is not null;

  public bool HasLoaded => pages.HasLoadedPage;

  public bool HasMore => pages.HasMore;

  public bool IsLoading => pages.IsLoading;

  public bool LoadFailed => pages.LastError is not null;

  public bool IsEmpty => HasLoaded && !HasMore && pages.Items.Count == 0;

  private List<ReviewExperienceOption> Selected =>
      selections.TryGetValue(isAnonymous, out var selected) ? selected : selections[isAnonymous] = [];

  public IReadOnlyList<string>? SubmittedIds =>
      viewer == sessionStore?.Current.MemberBinding && Selected.Count > 0 ? Selected.Select(option => option.Id).ToArray() : null;

  public IReadOnlyList<ReviewExperienceChoiceRow> Choices =>
      viewer != sessionStore?.Current.MemberBinding ? [] : pages.Items.Select(option =>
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
    RefreshViewer();
    var choice = pages.Items.FirstOrDefault(option => option.Id == id);
    if (choice is null || Selected.Contains(choice) == isSelected) return;
    if (!isSelected) Selected.Remove(choice);
    else if (linkLimit is null || Selected.Count < linkLimit) Selected.Add(choice);
    Refresh();
  }

  public async Task LoadMoreAsync(CancellationToken cancellationToken = default)
  {
    RefreshViewer();
    if (viewer?.AccountId is not { } creator || pages.BeginNextPage() is not { } request) return;
    Refresh();
    try
    {
      // No choice is listed before the cap is read, so a selection cannot pass it.
      if (linkLimit is null)
      {
        var limit = await postsService.FetchReviewExperienceLinkLimitAsync(cancellationToken).ConfigureAwait(true);
        RefreshViewer();
        if (!pages.IsCurrent(request)) return;
        linkLimit = limit;
      }
      var page = await postsService.FetchPostsAsync(
          new FetchPostsRequest(
              Creator: creator, PostTypes: "experience", Sort: "new", After: request.Cursor, TimeRange: "all"),
          cancellationToken).ConfigureAwait(true);
      RefreshViewer();
      if (!pages.IsCurrent(request)) return;
      var candidates = page.Results
          .Select(result => result.Id is { } id && page.Posts.TryGetValue(id, out var post) ? post : null)
          .Where(post => post is not null && (post.IsAnonymous == true) == isAnonymous)
          .Select(post => new ReviewExperienceOption(post!.Id, post.Title, post.LinguaRsDetectedLanguage));
      pages.Complete(request, candidates, page.PageInfo.EndCursor, page.PageInfo.HasNextPage);
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
      pages.Cancel(request);
    }
    // HttpClient reports its own timeout as a cancellation too, which is a failure to retry.
    catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException or OperationCanceledException)
    {
      pages.Fail(request, ex.Message);
    }
    RefreshViewer();
    Refresh();
  }

  /// <summary>Another anonymity lists other experiences, so the pages start over.</summary>
  public void UseAudience(bool anonymous)
  {
    if (anonymous == isAnonymous) return;
    RefreshViewer();
    isAnonymous = anonymous;
    pages.Reset(Selected);
    Refresh();
  }

  public void Reset()
  {
    selections.Clear();
    pages.Reset();
    Refresh();
  }

  public void Refresh() => Changed?.Invoke(this, EventArgs.Empty);

  public void AttachSession()
  {
    if (sessionStore is null) return;
    context = SynchronizationContext.Current;
    subscription.TryAttach(sessionStore, OnSessionChanged);
    RefreshViewer();
  }

  public void DetachSession()
  {
    if (sessionStore is not null) subscription.TryDetach(sessionStore, OnSessionChanged);
    context = null;
  }

  private void OnSessionChanged(object? sender, SessionChangedEventArgs args)
  {
    void Update()
    {
      if (subscription.IsAttached) RefreshViewer();
    }

    if (context is { } ui && ui != SynchronizationContext.Current)
      ui.Post(_ => Update(), null);
    else
      Update();
  }

  private void RefreshViewer()
  {
    var current = sessionStore?.Current.MemberBinding;
    if (current == viewer) return;
    viewer = current;
    linkLimit = null;
    Reset();
  }

  private sealed record ReviewExperienceOption(string Id, string? Title, string? DetectedLanguage);
}

public sealed record ReviewExperienceChoiceRow(
    string Id,
    string Title,
    bool? IsRightToLeft,
    bool IsSelected,
    bool CanChange);
