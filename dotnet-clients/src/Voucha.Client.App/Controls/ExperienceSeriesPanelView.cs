using Voucha.Client.Core.ExperienceSeries;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Controls;

/// <summary>The series controls under an experience: each one appears only when the server offers it.</summary>
public sealed class ExperienceSeriesPanelView : VerticalStackLayout
{
  private readonly ExperienceSeriesViewModel viewModel;

  public ExperienceSeriesPanelView(ExperienceSeriesViewModel viewModel)
  {
    this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    BindingContext = viewModel;
    Spacing = 8;

    var followUp = new Button { AutomationId = "experience-add-follow-up", IsVisible = viewModel.CanAddFollowUp };
    followUp.SetDynamicResource(Button.TextProperty, UiMessageKey.SharedExperienceSeriesAddFollowUp.Value);
    followUp.Clicked += async (_, _) =>
    {
      if (Shell.Current is AppShell shell) await shell.OpenNativePathAsync(viewModel.FollowUpPath).ConfigureAwait(true);
    };

    var follow = new Button { AutomationId = "experience-series-follow", IsVisible = viewModel.CanFollow };
    follow.SetBinding(Button.TextProperty, nameof(ExperienceSeriesViewModel.FollowLabel));
    follow.SetBinding(IsEnabledProperty, nameof(ExperienceSeriesViewModel.IsFollowEnabled));
    follow.Clicked += async (_, _) => await PageLoadGuard.RunAsync(() => viewModel.ToggleFollowAsync()).ConfigureAwait(true);

    var error = new Label { TextColor = Colors.IndianRed };
    error.SetBinding(Label.TextProperty, nameof(ExperienceSeriesViewModel.ErrorMessage));
    error.SetBinding(IsVisibleProperty, nameof(ExperienceSeriesViewModel.HasError));

    var previous = new ExperienceSeriesLinksView { HeadingKey = UiMessageKey.SharedExperienceSeriesPrevious.Value };
    previous.SetBinding(ExperienceSeriesLinksView.RowsProperty, nameof(ExperienceSeriesViewModel.Previous));
    var next = new ExperienceSeriesLinksView { HeadingKey = UiMessageKey.SharedExperienceSeriesNext.Value };
    next.SetBinding(ExperienceSeriesLinksView.RowsProperty, nameof(ExperienceSeriesViewModel.Next));

    Children.Add(followUp);
    Children.Add(follow);
    Children.Add(error);
    Children.Add(previous);
    Children.Add(next);
    _ = PageLoadGuard.RunAsync(() => viewModel.LoadAsync());
  }

  public void Close() => viewModel.Dispose();
}
