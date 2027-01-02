using System.Diagnostics.CodeAnalysis;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;

namespace Voucha.Client.Core.Analytics;

public enum EntityPage { Topic, Post, User }

public interface IProductSurfaceAnalytics
{
  Action<string>? PrepareEntityVisit(EntityPage page);

  void RecordLandingPageVisit(string landingPageId);

  void RecordLandingPageClick(string landingPageId, LandingPageClickSignal signal);

  void RecordRssFeedView(string rssFeedId);

  void RecordRssFeedItemView(string itemId);

  void RecordFilter(ReaderFilter filter);

  Action? PrepareItemOpen(string itemId);

  Action? PrepareItemButtonClose(string itemId);

  PlaybackObservation? ObservePlayback(string targetKind, string targetId);

  void RecordReaderClick(ReaderClick click, Uri destination);
}

public sealed partial class SessionProductSurfaceAnalytics : IProductSurfaceAnalytics, IReaderImpressionAnalytics
{
  private readonly VouchaApiClient client;
  private readonly ISessionStore sessionStore;
  private readonly string? webHost;
  private readonly Func<CancellationToken, Task> coalesce;
  private readonly object gate = new();
  private Batch? pending;
  private int inFlight;

  public SessionProductSurfaceAnalytics(VouchaApiClient client, ISessionStore sessionStore, AppConfig? appConfig = null)
      : this(client, sessionStore, token => Task.Delay(TimeSpan.FromMilliseconds(50), token))
  {
    webHost = appConfig?.WebBaseUrl is { IsAbsoluteUri: true } web ? web.Host : null;
  }

  internal SessionProductSurfaceAnalytics(
      VouchaApiClient client, ISessionStore sessionStore, Func<CancellationToken, Task> coalesce)
  {
    this.client = client ?? throw new ArgumentNullException(nameof(client));
    this.sessionStore = sessionStore ?? throw new ArgumentNullException(nameof(sessionStore));
    this.coalesce = coalesce;
  }

  internal Task LastDispatch { get; private set; } = Task.CompletedTask;

  public Action<string>? PrepareEntityVisit(EntityPage page)
  {
    var owner = sessionStore.Current;
    if (!owner.IsAuthenticated || client.GlobalPrivacyControlEnabled) return null;
    var kind = page switch
    {
      EntityPage.Topic => "topic",
      EntityPage.Post => "post",
      EntityPage.User => "user",
      _ => throw new ArgumentOutOfRangeException(nameof(page)),
    };
    return id => Dispatch(new("page_view", kind, id), owner);
  }

  public void RecordLandingPageVisit(string landingPageId) =>
      Dispatch(new("page_view", "landing_page", landingPageId));

  public void RecordLandingPageClick(string landingPageId, LandingPageClickSignal signal)
  {
    ArgumentNullException.ThrowIfNull(signal);
    Dispatch(new("click", "landing_page", landingPageId, "item", signal.LandingPageItemId, signal.GroupMemberId));
  }

  public void RecordRssFeedView(string rssFeedId) => Dispatch(new("page_view", "rss_feed", rssFeedId));

  public void RecordRssFeedItemView(string itemId) => Dispatch(new("page_view", "rss_feed_item", itemId));

  public void RecordFilter(ReaderFilter filter)
  {
    ArgumentNullException.ThrowIfNull(filter);
    Dispatch(filter.Activity);
  }

  public Action? PrepareItemOpen(string itemId)
  {
    var item = new ProductEvent("open", null, null, "rss_feed_item", itemId);
    var owner = sessionStore.Current;
    return !item.IsValid || client.GlobalPrivacyControlEnabled || !owner.IsAuthenticated
        ? null
        : () => Dispatch(item, owner);
  }

  public Action? PrepareItemButtonClose(string itemId)
  {
    var item = new ProductEvent("close", null, null, "rss_feed_item", itemId, Method: "button");
    var owner = sessionStore.Current;
    return !item.IsValid || client.GlobalPrivacyControlEnabled || !owner.IsAuthenticated
        ? null
        : () => Dispatch(item, owner);
  }

  public PlaybackObservation? ObservePlayback(string targetKind, string targetId)
  {
    var item = new ProductEvent("play", null, null, targetKind, targetId);
    var owner = sessionStore.Current;
    return !item.IsValid || client.GlobalPrivacyControlEnabled || !owner.IsAuthenticated
        ? null
        : new PlaybackObservation(() => Dispatch(item, owner));
  }

  public void RecordReaderClick(ReaderClick click, Uri destination)
  {
    ArgumentNullException.ThrowIfNull(click);
    ArgumentNullException.ThrowIfNull(destination);
    if (destination is not { IsAbsoluteUri: true, Scheme: "http" or "https", Host.Length: > 0 } ||
        destination.Host.Equals(Site.Host, StringComparison.OrdinalIgnoreCase) ||
        destination.Host.Equals(webHost, StringComparison.OrdinalIgnoreCase) ||
        destination.Host.Equals(client.ApiOrigin.Host, StringComparison.OrdinalIgnoreCase)) return;
    Dispatch(click.Activity);
  }

  private static readonly Uri Site = new(AppConfig.DefaultWebBaseUrl);

  private sealed class Batch(SessionSnapshot owner)
  {
    public SessionSnapshot Owner { get; } = owner;
    public List<ProductEvent> Events { get; } = [];
  }

  private void Dispatch(ProductEvent item, SessionSnapshot? expected = null)
  {
    if (!item.IsValid || client.GlobalPrivacyControlEnabled) return;
    lock (gate)
    {
      var owner = sessionStore.Current;
      if (!owner.IsAuthenticated || (expected is not null && expected.MemberBinding != owner.MemberBinding)) return;
      if (pending is { } batch && batch.Owner.MemberBinding == owner.MemberBinding && batch.Events.Count < 100)
      {
        batch.Events.Add(item);
        return;
      }
      if (inFlight >= 4) return;
      inFlight++;
      pending = new Batch(owner);
      pending.Events.Add(item);
      LastDispatch = SendAsync(pending);
    }
  }

  [SuppressMessage(
      "Design",
      "CA1031:Do not catch general exception types",
      Justification = "A failed events batch cannot block or fail the screen. Delivery is best effort without retries.")]
  private async Task SendAsync(Batch batch)
  {
    using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    var token = cancellation.Token;
    var completed = false;
    void AccountChanged(object? sender, SessionChangedEventArgs args)
    {
      lock (gate)
      {
        if (completed || args.Snapshot.MemberBinding == batch.Owner.MemberBinding) return;
        if (pending == batch) pending = null;
        cancellation.Cancel();
      }
    }
    sessionStore.SessionChanged += AccountChanged;
    try
    {
      await coalesce(token).ConfigureAwait(false);
      lock (gate)
      {
        if (pending == batch) pending = null;
        if (token.IsCancellationRequested || sessionStore.Current.MemberBinding != batch.Owner.MemberBinding ||
            client.GlobalPrivacyControlEnabled) return;
      }
      var request = VouchaApiEndpoints.ProductEvents(batch.Events, batch.Owner.NativeSessionEpoch);
      await client.SendAsync(request, token).ConfigureAwait(false);
    }
    catch (Exception)
    {
    }
    finally
    {
      sessionStore.SessionChanged -= AccountChanged;
      lock (gate)
      {
        if (pending == batch) pending = null;
        completed = true;
        inFlight--;
      }
    }
  }
}
