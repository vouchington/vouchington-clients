using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Controls;

public sealed class ExperienceEditorView : VerticalStackLayout
{
  private readonly PostComposeViewModel model;
  private Picker? currency;
  private Label? currencyWarning;

  public ExperienceEditorView(PostComposeViewModel model)
  {
    this.model = model ?? throw new ArgumentNullException(nameof(model));
    Spacing = 8;
    model.ExperienceChanged += (_, _) => Render();
    model.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName is nameof(model.IsExperienceType) or nameof(model.ExperienceTemplateIndex))
      {
        Render();
        if (model.IsExperienceType) _ = PageLoadGuard.RunAsync(() => model.LoadExperienceAsync());
      }
      if (args.PropertyName is nameof(model.IsPublishing) or nameof(model.HasPublished))
        IsEnabled = !model.IsPublishing && model.LastResponse?.Post.PostType != PostComposeTypes.Experience;
    };
    Render();
  }

  private void Render()
  {
    Children.Clear();
    currency = null;
    currencyWarning = null;
    if (!model.IsExperienceType) return;
    if (model.Subjects.Count > 0)
    {
      var picker = new Picker { AutomationId = "experience-subject", ItemsSource = model.SubjectLabels.ToList(),
          SelectedIndex = model.Subject is null ? 0 : model.Subjects.ToList().IndexOf(model.Subject) + 1 };
      picker.SelectedIndexChanged += async (_, _) =>
          await PageLoadGuard.RunAsync(() => model.ChooseSubjectAsync(picker.SelectedIndex)).ConfigureAwait(true);
      Children.Add(UiCopy.Bind(picker, Picker.TitleProperty, UiMessageKey.SharedExperienceTemplateFormSubject));
    }
    if (model.IsProfileLoading)
    {
      AddLabel(UiMessageKey.SharedExperienceTemplateFormProfileLoading);
      return;
    }
    if (model.ProfileLoadFailed)
    {
      AddLabel(UiMessageKey.SharedExperienceTemplateFormProfileLoadFailed);
      var retry = new Button();
      retry.Clicked += async (_, _) =>
          await PageLoadGuard.RunAsync(() => model.LoadExperienceAsync()).ConfigureAwait(true);
      Children.Add(UiCopy.Bind(retry, Button.TextProperty, UiMessageKey.SharedExperienceTemplateFormProfileRetry));
    }
    if (model.AwaitingAccess) AddLabel(UiMessageKey.SettingsHouseholdFinancialAccessExperienceNotAllowed);
    var fields = model.Fields;
    AddTopics(fields);
    AddLabel(UiMessageKey.SharedExperienceTemplateFormDate);
    var date = new DatePicker { AutomationId = "experience-date", Date = fields.Date.ToDateTime(TimeOnly.MinValue) };
    date.DateSelected += (_, args) => { if (args.NewDate is DateTime day) fields.Date = DateOnly.FromDateTime(day); };
    Children.Add(date);
    foreach (var input in fields.Inputs())
    {
      if (input.Key == "minimum")
      {
        AddCurrency(fields);
        AddLabel(UiMessageKey.SharedExperienceTemplateStatedIncomeRange);
      }
      AddLabel(input.Label);
      if (input.Choices is { } choices) AddPicker(fields, input, choices);
      else AddEntry(fields, input);
    }
    if (!model.CanSaveProfile) return;
    AddCheck(model.Subject is null ? UiMessageKey.SharedExperienceTemplateFormSaveProfile :
        UiMessageKey.SharedExperienceTemplateFormSaveSubjectProfile, model.SaveProfile, value => model.SaveProfile = value);
    if (fields.IsApprovedCard)
      AddCheck(fields.IsRewardsApproval
          ? model.Subject is null ? UiMessageKey.SharedExperienceTemplateFormAddApprovedRewardsStatus :
              UiMessageKey.SharedExperienceTemplateFormAddSubjectApprovedRewardsStatus
          : model.Subject is null ? UiMessageKey.SharedExperienceTemplateFormAddApprovedCard :
              UiMessageKey.SharedExperienceTemplateFormAddSubjectApprovedCard,
          model.SaveApproval, value => model.SaveApproval = value);
  }

  private void AddTopics(ExperienceFields fields)
  {
    AddLabel(UiMessageKey.SharedExperienceTemplateFormPrimaryTopic);
    foreach (var topic in fields.Topics)
    {
      Children.Add(new Label { Text = UiCopy.Resolve(UiText.Verbatim(topic.Name)) });
      var remove = new Button();
      remove.Clicked += (_, _) => { fields.RemoveTopic(topic); Render(); };
      Children.Add(UiCopy.Bind(remove, Button.TextProperty, UiMessageKey.SharedExperienceTemplateFormRemoveTopic));
      if (topic == fields.Topics[0]) AddLabel(UiMessageKey.SharedExperienceTemplateFormAdditionalTopics);
    }
    if (fields.Topics.Count >= 5) return;
    var search = new SearchBar { AutomationId = "experience-topics", Text = model.TopicQuery };
    search.SearchButtonPressed += async (_, _) =>
        await PageLoadGuard.RunAsync(() => model.SearchExperienceTopicsAsync(search.Text)).ConfigureAwait(true);
    Children.Add(UiCopy.Bind(search, SearchBar.PlaceholderProperty, UiMessageKey.NavSearch));
    if (model.NoMatchingTopics) AddLabel(UiMessageKey.NativeSwiftRouteSurfaceNoResults);
    if (model.TopicSearchFailed) AddLabel(UiMessageKey.NativeDotnetCsharpActionFailed);
    foreach (var topic in model.TopicMatches)
    {
      var add = new Button { Text = UiCopy.Resolve(UiText.Verbatim(topic.Name)) };
      add.Clicked += (_, _) => { fields.AddTopic(topic); Render(); };
      Children.Add(add);
    }
    if (!model.CanLoadMoreTopics) return;
    var more = new Button { AutomationId = "experience-topics-more" };
    more.Clicked += async (_, _) =>
        await PageLoadGuard.RunAsync(() => model.LoadMoreExperienceTopicsAsync()).ConfigureAwait(true);
    Children.Add(UiCopy.Bind(more, Button.TextProperty,
        model.TopicSearchFailed ? UiMessageKey.NativeCommonRetry : UiMessageKey.NativeSwiftCommonLoadMore));
  }

  private void AddPicker(ExperienceFields fields, ExperienceField input, IReadOnlyList<ExperienceOption> choices)
  {
    var labels = choices.Select(choice => UiCopy.Localize(choice.Label)).ToList();
    var optional = input.Key is not ("occurred_precision" or "attempt" or "result");
    if (optional) labels.Insert(0, UiCopy.Localize(UiMessageKey.SharedExperienceTemplateFormNotSpecified));
    var picker = new Picker { AutomationId = $"experience-{input.Key}", ItemsSource = labels,
        IsEnabled = choices.Count > 0,
        SelectedIndex = choices.ToList().FindIndex(item => item.Value == fields.Get(input.Key)) + (optional ? 1 : 0) };
    picker.SelectedIndexChanged += (_, _) =>
    {
      if (picker.SelectedIndex < 0) return;
      var index = picker.SelectedIndex - (optional ? 1 : 0);
      fields.Set(input.Key, index < 0 ? "" : choices[index].Value);
      if (input.Key is "attempt" or "result") Render();
    };
    Children.Add(UiCopy.Bind(picker, Picker.TitleProperty, input.Label));
  }

  private void AddEntry(ExperienceFields fields, ExperienceField input)
  {
    var entry = new Entry { AutomationId = $"experience-{input.Key}", Text = fields.Get(input.Key),
        Keyboard = input.Kind == ExperienceInputKind.Text ? Keyboard.Default : Keyboard.Numeric };
    entry.TextChanged += (_, args) =>
    {
      fields.Set(input.Key, args.NewTextValue ?? "");
      if (currency is not null) currency.IsEnabled = !fields.HasAmounts;
      if (currencyWarning is not null) currencyWarning.IsVisible = fields.HasAmounts;
    };
    Children.Add(UiCopy.Bind(entry, Entry.PlaceholderProperty, input.Label));
  }

  private void AddCurrency(ExperienceFields fields)
  {
    var codes = Currency.Supported.Select(item => item.Code).ToList();
    var picker = new Picker { AutomationId = "experience-currency", IsEnabled = !fields.HasAmounts,
        ItemsSource = codes.Select(code => UiCopy.Resolve(UiText.Verbatim(code.ToUpperInvariant()))).ToList(), SelectedIndex = codes.IndexOf(fields.Get("currency")) };
    picker.SelectedIndexChanged += (_, _) =>
    {
      if (picker.SelectedIndex >= 0) fields.Set("currency", codes[picker.SelectedIndex]);
    };
    currency = picker;
    Children.Add(UiCopy.Bind(picker, Picker.TitleProperty, UiMessageKey.SharedExperienceTemplateFormCurrency));
    currencyWarning = AddLabel(UiMessageKey.SharedExperienceTemplateFormClearAmountToChangeCurrency);
    currencyWarning.IsVisible = fields.HasAmounts;
  }

  private void AddCheck(UiMessageKey label, bool initial, Action<bool> change)
  {
    var check = new CheckBox { IsChecked = initial };
    check.CheckedChanged += (_, args) => change(args.Value);
    SemanticProperties.SetDescription(check, UiCopy.Localize(label));
    AddLabel(label);
    Children.Add(check);
  }

  private Label AddLabel(UiMessageKey key)
  {
    var label = UiCopy.Bind(new Label(), Label.TextProperty, key);
    Children.Add(label);
    return label;
  }
}
