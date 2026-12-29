using Microsoft.Extensions.DependencyInjection;
using Voucha.Client.Core.Analytics;

namespace Voucha.Client.App.Pages;

internal static class ReaderClickExtensions
{
  internal static void RecordFilter(this IServiceProvider? services, ReaderFilter filter) =>
      services?.GetService<IProductSurfaceAnalytics>()?.RecordFilter(filter);

  internal static Func<PlaybackObservation?> ObservePlay(this IServiceProvider? services, string kind, string id) =>
      () => services?.GetService<IProductSurfaceAnalytics>()?.ObservePlayback(kind, id);

  internal static void RecordReaderClick(this IServiceProvider? services, ReaderClick click, Uri destination) =>
      services?.GetService<IProductSurfaceAnalytics>()?.RecordReaderClick(click, destination);
}
