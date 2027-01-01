using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.NewsFeeds;

public sealed partial class NewsFeedsViewModel
{
  private sealed class ReadingSession(ISessionStore session)
  {
    public SessionSnapshot Viewer { get; } = session.Current;
    public long Generation { get; set; }
    public HashSet<string> Pending { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Failed { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Unread { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, CompactRead> Compact { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, bool> Receipts { get; } = new(StringComparer.Ordinal);
    public bool IsCurrent => Viewer.MemberBinding == session.Current.MemberBinding &&
        session.Current.Identity is { SuspendedAt: null };
  }

  private ReadingSession? inlineSession;
  private int batchLimit = 25;

  public bool CanReadInline => feedKind == NewsFeedKind.News && !SelectedScope.IsSourcesScope();
  public string InlineLabel => localization.Localize(UiMessageKey.SharedNewsReadingViewInline);
  public bool InlineReading { get; set; }

  public void BeginReading(ISessionStore session)
  {
    ArgumentNullException.ThrowIfNull(session);
    if (inlineSession is not null && inlineSession.Viewer.MemberBinding == session.Current.MemberBinding &&
        inlineSession.Viewer.Identity?.SuspendedAt == session.Current.Identity?.SuspendedAt) return;
    if (inlineSession is not null)
      foreach (var pending in inlineSession.Compact.Values) pending.Restore();
    togglingReadIds.Clear();
    sourceOpens.Clear();
    inlineSession = new(session);
    foreach (var row in Items)
    {
      row.ReadStatus.SetSaveFailed(false);
      if (row.StoryArticles is { } group)
        foreach (var peer in group.Items) peer.ReadStatus.SetSaveFailed(false);
    }
    OnPropertyChanged(nameof(PendingReadIds));
  }

  public void ReopenReader(ISessionStore session)
  {
    BeginReading(session);
    inlineSession!.Generation++;
    inlineSession.Receipts.Clear();
    inlineSession.Unread.Clear();
  }

  public bool QueueInlineRead(NewsFeedItem item)
  {
    ArgumentNullException.ThrowIfNull(item);
    if (!CanReadInline || !InlineReading || IsLoading || newsFeedService is not IInlineReadService ||
        inlineSession is not { IsCurrent: true } reading || !CanChangeRead(reading.Viewer) ||
        !item.IsArticle || item.IsRead || item.IsHidden || !item.HasReadingContent ||
        reading.Unread.Contains(item.Id) || togglingReadIds.Contains(item.Id) ||
        !Items.Any(row => (row.FeedRowId == item.FeedRowId && ReferenceEquals(row.ReadStatus, item.ReadStatus)) ||
            row.StoryArticles is { IsExpanded: true } group &&
            group.Items.Any(peer => ReferenceEquals(item, peer)))) return false;
    if (!reading.Pending.Add(item.Id)) return false;
    togglingReadIds.Add(item.Id);
    OnPropertyChanged(nameof(PendingReadIds));
    return true;
  }

  // Take this window's work immediately, even if a previous window is still on the wire.
  public Task FlushInlineReadsAsync()
  {
    if (inlineSession is not { Pending.Count: > 0 } reading || newsFeedService is not IInlineReadService service)
      return Task.CompletedTask;
    var ids = reading.Pending.ToArray();
    reading.Pending.Clear();
    return SendInlineReadsAsync(service, reading, ids);
  }

  private async Task SendInlineReadsAsync(IInlineReadService service, ReadingSession reading, string[] ids)
  {
    var start = 0;
    try
    {
      while (start < ids.Length && reading.IsCurrent)
      {
        var chunk = ids[start..Math.Min(start + batchLimit, ids.Length)];
        try
        {
          var receipt = await service.MarkReadAsync(chunk, reading.Viewer).ConfigureAwait(true);
          if (reading.IsCurrent && reading == inlineSession)
          {
            foreach (var id in chunk)
            {
              if (!receipt.Contains(id, StringComparer.Ordinal))
              {
                reading.Failed.Add(id);
                continue;
              }
              reading.Failed.Remove(id);
              reading.Receipts[id] = true;
            }
            ApplyInlineReceipts();
          }
          start += chunk.Length;
        }
        catch (VouchaApiException ex) when (ex.StatusCode == HttpStatusCode.UnprocessableEntity &&
            ex.BookmarkBatchLimit is > 0 and var smaller && smaller < chunk.Length)
        {
          batchLimit = Math.Min(batchLimit, smaller);
        }
      }
    }
    catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException
        or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
    {
      if (reading.IsCurrent && reading == inlineSession)
      {
        reading.Failed.UnionWith(ids[start..]);
        ApplyInlineReceipts();
      }
    }
    finally
    {
      if (reading == inlineSession)
      {
        togglingReadIds.ExceptWith(ids);
        OnPropertyChanged(nameof(PendingReadIds));
      }
    }
  }

  private void ApplyInlineReceipts()
  {
    if (inlineSession is not { IsCurrent: true } reading || !CanChangeRead(reading.Viewer)) return;
    foreach (var row in Items)
    {
      Confirm(row);
      if (row.StoryArticles is { } group)
        foreach (var peer in group.Items) Confirm(peer);
    }

    void Confirm(NewsFeedItem row)
    {
      if (reading.Compact.TryGetValue(row.Id, out var pending))
      {
        pending.Show(row.ReadStatus);
        return;
      }
      if (reading.Receipts.TryGetValue(row.Id, out var value)) row.ReadStatus.Confirm(value);
      if (row.IsRead) reading.Failed.Remove(row.Id);
      row.ReadStatus.SetSaveFailed(reading.Failed.Contains(row.Id));
    }
  }
}
