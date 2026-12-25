using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.ExperienceSeries;

/// <summary>
/// The series controls of one post for one account. A change of either makes a new instance, so a late
/// answer only reaches the instance that asked.
/// </summary>
public sealed class ExperienceSeriesViewModel : ObservableObject, IDisposable, IUiLocaleChangeListener
{
  private const string EntityType = "experience_series";
  private const string Predicate = "follow";
  private readonly VouchaApiClient client;
  private readonly Post post;
  private readonly IUiLocalization localization;
  private readonly IDisposable? localeSubscription;
  private bool isFollowing;
  private bool isPending;
  private bool isReady;
  private UiText? error;

  public ExperienceSeriesViewModel(
      VouchaApiClient client,
      Post post,
      string? viewerId,
      IUiLocalization? localization = null,
      IUiLocaleController? localeController = null)
  {
    this.client = client ?? throw new ArgumentNullException(nameof(client));
    this.post = post ?? throw new ArgumentNullException(nameof(post));
    this.localization = localization ?? UiLocalization.English;
    CanFollow = viewerId is not null && post.CanFollowExperienceSeries == true;
    localeSubscription = localeController?.SubscribeLocaleChanges(this);
  }

  public string PostId => post.Id;

  public bool CanAddFollowUp => ExperienceFollowUp.IsOffered(post);

  public string FollowUpPath => $"/experiences/create?follow_up_to={Uri.EscapeDataString(post.Id)}";

  public bool CanFollow { get; }

  public bool IsFollowing => isFollowing;

  public bool IsFollowEnabled => isReady && !isPending;

  public string FollowLabel => localization.Localize(
      isFollowing ? UiMessageKey.NativeDotnetProfileFollowing : UiMessageKey.NativeDotnetDynamicFollow);

  public string? ErrorMessage => error is { } value ? localization.Resolve(value) : null;

  public bool HasError => error is not null;

  public IReadOnlyList<ExperienceSeriesLinkRow> Previous =>
      ExperienceSeriesLinkRow.From(post.ExperienceSeriesNeighbors?.Previous, localization);

  public IReadOnlyList<ExperienceSeriesLinkRow> Next =>
      ExperienceSeriesLinkRow.From(post.ExperienceSeriesNeighbors?.Next, localization);

  public bool HasPrevious => Previous.Count > 0;

  public bool HasNext => Next.Count > 0;

  public async Task LoadAsync(CancellationToken cancellationToken = default)
  {
    if (!CanFollow || isReady) return;
    try
    {
      var response = await client.SendAsync<EntityBookmarksResponse>(
          VouchaApiEndpoints.EntityBookmarks(EntityType, post.Id), cancellationToken).ConfigureAwait(true);
      isFollowing = response.Bookmarks.Follow == true;
    }
    catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException ||
        (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
    {
      // As on the web, an unknown state reads as not followed and can still be set.
    }
    isReady = true;
    OnPropertyChanged(string.Empty);
  }

  public async Task ToggleFollowAsync(CancellationToken cancellationToken = default)
  {
    if (!IsFollowEnabled) return;
    var follow = !isFollowing;
    isFollowing = follow;
    isPending = true;
    error = null;
    OnPropertyChanged(string.Empty);
    try
    {
      await client.SendAsync(
          follow
              ? VouchaApiEndpoints.Bookmark(EntityType, post.Id, Predicate)
              : VouchaApiEndpoints.Unbookmark(EntityType, post.Id, Predicate),
          cancellationToken).ConfigureAwait(true);
    }
    catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException or OperationCanceledException)
    {
      isFollowing = !follow;
      error = UiText.Localized(ex is VouchaApiException { IsRelationLimitReached: true }
          ? UiMessageKey.SharedRelationLimitFollow
          : UiMessageKey.NativeDotnetCsharpActionFailed);
    }
    isPending = false;
    OnPropertyChanged(string.Empty);
  }

  public void OnUiLocaleChanged() => OnPropertyChanged(string.Empty);

  public void Dispose() => localeSubscription?.Dispose();
}
