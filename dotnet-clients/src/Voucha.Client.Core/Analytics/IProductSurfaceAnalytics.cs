using Voucha.Client.Core.Api;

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
