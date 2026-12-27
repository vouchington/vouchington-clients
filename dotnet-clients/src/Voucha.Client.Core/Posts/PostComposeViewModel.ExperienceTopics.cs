using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Posts;

public sealed partial class PostComposeViewModel
{
  public async Task SeedExperienceTopicAsync(string topicId, CancellationToken cancellationToken = default)
  {
    if (experienceClient is null || !IsExperienceType || !Guid.TryParse(topicId, out _)) return;
    var generation = ++topicGeneration;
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

  public IReadOnlyList<Topic> TopicMatches { get; private set; } = [];
  public bool NoMatchingTopics { get; private set; }
  public bool TopicSearchFailed { get; private set; }

  public async Task SearchExperienceTopicsAsync(string query, CancellationToken cancellationToken = default)
  {
    if (experienceClient is null || !IsExperienceType || IsPublishing) return;
    var generation = ++topicGeneration;
    NoMatchingTopics = TopicSearchFailed = false;
    TopicMatches = [];
    try
    {
      if (string.IsNullOrWhiteSpace(query)) return;
      var result = await experienceClient.SearchTopicsAsync(new(query.Trim()), cancellationToken).ConfigureAwait(true);
      if (generation != topicGeneration || experienceAccount != sessionStore?.Current.MemberBinding) return;
      TopicMatches = result.Results.Select(reference => result.Topics.GetValueOrDefault(reference.Id ?? ""))
          .OfType<Topic>().Where(topic => Fields.Topics.All(item => item.Id != topic.Id) &&
              (Fields.Topics.Count > 0 || Fields.Template.Length == 0 || topic.ExperienceTemplateKey == Fields.Template))
          .ToArray();
      NoMatchingTopics = TopicMatches.Count == 0;
    }
    catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or HttpRequestException or OperationCanceledException or InvalidOperationException)
    {
      if (generation == topicGeneration) TopicSearchFailed = true;
    }
    finally
    {
      if (generation == topicGeneration) RefreshExperience();
    }
  }
}
