using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Tags;

namespace Voucha.Client.Core.Topics;

public sealed record TopicPreviewLink(UiText Label, string? TargetPath = null, Uri? ExternalUri = null);

public sealed record TopicPreviewSection(UiText Heading, IReadOnlyList<TopicPreviewLink> Links);

public sealed partial class TopicDetailViewModel
{
  private IReadOnlyDictionary<string, EntityRelationsResponse>? previewPages;
  private int? previewLoad;

  public IReadOnlyList<TopicPreviewSection> RelationPreviews
  {
    get
    {
      if (previewPages is null || Topic is null) return [];
      var sections = new List<TopicPreviewSection>();
      foreach (var tab in TagRelationConfigs.GetTopicTagTabsForTopicType(Topic.TopicType))
      {
        if (!previewPages.TryGetValue(tab.Predicate, out var page) ||
            page is not { Results: not null, EntityRelations: not null }) continue;
        var links = new List<TopicPreviewLink>();
        foreach (var reference in page.Results)
        {
          if (reference is not { EntityType: "entity_relation", Id.Length: > 0 } ||
              !page.EntityRelations.TryGetValue(reference.Id, out var relation) ||
              relation is null || relation.Id != reference.Id || relation.SubjectId != Topic.Id ||
              relation.DeletedAt is not null) continue;
          if (PreviewLink(tab.ObjectType, relation) is { } link) links.Add(link);
        }
        if (links.Count > 0) sections.Add(new(tab.LabelText, links));
      }
      return sections;
    }
  }

  public async Task LoadRelationPreviewsAsync(CancellationToken cancellationToken = default)
  {
    if (ApiClient is null || Topic is null || State != LoadState.Loaded || !isActive || previewLoad == loadVersion) return;
    var activation = activationVersion;
    var load = loadVersion;
    previewLoad = load;
    try
    {
      var pages = await ApiClient.FetchTopicRelationPreviewsAsync(Topic.Id, cancellationToken).ConfigureAwait(true);
      if (!IsCurrentLoad(activation, load, cancellationToken)) return;
      previewPages = pages;
      OnPropertyChanged(nameof(RelationPreviews));
    }
    catch (Exception ex) when (ex is OperationCanceledException or VouchaApiException or HttpRequestException or JsonException)
    {
      // The optional aside must never replace a successfully loaded topic with an error.
      if (activation == activationVersion && load == loadVersion) previewLoad = null;
    }
  }

  private void ResetRelationPreviews()
  {
    previewLoad = null;
    previewPages = null;
    OnPropertyChanged(nameof(RelationPreviews));
  }

  private static TopicPreviewLink? PreviewLink(string objectType, EntityRelation relation)
  {
    if (relation.ObjectData is not JsonElement { ValueKind: JsonValueKind.Object } data ||
        relation.ObjectId is not { Length: > 0 } id || Text("id") != id) return null;

    string? Text(string field) =>
        data.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()?.Trim() : null;

    if (objectType == "url")
    {
      var url = Text("url");
      return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" &&
          uri.Host.Length > 0 && uri.UserInfo.Length == 0
          ? new(UiText.ProtocolValue(url), ExternalUri: uri) : null;
    }

    if (id.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('-' or '_'))) return null;
    if (objectType == "post")
    {
      var type = Text("post_type")?.Replace('_', '-');
      return type is not null && TagManagementRoutes.PostTypes.Contains(type) && Text("title") is { Length: > 0 } title
          ? new(UiText.UserContent(title), $"/{type}/{id}") : null;
    }

    var topicType = Text("topic_type");
    if (topicType is { Length: > 0 } and not ("rss_feed" or "fediverse_instance" or "topic_recommendation") &&
        !TagManagementRoutes.TopicTypes.Contains(topicType.Replace('_', '-'))) return null;
    return Text("name") is { Length: > 0 } name
        ? new(UiText.UserContent(name), NativeEntityDetailPaths.Topic(id, null, topicType)) : null;
  }
}
