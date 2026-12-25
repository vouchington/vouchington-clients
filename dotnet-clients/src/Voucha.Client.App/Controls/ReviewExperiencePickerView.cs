using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Controls;

/// <summary>Chooses which of the member's own experiences a new review links to.</summary>
public sealed class ReviewExperiencePickerView : VerticalStackLayout
{
  private readonly ReviewExperiencePickerViewModel viewModel;

  public ReviewExperiencePickerView(ReviewExperiencePickerViewModel viewModel)
  {
    this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    Spacing = 8;
    viewModel.Changed += (_, _) => Render();
    Render();
  }

  private void Render()
  {
    Children.Clear();
    IsVisible = viewModel.IsAvailable;
    if (!viewModel.IsAvailable) return;
    var heading = Text(UiMessageKey.ExtractedPostsReviewLinkedExperiencesTitle);
    heading.FontAttributes = FontAttributes.Bold;
    SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level2);
    Children.Add(heading);
    Children.Add(Text(UiMessageKey.ExtractedPostsReviewLinkedExperiencesMatchAnonymity));
    foreach (var choice in viewModel.Choices) Children.Add(Choice(choice));
    if (viewModel.IsEmpty) Children.Add(Text(UiMessageKey.ExtractedPostsReviewLinkedExperiencesEmpty));
    if (viewModel.LoadFailed)
    {
      var error = Text(UiMessageKey.ExtractedPostsReviewLinkedExperiencesLoadFailed);
      error.TextColor = Colors.IndianRed;
      Children.Add(error);
    }
    if (viewModel.IsLoading) Children.Add(new ActivityIndicator { IsRunning = true });
    if (viewModel.HasMore) Children.Add(LoadButton());
  }

  private Button LoadButton()
  {
    var button = new Button
    {
      AutomationId = "review-experiences-load",
      IsEnabled = !viewModel.IsLoading,
      HorizontalOptions = LayoutOptions.Start,
    };
    button.SetDynamicResource(Button.TextProperty, (viewModel.HasLoaded
        ? UiMessageKey.NativeSwiftCommonLoadMore
        : UiMessageKey.ExtractedPostsReviewLinkedExperiencesChoose).Value);
    button.Clicked += async (_, _) => await PageLoadGuard.RunAsync(() => viewModel.LoadMoreAsync()).ConfigureAwait(true);
    return button;
  }

  private HorizontalStackLayout Choice(ReviewExperienceChoiceRow choice)
  {
    var box = new CheckBox { IsChecked = choice.IsSelected, IsEnabled = choice.CanChange };
    SemanticProperties.SetDescription(box, choice.Title);
    box.CheckedChanged += (_, args) => viewModel.SetSelected(choice.Id, args.Value);
    var title = new Label
    {
      Text = choice.Title,
      VerticalOptions = LayoutOptions.Center,
      FlowDirection = choice.IsRightToLeft switch
      {
        true => FlowDirection.RightToLeft,
        false => FlowDirection.LeftToRight,
        null => FlowDirection.MatchParent,
      },
    };
    return new HorizontalStackLayout { Spacing = 8, Children = { box, title } };
  }

  private static Label Text(UiMessageKey key)
  {
    var label = new Label();
    label.SetDynamicResource(Label.TextProperty, key.Value);
    return label;
  }
}
