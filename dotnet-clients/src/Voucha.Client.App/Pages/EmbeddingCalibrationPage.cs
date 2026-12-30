using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;

namespace Voucha.Client.App.Pages;

public sealed class EmbeddingCalibrationPage : ContentPage
{
  private static readonly BindableProperty LocaleVersionProperty = BindableProperty.Create(
      "LocaleVersion", typeof(int), typeof(EmbeddingCalibrationPage), 0,
      propertyChanged: static (page, _, _) => ((EmbeddingCalibrationPage)page).RefreshLocale());
  private readonly EmbeddingCalibrationViewModel model;
  private readonly Picker fields = new() { AutomationId = "calibration-fields" };
  private readonly Button sample = ActionButton("calibration-sample", UiMessageKey.EvalsCalibrationSamplePairs);
  private readonly Button refresh = ActionButton("calibration-refresh", UiMessageKey.NativeDotnetCommonRefresh);
  private readonly Button apply = ActionButton("calibration-apply", UiMessageKey.CommonSave);
  private readonly Label status = new() { AutomationId = "calibration-status" };
  private readonly Label summary = new() { AutomationId = "calibration-summary" };
  private readonly Picker pairPicker = new() { AutomationId = "calibration-pairs" };
  private CalibrationPair[] options = [];
  private readonly VerticalStackLayout pairs = new() { Spacing = 8 };
  private readonly Func<string, Task<bool>> confirm;
  private static readonly CalibrationField[] Options = Enum.GetValues<CalibrationField>();

  public EmbeddingCalibrationPage(EmbeddingCalibrationViewModel model, Func<string, Task<bool>>? confirm = null)
  {
    this.model = model ?? throw new ArgumentNullException(nameof(model));
    this.confirm = confirm ?? ShowConfirmationAsync;
    SetDynamicResource(TitleProperty, UiMessageKey.EvalsEmbedding.Value);
    RefreshLocale();
    fields.SelectedIndexChanged += async (_, _) =>
    {
      if (fields.SelectedIndex >= 0 && Options[fields.SelectedIndex] != model.Field)
        await model.LoadAsync(Options[fields.SelectedIndex]).ConfigureAwait(true);
    };
    pairPicker.SelectedIndexChanged += (_, _) => RenderPair();
    refresh.Clicked += async (_, _) => await model.LoadAsync(model.Field).ConfigureAwait(true);
    sample.Clicked += async (_, _) => await model.SampleAsync().ConfigureAwait(true);
    apply.Clicked += async (_, _) => await model.ApplyAsync(ConfirmAsync).ConfigureAwait(true);
    Content = new ScrollView
    {
      Content = new VerticalStackLayout
      {
        Padding = 16,
        Spacing = 8,
        Children = { fields, refresh, status, summary, apply, sample, pairPicker, pairs },
      },
    };
    if (UiCopy.LocaleVersion is { } version)
      SetBinding(LocaleVersionProperty, new Binding(nameof(UiLocaleVersion.Version), source: version));
  }

  private void RefreshLocale()
  {
    var selected = pairPicker.SelectedIndex;
    fields.ItemsSource = Options.Select(Name).ToArray();
    fields.SelectedIndex = Array.IndexOf(Options, model.Field);
    Render();
    if (selected >= 0 && selected < options.Length) pairPicker.SelectedIndex = selected;
  }

  protected override async void OnAppearing()
  {
    base.OnAppearing();
    await ActivateAsync().ConfigureAwait(true);
  }

  internal Task ActivateAsync()
  {
    model.Changed -= OnChanged;
    model.Changed += OnChanged;
    return model.LoadAsync(model.Field);
  }

  protected override void OnDisappearing()
  {
    model.Changed -= OnChanged;
    model.Reset();
    Render();
    base.OnDisappearing();
  }

  private void OnChanged(object? sender, EventArgs args) => Render();

