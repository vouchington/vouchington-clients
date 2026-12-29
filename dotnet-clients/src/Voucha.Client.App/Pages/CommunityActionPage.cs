using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Voucha.Client.App.Controls;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

public sealed partial class CommunityActionPage : ContentPage
{
  private readonly CommunityActionViewModel viewModel;
  private readonly ITurnstileTokenProvider turnstileTokenProvider;
  private readonly Label titleLabel = new() { FontAttributes = FontAttributes.Bold, FontSize = 20 };
  private readonly Entry communitySlugEntry = UiCopy.Bind(new Entry(), Entry.PlaceholderProperty, UiMessageKey.NativeDotnetCsharpCommunitiesCommunitySlug);
  private readonly Entry nameEntry = UiCopy.Bind(new Entry(), Entry.PlaceholderProperty, UiMessageKey.NativeDotnetCsharpCommunitiesName);
  private readonly Entry slugEntry = UiCopy.Bind(new Entry(), Entry.PlaceholderProperty, UiMessageKey.NativeDotnetCsharpCommunitiesSlug);
  private readonly NativeMarkdownEditorView markdownEditor = new();
  private readonly Entry emailEntry = UiCopy.Bind(new Entry { AutomationId = "community-invite-email" }, Entry.PlaceholderProperty, UiMessageKey.NativeDotnetCsharpCommunitiesEmail);
  private readonly Entry usernameEntry = UiCopy.Bind(new Entry(), Entry.PlaceholderProperty, UiMessageKey.NativeDotnetCsharpCommunitiesUsername);
  private readonly Entry codeEntry = UiCopy.Bind(new Entry(), Entry.PlaceholderProperty, UiMessageKey.NativeDotnetCsharpCommunitiesInviteCode);
  private readonly Entry messageEntry = UiCopy.Bind(new Entry(), Entry.PlaceholderProperty, UiMessageKey.NativeDotnetCsharpCommunitiesMessage);
  private readonly VerticalStackLayout questionFields = new() { Spacing = 8 };
  private readonly Label errorLabel = new() { TextColor = Colors.Red };
  private readonly Button reloadApplication = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeCommonRetry);
  private readonly Button submitButton = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeDotnetCsharpSubmit);
  private IReadOnlyList<CommunityApplicationQuestion> renderedQuestions = [];
  private bool isSubmitInProgress;

  public CommunityActionPage(
      CommunityActionViewModel viewModel,
      ITurnstileTokenProvider turnstileTokenProvider,
      VouchaApiClient apiClient,
      ISessionStore? sessionStore = null)
  {
    this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    this.turnstileTokenProvider = turnstileTokenProvider ?? throw new ArgumentNullException(nameof(turnstileTokenProvider));
    markdownEditor.ApiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
    this.sessionStore = sessionStore;
    reloadInvitation.Clicked += async (_, _) => await PreviewInvitationAsync().ConfigureAwait(true);
    declineInvitation.Clicked += async (_, _) => await SubmitDecisionAsync(false).ConfigureAwait(true);
    BindingContext = viewModel;
    SetDynamicResource(TitleProperty, UiMessageKey.NativeDotnetCsharpCommunitiesCommunities.Value);
    viewModel.PropertyChanged += OnPropertyChanged;
    reloadApplication.Clicked += async (_, _) => await LoadApplicationQuestionsAsync().ConfigureAwait(true);
    submitButton.Clicked += async (_, _) => await SubmitAsync().ConfigureAwait(true);

    Content = new ScrollView
    {
      Content = new VerticalStackLayout
      {
        Padding = 16,
        Spacing = 12,
        Children =
        {
          titleLabel,
          communitySlugEntry,
          nameEntry,
          slugEntry,
          markdownEditor,
          emailEntry,
          usernameEntry,
          codeEntry,
          questionFields,
          messageEntry,
          invitationMessage,
          reloadInvitation,
          submitButton,
          declineInvitation,
          inviteCodeNotice,
          errorLabel,
          reloadApplication,
        },
      },
    };
    Render();
  }

  [SuppressMessage(
      "Design",
      "CA1031:Do not catch general exception types",
      Justification = "MAUI async event handlers must render submit failures instead of crashing the app.")]
  private Task SubmitAsync() => SubmitDecisionAsync(true);

  private async Task SubmitDecisionAsync(bool accept)
  {
    if (isSubmitInProgress) return;
    isSubmitInProgress = true;
    try
    {
      if (Kind == CommunityActionKind.RedeemInvite)
      {
        if (CurrentViewer) await viewModel.DecideInvitationAsync(accept).ConfigureAwait(true);
        return;
      }
      viewModel.CommunitySlug = communitySlugEntry.Text ?? string.Empty;
      viewModel.Name = nameEntry.Text ?? string.Empty;
      viewModel.Slug = slugEntry.Text ?? string.Empty;
      viewModel.Markdown = markdownEditor.Markdown;
      viewModel.Email = emailEntry.Text;
      viewModel.Username = usernameEntry.Text;
      viewModel.Message = messageEntry.Text;
      if (!await EnsureTurnstileTokenAsync().ConfigureAwait(true))
      {
        return;
      }

      await viewModel.SubmitAsync().ConfigureAwait(true);
      Render();
    }
    catch (Exception ex)
    {
      System.Diagnostics.Debug.WriteLine(ex);
      errorLabel.Text = ex.Message;
      errorLabel.IsVisible = true;
    }
    finally
    {
      isSubmitInProgress = false;
    }
  }

  private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e) => Render();

  private void Render()
  {
    titleLabel.Text = viewModel.Kind switch
    {
      CommunityActionKind.Create => UiCopy.Localize(UiMessageKey.NativeSwiftCommunitiesCreateCommunity),
      CommunityActionKind.Apply => UiCopy.Resolve(viewModel.ApplicationTitle),
      CommunityActionKind.Invite => UiCopy.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesInviteMember),
      CommunityActionKind.RedeemInvite => UiCopy.Localize(UiMessageKey.NativeSwiftCommunitiesRedeemInvite),
      _ => UiCopy.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesAction),
    };

    nameEntry.IsVisible = viewModel.Kind == CommunityActionKind.Create;
    slugEntry.IsVisible = viewModel.Kind == CommunityActionKind.Create;
    markdownEditor.IsVisible = viewModel.Kind == CommunityActionKind.Create;
    emailEntry.IsVisible = viewModel.Kind == CommunityActionKind.Invite;
    usernameEntry.IsVisible = viewModel.Kind == CommunityActionKind.Invite;
    codeEntry.IsVisible = viewModel.Kind == CommunityActionKind.RedeemInvite && !viewModel.InvitationById;
    codeEntry.IsReadOnly = true;
    messageEntry.IsVisible = viewModel.Kind is CommunityActionKind.Apply or CommunityActionKind.Create;
    questionFields.IsVisible = viewModel.Kind == CommunityActionKind.Apply && viewModel.ApplicationQuestions.Count > 0;
    communitySlugEntry.IsReadOnly = viewModel.Kind == CommunityActionKind.Apply;
    messageEntry.IsEnabled = viewModel.Kind != CommunityActionKind.Apply || viewModel.CanApply;
    questionFields.IsEnabled = messageEntry.IsEnabled;
    communitySlugEntry.IsVisible = viewModel.Kind is CommunityActionKind.Apply or CommunityActionKind.Invite;
    submitButton.SetDynamicResource(Button.TextProperty, UiMessageKey.NativeDotnetCsharpSubmit.Value);
    errorLabel.Text = viewModel.ErrorMessage ?? string.Empty;
    errorLabel.IsVisible = viewModel.HasError;
    reloadApplication.IsVisible = viewModel.CanReloadApplication;
    submitButton.IsEnabled = viewModel.State != Voucha.Client.Core.Support.LoadState.Loading &&
        (viewModel.Kind != CommunityActionKind.Apply || viewModel.CanApply) &&
        (viewModel.Kind != CommunityActionKind.Invite || viewModel.CreatedInviteCode is null);
    RenderInvitation();
    RenderInviteCodeNotice();
    RenderApplicationQuestions();
  }

  private void RenderApplicationQuestions()
  {
    var questions = viewModel.ApplicationQuestions;
    if (ReferenceEquals(questions, renderedQuestions))
    {
      return;
    }

    renderedQuestions = questions;
    questionFields.Children.Clear();
    foreach (var question in questions.OrderBy(question => question.OrderIndex))
    {
      var label = new Label
      {
        Text = question.Required
            ? UiInvariantText.RequiredMarker.AppendTo(question.Question)
            : question.Question,
      };
      var entry = new Entry { Placeholder = question.FieldType };
      if (viewModel.ApplicationAnswers.TryGetValue(question.Id, out var answer))
      {
        entry.Text = UiUserInputText.FromValue(answer).Value;
      }

      entry.TextChanged += (_, args) =>
      {
        if (ReferenceEquals(questions, viewModel.ApplicationQuestions))
        {
          viewModel.SetApplicationAnswer(question.Id, args.NewTextValue);
        }
      };
      questionFields.Children.Add(label);
      questionFields.Children.Add(entry);
    }
  }
}
