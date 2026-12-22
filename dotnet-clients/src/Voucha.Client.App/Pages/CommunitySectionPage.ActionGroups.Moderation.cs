using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

public abstract partial class CommunitySectionPage
{
  private View BuildAiAgentActions()
  {
    var slug = TextField(UiMessageKey.NativeDotnetCsharpCommunitiesAgentSlug);
    return new HorizontalStackLayout
    {
      Spacing = 8,
      Children =
      {
        slug,
        ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesEnable).Also(button => button.Clicked += async (_, _) => await InvokeAndRenderAsync(ct => viewModel.EnableAiAgentAsync(slug.Text ?? string.Empty, ct)).ConfigureAwait(true)),
        ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesDisable).Also(button => button.Clicked += async (_, _) => await InvokeAndRenderAsync(ct => viewModel.DisableAiAgentAsync(slug.Text ?? string.Empty, ct)).ConfigureAwait(true)),
      },
    };
  }

  private View BuildAgentPromptActions()
  {
    var promptId = TextField(UiMessageKey.NativeDotnetCsharpCommunitiesPromptId);
    var prompt = TextField(UiMessageKey.NativeDotnetCsharpCommunitiesPrompt);
    prompt.AutomationId = "community-agent-prompt-draft";
    var creationError = new Label { AutomationId = "community-agent-prompt-creation-error" };
    creationError.SetBinding(Label.TextProperty, nameof(CommunityDetailViewModel.AgentPromptCreationError));
    var refreshError = new Label { AutomationId = "community-agent-prompt-refresh-error" };
    refreshError.SetBinding(Label.TextProperty, nameof(CommunityDetailViewModel.AgentPromptRefreshError));
    var retry = ActionButton(UiMessageKey.NativeSwiftCommonTryAgain);
    retry.AutomationId = "community-agent-prompt-refresh-retry";
    retry.SetBinding(IsVisibleProperty, nameof(CommunityDetailViewModel.HasAgentPromptRefreshError));
    retry.Clicked += async (_, _) => await InvokeAndRenderAsync(ct => viewModel.RetryAgentPromptRefreshAsync(ct)).ConfigureAwait(true);
    var modelName = TextField(UiMessageKey.NativeDotnetCsharpCommunitiesModelName);
    var modelProvider = TextField(UiMessageKey.NativeDotnetCsharpCommunitiesModelProvider);
    var newRuleAction = new CommunityRuleActionView("community-agent-prompt-new-action");
    newRuleAction.Show(CommunityRuleActions.RecordOnly);
    var ruleAction = new CommunityRuleActionView("community-agent-prompt-action");
    void ShowRuleAction() => ruleAction.ShowRule(
        promptId.Text, viewModel.AgentPrompts.FirstOrDefault(rule => rule.Id == promptId.Text)?.AutomodAction);
    promptId.TextChanged += (_, _) => ShowRuleAction();
    viewModel.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(CommunityDetailViewModel.AgentPrompts)) ShowRuleAction();
    };
    return new VerticalStackLayout
    {
      Spacing = 8,
      Children =
      {
        creationError,
        refreshError,
        retry,
        new HorizontalStackLayout { Spacing = 8, Children = { promptId, prompt, modelName, modelProvider } },
        newRuleAction,
        ruleAction,
        new HorizontalStackLayout
        {
          Spacing = 8,
          Children =
          {
            ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesCreate).Also(button => { button.AutomationId = "community-agent-prompt-create"; button.Clicked += async (_, _) => await SubmitAgentPromptAsync(prompt, modelName, modelProvider, newRuleAction).ConfigureAwait(true); }),
            ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesUpdate).Also(button => button.Clicked += async (_, _) => await InvokeAndRenderAsync(async ct =>
            {
              var submittedId = promptId.Text ?? string.Empty;
              var picked = ruleAction.PickedAction;
              if (await viewModel.UpdateAgentPromptAsync(submittedId, prompt.Text, picked, ct).ConfigureAwait(true))
                ruleAction.Saved(submittedId, picked);
            }).ConfigureAwait(true)),
            ActionButton(UiMessageKey.NativeDotnetCsharpDelete).Also(button => button.Clicked += async (_, _) => await InvokeAndRenderAsync(ct => viewModel.DeleteAgentPromptAsync(promptId.Text ?? string.Empty, ct)).ConfigureAwait(true)),
            ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesAllocate).Also(button => button.Clicked += async (_, _) => await InvokeAndRenderAsync(ct => viewModel.AllocateAgentPromptSlotAsync(promptId.Text ?? string.Empty, ct)).ConfigureAwait(true)),
            ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesDeallocate).Also(button => button.Clicked += async (_, _) => await InvokeAndRenderAsync(ct => viewModel.DeallocateAgentPromptSlotAsync(promptId.Text ?? string.Empty, ct)).ConfigureAwait(true)),
            ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesTest).Also(button => button.Clicked += async (_, _) => await InvokeAndRenderAsync(async ct => { await viewModel.TestAgentPromptAsync(promptId.Text ?? string.Empty, prompt.Text ?? string.Empty, cancellationToken: ct).ConfigureAwait(true); }).ConfigureAwait(true)),
          },
        },
      },
    };
  }

  private Task SubmitAgentPromptAsync(Entry prompt, Entry modelName, Entry modelProvider, CommunityRuleActionView action) =>
      InvokeAndRenderAsync(async ct =>
      {
        var submitted = prompt.Text ?? string.Empty;
        var chosen = action.SelectedAction;
        var committed = await viewModel.CreateAgentPromptAsync(submitted, OptionalText(modelName), OptionalText(modelProvider), chosen, ct).ConfigureAwait(true);
        if (committed && prompt.Text == submitted) prompt.Text = string.Empty;
        if (committed && action.SelectedAction == chosen) action.Show(CommunityRuleActions.RecordOnly);
      });

  private View BuildModmailActions()
  {
    var subjectUserId = TextField(UiMessageKey.NativeDotnetCsharpCommunitiesSubjectUserId);
    var conversationId = TextField(UiMessageKey.NativeDotnetCsharpCommunitiesConversationId);
    var text = TextField(UiMessageKey.NativeDotnetCsharpCommunitiesMessage);
    var assignedModId = TextField(UiMessageKey.NativeDotnetCsharpCommunitiesAssignedModeratorId);
    var threadState = LocalizedPicker(
        UiMessageKey.NativeDotnetCsharpCommunitiesNoStateChange,
        UiMessageKey.NativeDotnetCsharpCommunitiesResolve,
        UiMessageKey.NativeDotnetCsharpCommunitiesReopen);
    assignedModId.SetBinding(IsVisibleProperty, nameof(CommunityDetailViewModel.CanModerateCommunity));
    threadState.SetBinding(IsVisibleProperty, nameof(CommunityDetailViewModel.CanModerateCommunity));
    var updateButton = ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesUpdate);
    updateButton.SetBinding(IsVisibleProperty, nameof(CommunityDetailViewModel.CanModerateCommunity));
    updateButton.Clicked += async (_, _) => await InvokeAndRenderAsync(ct => viewModel.UpdateRoutedModmailThreadAsync(ModmailConversationId(conversationId), OptionalText(assignedModId), SelectedThreadResolvedState(threadState), InitialModmailThreadId, ct)).ConfigureAwait(true);
    return new VerticalStackLayout
    {
      Spacing = 8,
      Children =
      {
        new HorizontalStackLayout { Spacing = 8, Children = { subjectUserId, conversationId, text, assignedModId, threadState } },
        new HorizontalStackLayout
        {
          Spacing = 8,
          Children =
          {
            ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesOpen).Also(button => button.Clicked += async (_, _) => await InvokeAndRenderAsync(ct => viewModel.OpenModmailAsync(OptionalText(subjectUserId), ct)).ConfigureAwait(true)),
            ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesSend).Also(button => button.Clicked += async (_, _) => await InvokeAndRenderAsync(ct => viewModel.SendRoutedModmailMessageAsync(ModmailConversationId(conversationId), text.Text ?? string.Empty, InitialModmailThreadId, ct)).ConfigureAwait(true)),
            updateButton,
          },
        },
      },
    };
  }

  private static bool? SelectedThreadResolvedState(Picker picker) => picker.SelectedIndex switch
  {
    1 => true,
    2 => false,
    _ => null,
  };

  private string ModmailConversationId(Entry conversationId) =>
      OptionalText(conversationId) ?? InitialModmailThreadId ?? string.Empty;
}
