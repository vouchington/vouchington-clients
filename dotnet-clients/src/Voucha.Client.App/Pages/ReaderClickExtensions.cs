using Microsoft.Extensions.DependencyInjection;
using Voucha.Client.Core.Analytics;

namespace Voucha.Client.App.Pages;

internal static class ReaderClickExtensions
{
  internal static void RecordReaderClick(this IServiceProvider? services, ReaderClick click, Uri destination) =>
      services?.GetService<IProductSurfaceAnalytics>()?.RecordReaderClick(click, destination);
}
