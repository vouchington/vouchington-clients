using Voucha.Client.Core.Api;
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
    promptId.AutomationId = "community-agent-prompt-id";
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
    var ruleText = new CommunityRuleTextView("community-agent-prompt-text");
    var simulation = new CommunityRuleSimulationView(viewModel, InvokeAndRenderAsync);
    void ShowRule()
    {
      simulation.ShowRule(promptId.Text);
      var rule = viewModel.AgentPrompts.FirstOrDefault(item => item.Id == promptId.Text);
      ruleAction.ShowRule(promptId.Text, rule?.AutomodAction);
      ruleText.ShowRule(promptId.Text, rule is { CanEditText: true } ? rule.Prompt : null);
    }
    promptId.TextChanged += (_, _) => ShowRule();
    viewModel.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(CommunityDetailViewModel.AgentPrompts)) ShowRule();
    };
    return new VerticalStackLayout
    {
      Spacing = 8,
      Children =
      {
        new CommunityClassifierSlotView(viewModel, community =>
            serviceProvider?.GetService(typeof(VouchaApiClient)) is VouchaApiClient client
                ? PersonalEvalPage.OpenAsync(Navigation, new PersonalEvalViewModel(client, sessionStore, community))
                : Task.CompletedTask),
        creationError,
        refreshError,
        retry,
        new HorizontalStackLayout { Spacing = 8, Children = { promptId, prompt, modelName, modelProvider } },
        newRuleAction,
        ruleText,
        ruleAction,
        new HorizontalStackLayout
        {
          Spacing = 8,
          Children =
          {
            ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesCreate).Also(button => { button.AutomationId = "community-agent-prompt-create"; button.Clicked += async (_, _) => await SubmitAgentPromptAsync(prompt, modelName, modelProvider, newRuleAction).ConfigureAwait(true); }),
            ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesUpdate).Also(button => { button.AutomationId = "community-agent-prompt-update"; button.Clicked += async (_, _) => await InvokeAndRenderAsync(ct => viewModel.SaveAgentPromptAsync(promptId.Text ?? string.Empty, ruleText.Edit, ruleAction.PickedAction, ct)).ConfigureAwait(true); }),
            ActionButton(UiMessageKey.NativeDotnetCsharpDelete).Also(button => button.Clicked += async (_, _) => await InvokeAndRenderAsync(ct => viewModel.DeleteAgentPromptAsync(promptId.Text ?? string.Empty, ct)).ConfigureAwait(true)),
            ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesAllocate).Also(button => button.Clicked += async (_, _) => await InvokeAndRenderAsync(ct => viewModel.AllocateAgentPromptSlotAsync(promptId.Text ?? string.Empty, ct)).ConfigureAwait(true)),
            ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesDeallocate).Also(button => button.Clicked += async (_, _) => await InvokeAndRenderAsync(ct => viewModel.DeallocateAgentPromptSlotAsync(promptId.Text ?? string.Empty, ct)).ConfigureAwait(true)),
            ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesTest).Also(button => button.Clicked += async (_, _) => await InvokeAndRenderAsync(async ct => { await viewModel.TestAgentPromptAsync(promptId.Text ?? string.Empty, prompt.Text ?? string.Empty, cancellationToken: ct).ConfigureAwait(true); }).ConfigureAwait(true)),
          },
        },
        simulation,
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
    var retry = ActionButton(UiMessageKey.NativeCommonRetry);
    retry.SetBinding(IsVisibleProperty, nameof(CommunityDetailViewModel.NeedsModmailRefresh));
    retry.Clicked += async (_, _) => await InvokeAndRenderAsync(viewModel.RetryModmailRefreshAsync).ConfigureAwait(true);
    var refreshError = UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.SharedRequestErrorThreadRefresh);
    refreshError.SetBinding(IsVisibleProperty, nameof(CommunityDetailViewModel.NeedsModmailRefresh));
    var resolved = UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.NativeSwiftModerationAppealsResolved);
    var send = ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesSend);
    Task? observed = null;
    async Task RestoreSendAsync(Task pending)
    {
      await pending.ConfigureAwait(true);
      if (observed == pending) UpdateSend();
    }
    void UpdateSend()
    {
      var id = ModmailConversationId(conversationId);
      var pending = viewModel.PendingModmailReply(id);
      resolved.IsVisible = viewModel.ResolvedModmailId == id;
      send.IsEnabled = pending is null && !resolved.IsVisible;
      UiCopy.Bind(send, Button.TextProperty, pending is not null
          ? UiMessageKey.NativeDotnetResidualPending
          : UiMessageKey.NativeDotnetCsharpCommunitiesSend);
      if (observed == pending) return;
      observed = pending;
      if (pending is not null) _ = RestoreSendAsync(pending);
    }
    conversationId.TextChanged += (_, _) => UpdateSend();
    updateModmailSend = UpdateSend;
    UpdateSend();
    send.Clicked += async (_, _) =>
    {
      var id = ModmailConversationId(conversationId);
      if (viewModel.PendingModmailReply(id) is not null) return;
      var submitted = text.Text ?? string.Empty;
      await InvokeAndRenderAsync(async ct =>
      {
        if (await viewModel.SendRoutedModmailMessageAsync(id, submitted, InitialModmailThreadId, ct).ConfigureAwait(true)
            && text.Text == submitted && id == ModmailConversationId(conversationId)) text.Text = string.Empty;
      }).ConfigureAwait(true);
    };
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
        resolved,
        refreshError,
        retry,
        new HorizontalStackLayout { Spacing = 8, Children = { subjectUserId, conversationId, text, assignedModId, threadState } },
        new HorizontalStackLayout
        {
          Spacing = 8,
          Children =
          {
            ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesOpen).Also(button => button.Clicked += async (_, _) => await InvokeAndRenderAsync(ct => viewModel.OpenModmailAsync(OptionalText(subjectUserId), ct)).ConfigureAwait(true)),
            send,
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
