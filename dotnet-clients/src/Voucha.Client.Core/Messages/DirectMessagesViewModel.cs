using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Messages;

public sealed partial class DirectMessagesViewModel : ObservableObject, IDisposable, IUiLocaleChangeListener
{
  private readonly IDirectMessagesService messagesService;
  private readonly Func<bool> isCurrentMember;
  private readonly string? currentUserId;
  private readonly IUiLocalization localization;
  private readonly IDisposable? localeSubscription;
  private IReadOnlyList<DirectConversationRow> conversations = [];
  private IReadOnlyList<DirectMessageRow> messages = [];
  private IReadOnlyList<DirectMessageParticipantRow> participants = [];
  private IReadOnlyList<DirectMessageUserRow> userResults = [];
  private IReadOnlyList<DirectMessageUserRow> participantUserResults = [];
  private LoadState state = LoadState.Idle;
  private LoadState threadState = LoadState.Idle;
  private UiText? errorMessage;
  private UiText? threadErrorMessage;
  private string? messageCursor;
  private string? selectedConversationId;
  private string participantAddPolicy = "owner_only";
  private bool hasMoreMessages = true;
  private bool olderMessagesLoading;
  private string? olderMessagesLoadingConversationId;
  private long olderMessagesLoadingGeneration;
  private string? olderMessagesLoadingCursor;
  private bool createConversationLoading;
  private long selectedConversationLoadGeneration;
  private long selectionGeneration;
  private long participantSearchGeneration;
  private readonly HashSet<string> pendingSendConversationIds = [];
  private string latestUserSearchQuery = string.Empty;
  private string latestParticipantUserSearchQuery = string.Empty;

  public DirectMessagesViewModel(
      IDirectMessagesService messagesService,
      string? currentUserId = null,
      IUiLocalization? localization = null,
      IUiLocaleController? localeController = null,
      ISessionStore? sessions = null)
  {
    this.messagesService = messagesService ?? throw new ArgumentNullException(nameof(messagesService));
    this.currentUserId = currentUserId;
    var epoch = sessions?.Current.NativeSessionEpoch;
    isCurrentMember = () => sessions is null ||
        (currentUserId is not null && sessions.Current.MemberBinding == (currentUserId, epoch));
    this.localization = localization ?? UiLocalization.English;
    localeSubscription = localeController?.SubscribeLocaleChanges(this);
  }

  public void Dispose() => localeSubscription?.Dispose();

  public void OnUiLocaleChanged()
  {
    OnPropertyChanged(nameof(ErrorMessage));
    OnPropertyChanged(nameof(ThreadErrorMessage));
    OnPropertyChanged(nameof(ComposerUserResults));
    OnPropertyChanged(nameof(ParticipantUserResults));
    Messages = Messages.ToArray();
    Participants = Participants.ToArray();
  }

  public IReadOnlyList<DirectConversationRow> Conversations
  {
    get => conversations;
    private set => SetProperty(ref conversations, value);
  }

  public IReadOnlyList<DirectMessageRow> Messages
  {
    get => messages;
    private set => SetProperty(ref messages, value);
  }

  public IReadOnlyList<DirectMessageParticipantRow> Participants
  {
    get => participants;
    private set
    {
      if (SetProperty(ref participants, value))
      {
        OnPropertyChanged(nameof(IsOwner));
        OnPropertyChanged(nameof(CanAddParticipants));
      }
    }
  }

  public IReadOnlyList<DirectMessageUserRow> ComposerUserResults
  {
    get => userResults;
    private set => SetProperty(ref userResults, value);
  }

  public IReadOnlyList<DirectMessageUserRow> ParticipantUserResults
  {
    get => participantUserResults;
    private set => SetProperty(ref participantUserResults, value);
  }

  public LoadState State
  {
    get => state;
    private set => SetPropertyAndNotify(ref state, value, nameof(IsLoading));
  }

  public LoadState ThreadState
  {
    get => threadState;
    private set => SetPropertyAndNotify(
        ref threadState, value, [nameof(IsThreadLoading), nameof(CanSendReply), nameof(NeedsRecipientRefresh)]);
  }

  public string? ErrorMessage
  {
    get => errorMessage is { } text ? localization.Resolve(text) : null;
    private set => SetErrorMessage(value is null ? null : UiText.ExternalContent(value));
  }

  public string? ThreadErrorMessage
  {
    get => threadErrorMessage is { } text ? localization.Resolve(text) : null;
    private set => SetThreadErrorMessage(value is null ? null : UiText.ExternalContent(value));
  }

  private void SetErrorMessage(UiText? value) =>
      SetPropertyAndNotify(ref errorMessage, value, nameof(HasError), nameof(ErrorMessage));

  private void SetThreadErrorMessage(UiText? value) =>
      SetPropertyAndNotify(ref threadErrorMessage, value, nameof(HasThreadError), nameof(ThreadErrorMessage));

  public string? SelectedConversationId
  {
    get => selectedConversationId;
    private set
    {
      if (string.Equals(selectedConversationId, value, StringComparison.Ordinal)) return;
      NeedsThreadRefresh = false;
      HasRecipientSnapshot = false;
      NeedsRecipientRefresh = false;
      selectionGeneration++;
      SetPropertyAndNotify(ref selectedConversationId, value, nameof(NeedsRecipientRefresh));
    }
  }

  public string ParticipantAddPolicy
  {
    get => participantAddPolicy;
    private set => SetPropertyAndNotify(ref participantAddPolicy, value, nameof(CanAddParticipants));
  }

  public bool HasMoreConversations
  {
    get => hasMoreConversations;
    private set => SetProperty(ref hasMoreConversations, value);
  }

  public bool HasMoreMessages
  {
    get => hasMoreMessages;
    private set => SetProperty(ref hasMoreMessages, value);
  }

  public bool IsLoading => State == LoadState.Loading;

  public bool IsThreadLoading => ThreadState == LoadState.Loading;

  public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

  public bool HasThreadError => !string.IsNullOrWhiteSpace(ThreadErrorMessage);
  public bool IsOwner => Participants.Any(row =>
      string.Equals(row.UserId, currentUserId, StringComparison.Ordinal) &&
      string.Equals(row.RoleSource, "owner", StringComparison.Ordinal));

  public bool CanAddParticipants => IsOwner ||
      string.Equals(ParticipantAddPolicy, "all_members", StringComparison.Ordinal);

}
