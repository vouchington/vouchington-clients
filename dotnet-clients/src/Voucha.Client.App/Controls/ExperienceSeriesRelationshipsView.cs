using Voucha.Client.Core.ExperienceSeries;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Controls;

/// <summary>Unfollow and unsubscribe. Hidden while there is nothing to manage.</summary>
public sealed class ExperienceSeriesRelationshipsView : VerticalStackLayout
{
  private readonly ExperienceSeriesRelationshipsViewModel viewModel;

  public ExperienceSeriesRelationshipsView(ExperienceSeriesRelationshipsViewModel viewModel)
  {
    this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    BindingContext = viewModel;
    Spacing = 8;
    this.SetBinding(IsVisibleProperty, nameof(ExperienceSeriesRelationshipsViewModel.IsVisible));

    var heading = new Label { FontSize = 18, FontAttributes = FontAttributes.Bold };
    heading.SetDynamicResource(Label.TextProperty, UiMessageKey.SharedExperienceSeriesManagement.Value);
    SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level2);

    var rows = new VerticalStackLayout { Spacing = 8 };
    BindableLayout.SetItemTemplate(rows, new DataTemplate(Row));
    rows.SetBinding(BindableLayout.ItemsSourceProperty, nameof(ExperienceSeriesRelationshipsViewModel.Rows));

    var error = new Label { TextColor = Colors.IndianRed };
    error.SetBinding(Label.TextProperty, nameof(ExperienceSeriesRelationshipsViewModel.ErrorMessage));
    error.SetBinding(IsVisibleProperty, nameof(ExperienceSeriesRelationshipsViewModel.HasError));

    var more = new Button { AutomationId = "experience-series-pagination" };
    more.SetBinding(Button.TextProperty, nameof(ExperienceSeriesRelationshipsViewModel.MoreLabel));
    more.SetBinding(IsVisibleProperty, nameof(ExperienceSeriesRelationshipsViewModel.NeedsRetryOrMore));
    more.SetBinding(IsEnabledProperty, nameof(ExperienceSeriesRelationshipsViewModel.CanLoadMore));
    more.Clicked += async (_, _) => await PageLoadGuard.RunAsync(() => viewModel.LoadMoreAsync()).ConfigureAwait(true);

    Children.Add(heading);
    Children.Add(rows);
    Children.Add(error);
    Children.Add(more);
  }

  private VerticalStackLayout Row()
  {
    var number = new Label { FontAttributes = FontAttributes.Bold };
    number.SetBinding(Label.TextProperty, nameof(ExperienceSeriesRelationshipRow.NumberLabel));
    var title = new Label { FontAttributes = FontAttributes.Bold };
    title.SetBinding(Label.TextProperty, nameof(ExperienceSeriesRelationshipRow.Title));
    title.BindingContextChanged += (_, _) =>
        title.FlowDirection = (title.BindingContext as ExperienceSeriesRelationshipRow)?.IsRightToLeft switch
        {
          true => FlowDirection.RightToLeft,
          false => FlowDirection.LeftToRight,
          null => FlowDirection.MatchParent,
        };
    SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level3);
    var name = new HorizontalStackLayout { Spacing = 6 };
    name.Children.Add(number);
    name.Children.Add(title);

    var row = new VerticalStackLayout { Spacing = 4 };
    row.Children.Add(name);
    row.Children.Add(Removal(
        "follow",
        nameof(ExperienceSeriesRelationshipRow.UnfollowLabel),
        nameof(ExperienceSeriesRelationshipRow.FollowedSince),
        nameof(ExperienceSeriesRelationshipRow.IsFollowed)));
    row.Children.Add(Removal(
        "subscribe",
        nameof(ExperienceSeriesRelationshipRow.UnsubscribeLabel),
        nameof(ExperienceSeriesRelationshipRow.SubscribedSince),
        nameof(ExperienceSeriesRelationshipRow.IsSubscribed)));
    return row;
  }

  private HorizontalStackLayout Removal(string predicate, string label, string since, string visible)
  {
    var remove = new Button();
    remove.SetBinding(Button.TextProperty, label);
    remove.SetBinding(IsEnabledProperty, nameof(ExperienceSeriesRelationshipRow.CanRemove));
    remove.Clicked += async (_, _) =>
    {
      if (remove.BindingContext is ExperienceSeriesRelationshipRow row)
      {
        await PageLoadGuard.RunAsync(() => viewModel.RemoveAsync(row.Id, predicate)).ConfigureAwait(true);
      }
    };
    var date = new Label { FontSize = 12, TextColor = Colors.Gray, VerticalOptions = LayoutOptions.Center };
    date.SetBinding(Label.TextProperty, since);
    var line = new HorizontalStackLayout { Spacing = 8 };
    line.SetBinding(IsVisibleProperty, visible);
    line.Children.Add(remove);
    line.Children.Add(date);
    return line;
  }
}