  private void Render()
  {
    fields.IsEnabled = refresh.IsEnabled = model.CanAccess && !model.IsBusy;
    sample.IsEnabled = model.CanUpdate;
    apply.IsVisible = model.CanApply;
    status.Text = model.IsBusy ? UiCopy.Localize(UiMessageKey.NativeDotnetResidualLoading)
        : model.Status is { } result ? UiCopy.Resolve(result) : null;
    summary.Text = null;
    options = [];
    pairPicker.ItemsSource = null;
    pairPicker.IsVisible = false;
    pairs.Children.Clear();
    if (!model.CanAccess || model.Report is not { } report) return;
    summary.Text = Summary(report);
    if (model.IsBusy) return;
    options = report.Rows.Where(row => !row.Stale).OrderBy(row => row.Label is not null).ToArray();
    pairPicker.ItemsSource = options.Select((row, index) => row.Label is { } label
        ? $"{UiCopy.FormatNumber(index + 1)} · {UiCopy.Localize(LabelKey(label))}"
        : UiCopy.FormatNumber(index + 1)).ToArray();
    pairPicker.IsVisible = options.Length > 0;
    pairPicker.SelectedIndex = options.Length > 0 ? 0 : -1;
    RenderPair();
  }

  private void RenderPair()
  {
    pairs.Children.Clear();
    var index = pairPicker.SelectedIndex;
    if (index < 0 || index >= options.Length) return;
    var pair = options[index];
    pairs.Children.Add(new Label { Text = pair.LeftText, FontAttributes = FontAttributes.Bold });
    pairs.Children.Add(new Label { Text = pair.RightText });
    var labels = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
    foreach (var label in Enum.GetValues<CalibrationLabel>())
    {
      var button = ActionButton($"calibration-{pair.Id}-{label}", LabelKey(label));
      button.IsEnabled = label != pair.Label;
      button.Clicked += async (_, _) =>
      {
        if (pairPicker.SelectedIndex == index) await model.LabelAsync(pair, label).ConfigureAwait(true);
      };
      labels.Children.Add(button);
    }
    pairs.Children.Add(labels);
  }

  private static string Summary(CalibrationReport report)
  {
    var text = $"{UiCopy.Localize(UiMessageKey.EvalsCalibrationCurrentThreshold)} {UiCopy.FormatNumber((decimal)report.Current)}\n" +
        $"{UiCopy.Localize(UiMessageKey.EvalsPrecisionFloor)} {UiCopy.FormatPercent((decimal)report.Floor)}";
    if (report.Suggestion is not { Precision: { } precision, Recall: { } recall } suggestion) return text;
    return $"{text}\n{UiCopy.Localize(UiMessageKey.EvalsCalibrationSuggestedThreshold)} {UiCopy.FormatNumber((decimal)suggestion.Threshold)}\n" +
        $"{UiCopy.Localize(UiMessageKey.EvalsPrecision)} {UiCopy.FormatPercent((decimal)precision.Rate)} · " +
        $"{UiCopy.Localize(UiMessageKey.EvalsRecall)} {UiCopy.FormatPercent((decimal)recall.Rate)}\n" +
        UiCopy.Localize(UiMessageKey.EvalsCalibrationSampleOnly);
  }

  private Task<bool> ConfirmAsync(CalibrationField field, double threshold) =>
      confirm($"{Name(field)} · {UiCopy.FormatNumber((decimal)threshold)}");

  private Task<bool> ShowConfirmationAsync(string message) =>
      DisplayAlertAsync(UiCopy.Localize(UiMessageKey.EvalsCalibrationApplyThreshold),
          message, UiCopy.Localize(UiMessageKey.CommonSave), UiCopy.Localize(UiMessageKey.CommonCancel));

  private static string Name(CalibrationField field) => UiCopy.Localize(field switch
  {
    CalibrationField.StoryDistance => UiMessageKey.EvalsStoryClustering,
    CalibrationField.TopicDistance => UiMessageKey.EvalsCalibrationTopicSearch,
    CalibrationField.SearchDistance => UiMessageKey.EvalsCalibrationSearchRanking,
    CalibrationField.SpamSimilarity => UiMessageKey.EvalsCalibrationSpamDuplicates,
    CalibrationField.BanEvasionSimilarity => UiMessageKey.EvalsCalibrationBanEvasion,
    _ => throw new ArgumentOutOfRangeException(nameof(field)),
  });

  private static UiMessageKey LabelKey(CalibrationLabel label) => label switch
  {
    CalibrationLabel.Same => UiMessageKey.EvalsCalibrationSame,
    CalibrationLabel.Different => UiMessageKey.EvalsCalibrationDifferent,
    CalibrationLabel.Skip => UiMessageKey.EvalsCalibrationSkip,
    _ => throw new ArgumentOutOfRangeException(nameof(label)),
  };

  private static Button ActionButton(string id, UiMessageKey key) =>
      UiCopy.Bind(new Button { AutomationId = id }, Button.TextProperty, key);
}
