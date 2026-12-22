using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

public sealed class CommunityRuleActionView : VerticalStackLayout
{
  private static readonly BindableProperty LocaleVersionProperty = BindableProperty.Create(
      nameof(LocaleVersion), typeof(int), typeof(CommunityRuleActionView), 0,
      propertyChanged: static (view, _, _) => ((CommunityRuleActionView)view).RefreshLocalization());
  private readonly Picker actionPicker = new();
  private readonly Label description = new();
  private string[] options = [];
  private int LocaleVersion { get => (int)GetValue(LocaleVersionProperty); set => SetValue(LocaleVersionProperty, value); }

  public CommunityRuleActionView(string automationId)
  {
    AutomationId = automationId;
    actionPicker.AutomationId = automationId + "-picker";
    description.AutomationId = automationId + "-description";
    Spacing = 3;
    Children.Add(UiCopy.Bind(new Label { FontAttributes = FontAttributes.Bold }, Label.TextProperty, UiMessageKey.ExtractedCommunitiesCommunityAutomodActionFormAutomodAction83211784));
    Children.Add(actionPicker);
    Children.Add(description);
    actionPicker.SelectedIndexChanged += (_, _) => RefreshDescription();
    Show(null);
    if (Application.Current?.Resources.TryGetValue("UiLocaleVersion", out var resource) == true &&
        resource is UiLocaleVersion version)
      SetBinding(LocaleVersionProperty, new Binding(nameof(UiLocaleVersion.Version), source: version));
  }

  /// <summary>The picked action, or null when nothing this app can send is picked.</summary>
  public string? SelectedAction =>
      actionPicker.SelectedIndex >= 0 && actionPicker.SelectedIndex < options.Length &&
      CommunityRuleActions.IsSelectable(options[actionPicker.SelectedIndex])
          ? options[actionPicker.SelectedIndex]
          : null;

  /// <summary>Selects a rule's action, listing an unknown one under its raw value. Null hides the view.</summary>
  public void Show(string? action)
  {
    options = action is null || CommunityRuleActions.IsSelectable(action)
        ? [.. CommunityRuleActions.Selectable]
        : [.. CommunityRuleActions.Selectable, action];
    Fill(Array.IndexOf(options, action));
    IsVisible = action is not null;
  }

  private void Fill(int selectedIndex)
  {
    actionPicker.ItemsSource = options.Select(Title).ToArray();
    actionPicker.SelectedIndex = selectedIndex;
    RefreshDescription();
  }

  private static string Title(string action) =>
      CommunityRuleActions.Label(action) is { } label ? UiCopy.Resolve(label) : action;

  private void RefreshDescription() =>
      description.Text = CommunityRuleActions.DescriptionKey(SelectedAction) is { } key ? UiCopy.Localize(key) : null;

  private void RefreshLocalization() => Fill(actionPicker.SelectedIndex);
}
