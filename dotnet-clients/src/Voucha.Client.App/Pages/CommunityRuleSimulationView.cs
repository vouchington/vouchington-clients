using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Content;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

/// <summary>Runs a simulation of the chosen rule and shows what it would flag.</summary>
public sealed class CommunityRuleSimulationView : VerticalStackLayout
{
  private readonly CommunityDetailViewModel viewModel;
  private readonly Editor text = new()
  {
    AutomationId = "community-rule-simulation-text",
    AutoSize = EditorAutoSizeOption.TextChanges,
    MaxLength = CommunityDetailViewModel.SimulationTextMaxLength,
  };
  private readonly Picker hours = new() { AutomationId = "community-rule-simulation-hours" };
  private readonly Entry limit = new()
  {
    AutomationId = "community-rule-simulation-limit",
    Keyboard = Keyboard.Numeric,
    Text = "25",
  };
  private readonly Button run = UiCopy.Bind(
      new Button { AutomationId = "community-rule-simulation-run" },
      Button.TextProperty,
      UiMessageKey.NativeSwiftCommunityActionsSimulate);
  private readonly VerticalStackLayout results = new() { Spacing = 3 };
  private string? ruleId;
  private string scope;

  public CommunityRuleSimulationView(
      CommunityDetailViewModel viewModel,
      Func<Func<CancellationToken, Task<bool>>, Task> invoke)
  {
    ArgumentNullException.ThrowIfNull(viewModel);
    ArgumentNullException.ThrowIfNull(invoke);
    this.viewModel = viewModel;
    scope = viewModel.SimulationScope;
    Spacing = 6;
    foreach (var window in CommunityDetailViewModel.SimulationWindowHours)
    {
      hours.Items.Add(UiCopy.FormatNumber(window));
    }
    hours.SelectedIndex = 1;
    Children.Add(Copy(UiMessageKey.NativeSwiftCommunitiesSimulationPrompt));
    Children.Add(text);
    Children.Add(new HorizontalStackLayout
    {
      Spacing = 8,
      Children =
      {
        Copy(UiMessageKey.NativeSwiftCommunitiesHours),
        hours,
        Copy(UiMessageKey.NativeDotnetCsharpCommunitiesLimit),
        limit,
        run,
      },
    });
    Children.Add(results);
    text.TextChanged += (_, _) => Edited();
    hours.SelectedIndexChanged += (_, _) => Edited();
    limit.TextChanged += (_, _) => Edited();
    run.Clicked += async (_, _) => await invoke(ct => viewModel.SimulateRuleAsync(
        text.Text, CommunityDetailViewModel.SimulationWindowHours[hours.SelectedIndex], Limit, ct)).ConfigureAwait(true);
    viewModel.PropertyChanged += (_, args) =>
    {
      FollowScope();
      if (args.PropertyName == nameof(CommunityDetailViewModel.RuleSimulation)) ShowResult();
      if (args.PropertyName == nameof(CommunityDetailViewModel.IsSimulatingRule)) Enable();
    };
    Enable();
  }

  // Blank takes the server's default, and anything that is not a whole number is refused.
  private int? Limit => string.IsNullOrWhiteSpace(limit.Text)
      ? null
      : int.TryParse(limit.Text, out var value) ? value : 0;

  /// <summary>Follows the chosen rule. Text typed for another rule is not sent for this one.</summary>
  public void ShowRule(string? id)
  {
    if (id == ruleId) return;
    ruleId = id;
    text.Text = string.Empty;
    viewModel.ChooseSimulationRule(id);
    Enable();
  }

  // The page is reused, so text typed in one community or account is not offered to the next.
  private void FollowScope()
  {
    if (viewModel.SimulationScope == scope) return;
    scope = viewModel.SimulationScope;
    text.Text = string.Empty;
  }

  // A shown or waiting result described the old choices.
  private void Edited()
  {
    viewModel.ForgetRuleSimulation();
    Enable();
  }

  private void Enable() => run.IsEnabled = viewModel.CanSimulateRule(text.Text, Limit);

  private void ShowResult()
  {
    results.Children.Clear();
    if (viewModel.RuleSimulation is null) return;
    results.Children.Add(Copy(UiMessageKey.NativeSwiftCommunityStatusSimulatedAutomod));
    foreach (var line in viewModel.RuleSimulationSummary)
    {
      results.Children.Add(new Label { Text = line });
    }
    var posts = viewModel.RuleSimulationFlaggedPosts;
    if (posts.Count == 0)
    {
      results.Children.Add(Copy(UiMessageKey.ExtractedCommunitiesCommunityAgentPromptTestPanelNoProjectedMatches713caf31));
    }
    foreach (var post in posts)
    {
      var direction = AuthoredContentLanguage.Resolve(post.DeclaredLanguage, post.LinguaRsDetectedLanguage).Direction switch
      {
        AuthoredTextDirection.RightToLeft => FlowDirection.RightToLeft,
        AuthoredTextDirection.LeftToRight => FlowDirection.LeftToRight,
        _ => FlowDirection.MatchParent,
      };
      var view = new VerticalStackLayout { AutomationId = "community-rule-simulation-post", FlowDirection = direction };
      if (!string.IsNullOrWhiteSpace(post.Title))
        view.Children.Add(new Label { Text = post.Title, FontAttributes = FontAttributes.Bold });
      if (!string.IsNullOrWhiteSpace(post.ContentExcerpt))
        view.Children.Add(new Label { Text = post.ContentExcerpt, MaxLines = 2 });
      results.Children.Add(view);
    }
  }

  private static Label Copy(UiMessageKey key) => UiCopy.Bind(new Label(), Label.TextProperty, key);
}
