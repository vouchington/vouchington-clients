using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Lists;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Profiles;

public sealed record ProfileShareRow(ProfileShare Share, bool CanDelete, IUiLocalization Localization)
{
  public ReadingCard? Card { get; init; }
  public bool CanOpen => !Share.Unavailable && Share.EntityId is { } id && id != Guid.Empty &&
      Share.EntityType is "post" or "rss_feed_item";
  public bool ShowDelete => CanDelete && !Share.Unavailable;
  public bool ShowRemove => CanDelete && Share.Unavailable;
  public string Title => CanOpen ? Localization.Resolve(Card?.Title ?? UiText.UserContent(Share.Title ?? string.Empty)) : string.Empty;
  public string Note => Localization.Resolve(UiText.UserContent(Share.Note ?? string.Empty));
  public bool HasNote => !string.IsNullOrWhiteSpace(Share.Note);
}

public sealed partial class ProfileViewModel
{
  private VouchaApiClient? sharesClient;
  private ISessionStore? sharesSession;
  private SessionSnapshot? sharesActor;
  private IReadOnlyList<ProfileShareRow> shareItems = [];
  private Uri? sharedFeed;
  private ProfileShareRow? pendingShare;
  private bool readingShares;
  private bool DeletingShare => pendingShare is not null;
  public bool CanChangeShares => !DeletingShare && !readingShares;

  public bool IsSharesScope => ProfileScope.Section == NativeUserProfileSection.Shares;
  public IReadOnlyList<ProfileShareRow> ShareItems { get => shareItems; private set => SetProperty(ref shareItems, value); }
  public bool ShowSharedFeed => sharedFeed is not null;
  public Uri? SharedFeed => sharedFeed;
  public bool ShowEmptyShares => IsSharesScope && !readingShares && ShareItems.Count == 0 &&
      collectionPageInfo is { HasNextPage: false } && CollectionErrorMessage is null;

  public void ConfigureShares(VouchaApiClient client, ISessionStore store)
  {
    sharesClient = client ?? throw new ArgumentNullException(nameof(client));
    sharesSession = store ?? throw new ArgumentNullException(nameof(store));
  }

  private void ClearShares()
  {
    sharesActor = null;
    pendingShare = null;
    readingShares = false;
    OnPropertyChanged(nameof(CanChangeShares));
    ShareItems = [];
    SetSharedFeed(null);
    OnPropertyChanged(nameof(ShowEmptyShares));
  }

  private void SetSharedFeed(Uri? feed)
  {
    if (SetProperty(ref sharedFeed, feed, nameof(SharedFeed))) OnPropertyChanged(nameof(ShowSharedFeed));
  }

  public bool IsCurrentShare(ProfileShareRow row) =>
      IsSharesScope && sharesActor is not null && sharesActor.MemberBinding == sharesSession?.Current.MemberBinding &&
      ShareItems.Any(item => ReferenceEquals(item, row));

