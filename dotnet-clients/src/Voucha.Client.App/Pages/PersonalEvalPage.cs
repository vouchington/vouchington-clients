using System.ComponentModel;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

public sealed partial class PersonalEvalPage : ContentPage
{
  private readonly PersonalEvalViewModel model;
  private readonly VerticalStackLayout stack = new() { Spacing = 10, Padding = 14 };
  private readonly Entry secret = new() { IsPassword = true, MaxLength = 512, AutomationId = "eval-key" };
  private readonly Picker provider = new() { ItemsSource = new[] { "openai", "openrouter", "gemini" }, SelectedIndex = 0 };
  private readonly Editor rule = new() { MaxLength = 10000, AutomationId = "eval-rule" };
  private readonly Editor sample = new() { MaxLength = 10000, AutomationId = "eval-sample" };
  private readonly CommunityRuleActionView action = new("eval-action");
  private readonly CheckBox matches = new();
  private readonly Button create = new() { AutomationId = "eval-create" };
  private bool started;

  public PersonalEvalPage(PersonalEvalViewModel model)
  {
    this.model = model ?? throw new ArgumentNullException(nameof(model));
    SetDynamicResource(TitleProperty, UiMessageKey.ExtractedCommunitiesPersonalEvalsTitle.Value);
    action.Show(CommunityRuleActions.RecordOnly);
    UiCopy.Bind(create, Button.TextProperty, UiMessageKey.ExtractedCommunitiesPersonalEvalsCreate);
    create.Clicked += async (_, _) => await CreateAsync().ConfigureAwait(true);
    rule.TextChanged += (_, _) => UpdateCreate();
    sample.TextChanged += (_, _) => UpdateCreate();
    provider.SelectedIndexChanged += (_, _) => secret.Text = null;
    UiCopy.Bind(secret, Entry.PlaceholderProperty, UiMessageKey.ExtractedCommunitiesPersonalEvalsKey);
    UiCopy.Bind(rule, Editor.PlaceholderProperty, UiMessageKey.ExtractedCommunitiesPersonalEvalsRule);
    UiCopy.Bind(sample, Editor.PlaceholderProperty, UiMessageKey.ExtractedCommunitiesPersonalEvalsSample);
    UiCopy.Bind(provider, Picker.TitleProperty, UiMessageKey.ExtractedCommunitiesPersonalEvalsProvider);
    Content = new ScrollView { Content = stack };
    model.PropertyChanged += OnChange;
    Render();
  }

  internal static async Task OpenAsync(INavigation navigation, PersonalEvalViewModel model)
  {
    try { await navigation.PushAsync(new PersonalEvalPage(model)).ConfigureAwait(true); }
    catch
    {
      model.Dispose();
      throw;
    }
  }

  protected override async void OnAppearing()
  {
    base.OnAppearing();
    if (started) return;
    started = true;
    if (UiCopy.LocaleVersion is { } locale) locale.PropertyChanged += OnChange;
    await PageLoadGuard.RunAsync(() => model.RefreshAsync());
  }

  protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
  {
    base.OnNavigatedFrom(args);
    if (args.NavigationType is NavigationType.Pop or NavigationType.PopToRoot or NavigationType.Remove)
    {
      if (UiCopy.LocaleVersion is { } locale) locale.PropertyChanged -= OnChange;
      model.Dispose();
      model.PropertyChanged -= OnChange;
    }
  }

  private void OnChange(object? sender, PropertyChangedEventArgs args) => Render();

  private void Render()
  {
    stack.IsEnabled = model.IsCurrent && !model.Busy;
    if (model.Busy && model.IsCurrent) return;
    stack.Children.Clear();
    if (!model.IsCurrent)
    {
      secret.Text = rule.Text = sample.Text = null;
      return;
    }
    if (model.Notice is { } notice) Copy(notice);
    if (model.Error is { } error) Copy(error);
    if (model.Queued is { } queued) RunLabel(queued);
    if (model.Options is not null) Editors();
    else secret.Text = null;
    foreach (var key in model.Keys)
    {
      Value(UiText.Joined(" · ", [UiText.ProtocolValue(key.Provider), UiText.Verbatim(key.LastFour)]));
      Add("remove", UiMessageKey.ExtractedCommunitiesPersonalEvalsRemove, () => model.RemoveAsync(key.Id));
    }
    if (model.Options is { } options) Results(options);
    else if (model.Keys.Count == 0 && model.Error is null && started) Copy(UiMessageKey.NativeSwiftRouteSurfaceNoResults);
    Add("refresh", model.Options is null ? UiMessageKey.NativeDotnetCommonRefresh :
        UiMessageKey.ExtractedCommunitiesPersonalEvalsNewest, () => model.RefreshAsync());
  }

  private void Editors()
  {
    Copy(UiMessageKey.ExtractedCommunitiesPersonalEvalsDisclosure);
    stack.Children.Add(provider);
    stack.Children.Add(secret);
    var save = Add("save", UiMessageKey.ExtractedCommunitiesPersonalEvalsSave, SaveAsync);
    save.IsEnabled = secret.Text is { Length: >= 12 and <= 512 };
    secret.TextChanged -= OnSecretChanged;
    secret.TextChanged += OnSecretChanged;
    stack.Children.Add(action);
    stack.Children.Add(rule);
    stack.Children.Add(sample);
    Copy(UiMessageKey.ExtractedCommunitiesPersonalEvalsMatches);
    stack.Children.Add(matches);
    UpdateCreate();
    stack.Children.Add(create);
  }

  private void UpdateCreate() =>
      create.IsEnabled = !string.IsNullOrWhiteSpace(rule.Text) && !string.IsNullOrWhiteSpace(sample.Text);

  private void OnSecretChanged(object? sender, TextChangedEventArgs args)
  {
    if (stack.Children.OfType<Button>().FirstOrDefault(button => button.AutomationId == "eval-save") is { } save)
      save.IsEnabled = args.NewTextValue is { Length: >= 12 and <= 512 };
  }

  private Task SaveAsync()
  {
    var value = secret.Text;
    secret.Text = null;
    return provider.SelectedItem is string name && value is not null ? model.SaveAsync(name, value) : Task.CompletedTask;
  }

  private async Task CreateAsync()
  {
    if (string.IsNullOrWhiteSpace(rule.Text) || string.IsNullOrWhiteSpace(sample.Text) || action.SelectedAction is null) return;
    await model.CreateAsync(rule.Text, sample.Text, matches.IsChecked, action.SelectedAction).ConfigureAwait(true);
    if (model.Notice != UiMessageKey.ExtractedCommunitiesPersonalEvalsCreated) return;
    rule.Text = sample.Text = null;
    matches.IsChecked = false;
  }

  private void Copy(UiMessageKey key) => stack.Children.Add(new Label { Text = UiCopy.Localize(key) });

  private void Value(UiText text) => stack.Children.Add(new Label { Text = UiCopy.Resolve(text) });

  private Button Add(string id, UiMessageKey title, Func<Task> perform) => Add(id, UiText.Localized(title), perform);

  private Button Add(string id, UiText title, Func<Task> perform)
  {
    var button = new Button { AutomationId = $"eval-{id}", Text = UiCopy.Resolve(title) };
    button.Clicked += async (_, _) => await perform().ConfigureAwait(true);
    stack.Children.Add(button);
    return button;
  }
}
