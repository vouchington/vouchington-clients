using Voucha.Client.Core.Content;

namespace Voucha.Client.App.Controls;

public sealed partial class NativeHtmlContentView
{
  public static readonly BindableProperty IsRightToLeftProperty = BindableProperty.Create(
      nameof(IsRightToLeft), typeof(bool?), typeof(NativeHtmlContentView), propertyChanged: OnContentChanged);

  public static readonly BindableProperty DetectedLanguageProperty = BindableProperty.Create(
      nameof(DetectedLanguage), typeof(string), typeof(NativeHtmlContentView), propertyChanged: OnContentChanged);

  public bool? IsRightToLeft { get => (bool?)GetValue(IsRightToLeftProperty); set => SetValue(IsRightToLeftProperty, value); }

  public string? DetectedLanguage { get => (string?)GetValue(DetectedLanguageProperty); set => SetValue(DetectedLanguageProperty, value); }

  private void ApplyAuthoredLanguage(Label label)
  {
    var language = AuthoredContentLanguage.Resolve(null, DetectedLanguage);
    var direction = language.Direction is { } resolved
        ? resolved == AuthoredTextDirection.RightToLeft
        : IsRightToLeft;
    if (direction is { } rightToLeft)
      label.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    label.HandlerChanged += (_, _) => AuthoredLabel.ApplyPlatformLanguage(label, language.Tag);
    AuthoredLabel.ApplyPlatformLanguage(label, language.Tag);
  }
}
