using Voucha.Client.Core.Api;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityActionViewModel
{
  private CommunityApplicationRecipient? recipient;
  private string? applicationSlug;
  private bool recipientChanged;
  private bool questionsLoaded;
  private bool SubmittingApplication => kind == CommunityActionKind.Apply && questionsLoaded && State == LoadState.Loading;

  public UiText ApplicationTitle => recipient is null
      ? UiText.Localized(UiMessageKey.NativeDotnetCsharpCommunitiesApply)
      : UiText.Verbatim(recipient.Name);
  public bool CanReloadApplication => kind == CommunityActionKind.Apply && !recipientChanged && !questionsLoaded && State == LoadState.Error;
  public bool CanApply => !recipientChanged && questionsLoaded && applicationSlug == CommunitySlug && State != LoadState.Loading;

  private void RejectChangedRecipient()
  {
    recipientChanged = true;
    capErrorKey = UiMessageKey.ExtractedCommunitiesApplicationFormRecipientChanged;
    OnPropertyChanged(nameof(ErrorMessage));
    State = LoadState.Error;
  }

  public IReadOnlyList<CommunityApplicationQuestion> ApplicationQuestions
  {
    get => applicationQuestions;
    private set => SetProperty(ref applicationQuestions, value);
  }

  public IReadOnlyDictionary<string, object> ApplicationAnswers
  {
    get => applicationAnswers;
    private set => SetProperty(ref applicationAnswers, value);
  }

  public async Task LoadApplicationQuestionsAsync(CancellationToken cancellationToken = default)
  {
    if (recipientChanged || SubmittingApplication) return;
    var revision = ++submissionRevision;
    questionsLoaded = false;
    if (kind != CommunityActionKind.Apply || string.IsNullOrWhiteSpace(CommunitySlug))
    {
      ApplicationQuestions = [];
      ApplicationAnswers = new Dictionary<string, object>();
      return;
    }

    State = LoadState.Loading;
    ErrorMessage = null;
    try
    {
      var slugAtLoad = CommunitySlug;
      var preview = await service.FetchApplicationPreviewAsync(slugAtLoad, cancellationToken).ConfigureAwait(true);
      if (revision != submissionRevision) return;
      var target = preview.Application ?? preview.Community;
      if (target is null || string.IsNullOrWhiteSpace(target.Id) || string.IsNullOrWhiteSpace(target.Name) ||
          (recipient is not null && recipient.Id != target.Id))
      {
        RejectChangedRecipient();
        return;
      }
      var response = await service.FetchApplicationQuestionsAsync(target.Id, cancellationToken).ConfigureAwait(true);
      if (revision != submissionRevision) return;
      if (response.Questions.Any(question => question.CommunityId != target.Id) || slugAtLoad != CommunitySlug)
      {
        RejectChangedRecipient();
        return;
      }
      recipient = target;
      applicationSlug = slugAtLoad;
      questionsLoaded = true;
      OnPropertyChanged(nameof(ApplicationTitle));
      var previous = ApplicationQuestions.ToDictionary(question => question.Id, StringComparer.Ordinal);
      ApplicationAnswers = response.Questions.ToDictionary(
          question => question.Id,
          question => previous.TryGetValue(question.Id, out var old) && SamePrompt(old, question) &&
              ApplicationAnswers.TryGetValue(question.Id, out var answer) ? answer : "",
          StringComparer.Ordinal);
      ApplicationQuestions = response.Questions;
      State = LoadState.Loaded;
    }
    catch (OperationCanceledException)
    {
      if (revision == submissionRevision) State = LoadState.Idle;
    }
    catch (Exception ex) when (ex is VouchaApiException or HttpRequestException or InvalidOperationException)
    {
      if (revision == submissionRevision) HandleLoadException(ex);
    }
  }

  private static bool SamePrompt(CommunityApplicationQuestion previous, CommunityApplicationQuestion current) =>
      previous.CommunityId == current.CommunityId && previous.Question == current.Question &&
      previous.FieldType == current.FieldType &&
      (previous.Options ?? []).SequenceEqual(current.Options ?? [], StringComparer.Ordinal);

  public void SetApplicationAnswer(string questionId, string? answer)
  {
    if (string.IsNullOrWhiteSpace(questionId))
    {
      return;
    }

    ApplicationAnswers = new Dictionary<string, object>(ApplicationAnswers, StringComparer.Ordinal)
    {
      [questionId] = answer ?? "",
    };
  }
}
