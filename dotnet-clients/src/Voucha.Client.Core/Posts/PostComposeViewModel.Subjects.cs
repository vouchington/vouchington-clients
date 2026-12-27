using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

public sealed partial class PostComposeViewModel
{
  private readonly VouchaApiClient? experienceClient;
  private int profileGeneration;
  private int topicGeneration;
  private bool subjectsLoaded;
  private bool profileLoaded;
  private bool experiencePublished;
  private ExperienceFinancialProfile? profile;
  private (string? AccountId, long Epoch)? experienceAccount;
  private string? approvedTopicId;

  public ExperienceFields Fields { get; private set; } = new("");
  public event EventHandler? ExperienceChanged;
  public IReadOnlyList<ExperienceSubjectOption> Subjects { get; private set; } = [];
  public ExperienceSubjectOption? Subject { get; private set; }
  public bool IsProfileLoading { get; private set; }
  public bool ProfileLoadFailed { get; private set; }
  public bool AwaitingAccess => Subject?.AwaitingFinancialAccess == true;
  public bool CanSaveProfile => IsExperienceType && !IsFollowUp && Fields.IsFinancial && !AwaitingAccess &&
      profileLoaded && !IsProfileLoading && !ProfileLoadFailed && experienceAccount?.AccountId is not null;
  public bool SaveProfile { get; set; }
  public bool SaveApproval
  {
    get => approvedTopicId is not null && Fields.IsApprovedCard && approvedTopicId == Fields.Topics[0].Id;
    set => approvedTopicId = value && CanSaveProfile && Fields.IsApprovedCard ? Fields.Topics[0].Id : null;
  }

  public IReadOnlyList<string> SubjectLabels
  {
    get
    {
      var names = Subjects.Select(s => s.Name is { } name ? localization.Resolve(UiText.Verbatim(name)) :
          localization.Localize(UiMessageKey.SharedExperienceTemplateFormHouseholdMember));
      var labels = new List<string> { localization.Localize(UiMessageKey.SharedExperienceTemplateFormSelf) };
      foreach (var name in names)
      {
        var unique = name;
        var suffix = 2;
        while (labels.Contains(unique)) unique = $"{name} ({localization.FormatNumber(suffix++)})";
        labels.Add(unique);
      }
      return labels;
    }
  }

  public async Task LoadExperienceAsync(CancellationToken cancellationToken = default)
  {
    RefreshFollowUpAccount();
    if (!IsExperienceType || IsFollowUp || experienceClient is null || IsProfileLoading || experiencePublished ||
        subjectsLoaded && (!Fields.IsFinancial || profileLoaded || AwaitingAccess) ||
        sessionStore?.Current.MemberBinding is not { AccountId: not null } account) return;
    var generation = ++profileGeneration;
    IsProfileLoading = true;
    ProfileLoadFailed = false;
    RefreshExperience();
    try
    {
      if (!subjectsLoaded)
      {
        var result = await experienceClient.ExperienceSubjectsAsync(account.Epoch, cancellationToken).ConfigureAwait(true);
        if (!Current()) return;
        Subjects = result.Results;
        subjectsLoaded = true;
      }
      if (!Fields.IsFinancial || AwaitingAccess || profileLoaded) return;
      var reply = await experienceClient.ExperienceProfileAsync(
          Subject?.IndividualId, account.Epoch, cancellationToken).ConfigureAwait(true);
      if (!Current()) return;
      if (Subject is not null && reply.FinancialProfile is { } member && member.IndividualId != Subject.IndividualId)
      {
        ProfileLoadFailed = true;
        return;
      }
      profile = reply.FinancialProfile;
      profileLoaded = true;
      if (profile is not null) Fields.Prefill(profile);
    }
    catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or HttpRequestException or OperationCanceledException or ArgumentException or InvalidOperationException)
    {
      if (Current()) ProfileLoadFailed = true;
    }
    finally
    {
      if (Current())
      {
        IsProfileLoading = false;
        RefreshExperience();
      }
    }
    bool Current() => generation == profileGeneration && account == sessionStore.Current.MemberBinding;
  }

  public Task ChooseSubjectAsync(int index, CancellationToken cancellationToken = default)
  {
    if (index < 0 || index > Subjects.Count || IsPublishing || IsFollowUp || !IsExperienceType ||
        experienceAccount != sessionStore?.Current.MemberBinding || experiencePublished) return Task.CompletedTask;
    var next = index == 0 ? null : Subjects[index - 1];
    if (next == Subject) return Task.CompletedTask;
    Subject = next;
    profile = null;
    profileLoaded = false;
    ClearSubjectDraft();
    ReplaceFields();
    return LoadExperienceAsync(cancellationToken);
  }

  private void ClearSubjectDraft()
  {
    System.Threading.Interlocked.Increment(ref imageDraftGeneration);
    SetPendingLocalPreview(null, false);
    Title = Markdown = Slug = TurnstileToken = "";
    SetImages([]);
    ImageId = ImageCaption = "";
    SetRelatedUrls([]);
    RelatedLinkIdentifier = "";
  }

  private void ResetExperience()
  {
    if (Subject is not null) ClearSubjectDraft();
    Subjects = [];
    subjectsLoaded = false;
    Subject = null;
    profile = null;
    profileLoaded = false;
    ReplaceFields();
  }

  private void ReplaceFields()
  {
    profileGeneration++;
    topicGeneration++;
    IsProfileLoading = ProfileLoadFailed = SaveProfile = SaveApproval = false;
    TopicMatches = [];
    NoMatchingTopics = TopicSearchFailed = false;
    Fields.Changed -= ExperienceValuesChanged;
    Fields = new(SubmittedExperienceTemplate ?? "");
    Fields.Changed += ExperienceValuesChanged;
    StructuredDataJson = "";
    if (profile is not null && !AwaitingAccess) Fields.Prefill(profile);
    RefreshExperience();
  }

  private void ExperienceValuesChanged(object? sender, EventArgs args)
  {
    if (!SaveApproval) approvedTopicId = null;
    StructuredDataJson = Fields.Serialize();
  }

  private void RefreshExperience()
  {
    OnValidationChanged();
    ExperienceChanged?.Invoke(this, EventArgs.Empty);
  }
}
