using Voucha.Client.Core.ExperienceSeries;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Controls;

/// <summary>A headed list of series members. The server sends no authors, so none are named.</summary>
public sealed class ExperienceSeriesLinksView : VerticalStackLayout
{
  public static readonly BindableProperty HeadingKeyProperty = BindableProperty.Create(
      nameof(HeadingKey), typeof(string), typeof(ExperienceSeriesLinksView),
      // Post cards show the latest entries; the post page names its own headings.
      UiMessageKey.SharedExperienceSeriesLatest.Value,
      propertyChanged: (view, _, _) => ((ExperienceSeriesLinksView)view).Refresh());

  public static readonly BindableProperty RowsProperty = BindableProperty.Create(
      nameof(Rows), typeof(IReadOnlyList<ExperienceSeriesLinkRow>), typeof(ExperienceSeriesLinksView),
      propertyChanged: (view, _, _) => ((ExperienceSeriesLinksView)view).Refresh());

  public ExperienceSeriesLinksView()
  {
    IsVisible = false;
    Spacing = 4;
  }

  public string HeadingKey
  {
    get => (string)GetValue(HeadingKeyProperty);
    set => SetValue(HeadingKeyProperty, value);
  }

  public IReadOnlyList<ExperienceSeriesLinkRow>? Rows
  {
    get => (IReadOnlyList<ExperienceSeriesLinkRow>?)GetValue(RowsProperty);
    set => SetValue(RowsProperty, value);
  }

  private void Refresh()
  {
    Children.Clear();
    IsVisible = Rows is { Count: > 0 };
    if (Rows is not { Count: > 0 } rows) return;
    var heading = new Label { FontAttributes = FontAttributes.Bold };
    heading.SetDynamicResource(Label.TextProperty, HeadingKey);
    SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level2);
    Children.Add(heading);
    foreach (var row in rows) Children.Add(Entry(row));
  }

  internal static View Entry(ExperienceSeriesLinkRow row)
  {
    var direction = row.IsRightToLeft switch
    {
      true => FlowDirection.RightToLeft,
      false => FlowDirection.LeftToRight,
      null => FlowDirection.MatchParent,
    };
    if (!row.IsLink) return new Label { Text = row.Title, FlowDirection = direction };
    var button = new Button { Text = row.Title, FlowDirection = direction, HorizontalOptions = LayoutOptions.Start };
    button.Clicked += async (_, _) =>
    {
      if (Shell.Current is AppShell shell) await shell.OpenNativePathAsync(row.Path).ConfigureAwait(true);
    };
    return button;
  }
}
