using Voucha.Client.Core.Api;
using Voucha.Client.Core.Pagination;

namespace Voucha.Client.Core.Posts;

public sealed partial class PostComposeViewModel
{
  public async Task SeedExperienceTopicAsync(string topicId, CancellationToken cancellationToken = default)
  {
    if (experienceClient is null || !IsExperienceType || !Guid.TryParse(topicId, out _)) return;
    ResetTopicSearch();
    var generation = topicGeneration;
    try
    {
      var response = await experienceClient.FetchTopicAsync(topicId, cancellationToken).ConfigureAwait(true);
      if (generation != topicGeneration || experienceAccount != sessionStore?.Current.MemberBinding ||
          IsPublishing || experiencePublished || Fields.Topics.Count != 0 || StructuredDataJson.Length != 0) return;
      var topic = response.Topic;
      if (topic.ExperienceTemplateKey is { } key && ExperienceTemplateTexts.Templates.ContainsKey(key))
        ExperienceTemplateKey = key;
      Fields.AddTopic(topic);
      RefreshExperience();
    }
    catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or HttpRequestException
        or OperationCanceledException or InvalidOperationException)
    {
      if (generation != topicGeneration) return;
      TopicSearchFailed = true;
      RefreshExperience();
    }
  }

  private readonly CursorPaginationState<Topic, string> topicPages = new(topic => topic.Id);

  public string TopicQuery { get; private set; } = "";
  public IReadOnlyList<Topic> TopicMatches => topicPages.Items.Where(IsSelectableTopic).ToArray();
  public bool NoMatchingTopics => topicPages.HasLoadedPage && !topicPages.HasMore && TopicMatches.Count == 0;
  public bool TopicSearchFailed { get; private set; }
  public bool CanLoadMoreTopics => TopicQuery.Length > 0 && topicPages.HasMore && !topicPages.IsLoading;

  private bool IsSelectableTopic(Topic topic) =>
      Fields.Topics.All(item => item.Id != topic.Id) &&
      (Fields.Topics.Count > 0 || Fields.Template.Length == 0 || topic.ExperienceTemplateKey == Fields.Template);

  private void ResetTopicSearch()
  {
    topicGeneration++;
    topicPages.Reset();
    TopicQuery = "";
    TopicSearchFailed = false;
  }

  public Task SearchExperienceTopicsAsync(string? query, CancellationToken cancellationToken = default)
  {
    if (experienceClient is null || !IsExperienceType || IsPublishing || experiencePublished) return Task.CompletedTask;
    ResetTopicSearch();
    TopicQuery = query?.Trim() ?? "";
    if (TopicQuery.Length != 0) return LoadMoreExperienceTopicsAsync(cancellationToken);
    RefreshExperience();
    return Task.CompletedTask;
  }

  public async Task LoadMoreExperienceTopicsAsync(CancellationToken cancellationToken = default)
  {
    var generation = topicGeneration;
    bool Current() => generation == topicGeneration && experienceAccount == sessionStore?.Current.MemberBinding;
    if (experienceClient is null || !IsExperienceType || IsPublishing || experiencePublished || !Current() ||
        !CanLoadMoreTopics || topicPages.BeginNextPage() is not { } request) return;
    TopicSearchFailed = false;
    RefreshExperience();
    try
    {
      while (Current())
      {
        var result = await experienceClient.SearchTopicsAsync(
            new(TopicQuery, After: request.Cursor), cancellationToken).ConfigureAwait(true);
        if (!Current()) return;
        cancellationToken.ThrowIfCancellationRequested();
        var matches = result.Results.Select(reference => result.Topics.GetValueOrDefault(reference.Id ?? ""))
            .OfType<Topic>().Where(IsSelectableTopic);
        topicPages.Complete(request, matches, result.PageInfo.EndCursor, result.PageInfo.HasMorePages);
        if (topicPages.ContinueThroughEmptyPage() is not { } next) break;
        request = next;
      }
    }
    catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or HttpRequestException
        or OperationCanceledException or InvalidOperationException)
    {
      if (Current() && topicPages.Cancel(request)) TopicSearchFailed = !cancellationToken.IsCancellationRequested;
    }
    finally
    {
      if (Current()) RefreshExperience();
    }
  }
}