  private async Task LoadSharesAsync(string userId, string? after, CancellationToken token)
  {
    if (sharesClient is null || sharesSession is null || DeletingShare || !CanOpenCollection(ProfileScope.Collection)) return;
    var actor = sharesSession.Current;
    if (actor.Identity?.Id != currentViewerUserId || (after is not null && sharesActor?.MemberBinding != actor.MemberBinding)) return;
    var version = Interlocked.Increment(ref collectionLoadVersion);
    var scope = ProfileScope;
    if (after is null) ClearCollectionRows();
    sharesActor = actor;
    readingShares = true;
    OnPropertyChanged(nameof(CanChangeShares));
    CollectionErrorMessage = null;
    OnPropertyChanged(nameof(ShowEmptyShares));
    try
    {
      var request = VouchaApiEndpoints.UserShares(userId, after) with
      {
        ExpectedSessionEpoch = actor.IsAuthenticated ? actor.NativeSessionEpoch : null,
      };
      var page = await sharesClient.SendAsync<ProfileSharesResponse>(request, token).ConfigureAwait(true);
      if (!IsCurrent(version, scope) || actor.MemberBinding != sharesSession.Current.MemberBinding) return;
      if (page.Results is null || page.PageInfo is null ||
          (page.PageInfo.HasNextPage && (string.IsNullOrWhiteSpace(page.PageInfo.EndCursor) || page.PageInfo.EndCursor == after)))
        throw new JsonException();
      var owner = actor.Identity?.Id == userId;
      var rows = page.Results.Where(item => owner || !item.Unavailable)
          .Where(item => item.Unavailable || item.EntityId is not { } id || page.Bookmarks?.GetValueOrDefault($"{id:D}")?.Hide != true)
          .Select(item => new ProfileShareRow(item, owner, localization)
          {
            Card = item.Unavailable || item.EntityId is not { } id ? null :
                ReadingCard.From(page, item.EntityType, $"{id:D}", item.Title, currentViewerUserId, currentViewerIsStaff),
          });
      ShareItems = MergeLatest(ShareItems, rows, after is not null, row => $"{row.Share.Id:D}");
      collectionPageInfo = page.PageInfo;
      SetSharedFeed(page.SharesVisibility == "everyone"
          ? new Uri(config.WebBaseUrl ?? new Uri(AppConfig.DefaultWebBaseUrl), $"/rss/users/{Uri.EscapeDataString(userId)}/shared")
          : null);
    }
    catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    catch (Exception error) when (error is HttpRequestException or JsonException or UnauthorizedAccessException or OperationCanceledException)
    {
      if (IsCurrent(version, scope) && actor.MemberBinding == sharesSession.Current.MemberBinding) ShareFailure(error);
    }
    finally
    {
      if (IsCurrent(version, scope))
      {
        readingShares = false;
        OnPropertyChanged(nameof(CanChangeShares));
        OnPropertyChanged(nameof(ShowEmptyShares));
        OnPropertyChanged(nameof(CanLoadMore));
      }
    }
  }

  public async Task DeleteShareAsync(ProfileShareRow row, CancellationToken cancellationToken = default)
  {
    ArgumentNullException.ThrowIfNull(row);
    if (sharesClient is null || !row.CanDelete || !IsCurrentShare(row) || !CanChangeShares ||
        sharesActor?.Identity?.Id != User?.Id || row.Share.Id == Guid.Empty) return;
    pendingShare = row;
    OnPropertyChanged(nameof(CanChangeShares));
    CollectionErrorMessage = null;
    OnPropertyChanged(nameof(CanLoadMore));
    try
    {
      var request = VouchaApiEndpoints.DeleteShare(row.Share.Id) with { ExpectedSessionEpoch = sharesActor!.NativeSessionEpoch };
      try
      {
        await sharesClient.SendAsync(request, cancellationToken).ConfigureAwait(true);
      }
      catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.NotFound)
      {
        // Another device already withdrew this distribution.
      }
      if (IsCurrentShare(row)) ShareItems = ShareItems.Where(item => item.Share.Id != row.Share.Id).ToArray();
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    catch (Exception error) when (error is HttpRequestException or UnauthorizedAccessException or OperationCanceledException)
    {
      if (IsCurrentShare(row)) ShareFailure(error);
    }
    finally
    {
      if (ReferenceEquals(row, pendingShare)) pendingShare = null;
      OnPropertyChanged(nameof(CanChangeShares));
      OnPropertyChanged(nameof(ShowEmptyShares));
      OnPropertyChanged(nameof(CanLoadMore));
    }
  }

  private void ShareFailure(Exception error)
  {
    if (error is UnauthorizedAccessException or HttpRequestException
      { StatusCode: HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound }) ClearCollectionRows();
    CollectionErrorMessage = localization.Localize(UiMessageKey.NativeDotnetCsharpActionFailed);
  }
}
