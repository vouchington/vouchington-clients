using Voucha.Client.App.Controls;

namespace Voucha.Client.App;

public static partial class MauiProgram
{
  private static void AddCustomHandlers(IMauiHandlersCollection handlers)
  {
#if MACCATALYST || WINDOWS
    handlers.AddHandler<ProviderEmbedWebView, ProviderEmbedWebViewHandler>();
#endif
#if MACCATALYST
    handlers.AddHandler<Picker, ShownRowPickerHandler>();
#endif
  }
}
