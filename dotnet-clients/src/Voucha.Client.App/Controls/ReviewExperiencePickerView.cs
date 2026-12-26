using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Controls;

/// <summary>Chooses which of the member's own experiences a new review links to.</summary>
public sealed class ReviewExperiencePickerView : VerticalStackLayout
{
  private readonly ReviewExperiencePickerViewModel viewModel;

  private readonly VerticalStackLayout choices = new() { Spacing = 8 };
  private readonly Dictionary<string, ChoiceView> rows = [];
  private readonly Label empty = Text(UiMessageKey.ExtractedPostsReviewLinkedExperiencesEmpty);
  private readonly Label error = Text(UiMessageKey.ExtractedPostsReviewLinkedExperiencesLoadFailed);
  private readonly ActivityIndicator loading = new();
  private readonly Button load = new() { AutomationId = "review-experiences-load", HorizontalOptions = LayoutOptions.Start };

  public ReviewExperiencePickerView(ReviewExperiencePickerViewModel viewModel)
  {
    this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    Spacing = 8;
    var heading = Text(UiMessageKey.ExtractedPostsReviewLinkedExperiencesTitle);
    heading.FontAttributes = FontAttributes.Bold;
    SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level2);
    Children.Add(heading);
    Children.Add(Text(UiMessageKey.ExtractedPostsReviewLinkedExperiencesMatchAnonymity));
    Children.Add(choices);
    Children.Add(empty);
    error.TextColor = Colors.IndianRed;
    Children.Add(error);
    Children.Add(loading);
    Children.Add(load);
    load.Clicked += async (_, _) => await PageLoadGuard.RunAsync(() => viewModel.LoadMoreAsync()).ConfigureAwait(true);
    Loaded += (_, _) => viewModel.AttachSession();
    Unloaded += (_, _) => viewModel.DetachSession();
    viewModel.Changed += (_, _) => Render();
    Render();
  }

  private void Render()
  {
    IsVisible = viewModel.IsAvailable;
    var current = viewModel.Choices;
    var ids = current.Select(choice => choice.Id).ToHashSet();
    foreach (var id in rows.Keys.Where(id => !ids.Contains(id)).ToArray())
    {
      choices.Children.Remove(rows[id]);
      rows.Remove(id);
    }
    foreach (var choice in current)
    {
      if (!rows.TryGetValue(choice.Id, out var row))
      {
        rows[choice.Id] = row = new ChoiceView(choice.Id, viewModel);
        choices.Children.Add(row);
      }
      row.Update(choice);
    }
    empty.IsVisible = viewModel.IsEmpty;
    error.IsVisible = viewModel.LoadFailed;
    loading.IsVisible = loading.IsRunning = viewModel.IsLoading;
    load.IsVisible = viewModel.HasMore;
    load.IsEnabled = !viewModel.IsLoading;
    load.SetDynamicResource(Button.TextProperty, (viewModel.HasLoaded
        ? UiMessageKey.NativeSwiftCommonLoadMore
        : UiMessageKey.ExtractedPostsReviewLinkedExperiencesChoose).Value);
  }

  private sealed class ChoiceView : HorizontalStackLayout
  {
    private readonly CheckBox box = new();
    private readonly Label title = new() { VerticalOptions = LayoutOptions.Center };

    public ChoiceView(string id, ReviewExperiencePickerViewModel model)
    {
      Spacing = 8;
      Children.Add(box);
      Children.Add(title);
      box.CheckedChanged += (_, args) => model.SetSelected(id, args.Value);
    }

    public void Update(ReviewExperienceChoiceRow choice)
    {
      box.IsChecked = choice.IsSelected;
      box.IsEnabled = choice.CanChange;
      SemanticProperties.SetDescription(box, choice.Title);
      title.Text = choice.Title;
      title.FlowDirection = choice.IsRightToLeft switch
      {
        true => FlowDirection.RightToLeft,
        false => FlowDirection.LeftToRight,
        null => FlowDirection.MatchParent,
      };
    }
  }

  private static Label Text(UiMessageKey key)
  {
    var label = new Label();
    label.SetDynamicResource(Label.TextProperty, key.Value);
    return label;
  }
}
