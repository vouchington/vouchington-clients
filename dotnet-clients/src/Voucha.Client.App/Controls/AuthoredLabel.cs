using Voucha.Client.Core.Content;

namespace Voucha.Client.App.Controls;

internal sealed class AuthoredLabel : Label
{
  internal string? LanguageTag { get; private set; }

  internal void SetLanguage(string? declared, string? detected)
  {
    var language = AuthoredContentLanguage.Resolve(declared, detected);
    LanguageTag = language.Tag;
    FlowDirection = language.Direction switch
    {
      AuthoredTextDirection.RightToLeft => FlowDirection.RightToLeft,
      AuthoredTextDirection.LeftToRight => FlowDirection.LeftToRight,
      _ => FlowDirection.MatchParent,
    };
    ApplyPlatformLanguage(this, LanguageTag);
  }

  protected override void OnHandlerChanged()
  {
    base.OnHandlerChanged();
    ApplyPlatformLanguage(this, LanguageTag);
  }

  internal static void ApplyPlatformLanguage(Label label, string? tag)
  {
#if MACCATALYST
    if (label.Handler?.PlatformView is UIKit.UILabel native) native.AccessibilityLanguage = tag;
#elif WINDOWS
    if (label.Handler?.PlatformView is Microsoft.UI.Xaml.FrameworkElement native)
    {
      if (tag is null) native.ClearValue(Microsoft.UI.Xaml.FrameworkElement.LanguageProperty);
      else native.Language = tag;
    }
#endif
  }
}
