using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Profiles;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Topics;

public sealed record TopicHierarchyLink(string Id, UiText Name, NativeRoutePath Target);

/// <summary>One side of the hierarchy, with its own cursor and request lifetime.</summary>
public sealed class TopicHierarchyViewModel : ObservableObject
{
  private readonly ITopicsService service;
  private readonly TopicHierarchySide side;
  private readonly IUiLocalization localization;
  private readonly HashSet<string> consumed = new(StringComparer.Ordinal);
  private int generation;
  private string? topic;
  private string? id;
  private string? after;
  private int? total;
  private bool minimum;

  internal TopicHierarchyViewModel(ITopicsService service, TopicHierarchySide side, IUiLocalization localization)
  {
    this.service = service;
    this.side = side;
    this.localization = localization;
  }

  public IReadOnlyList<TopicHierarchyLink> Links { get; private set; } = [];
  public bool HasMore => after is not null;
  public bool IsLoading { get; private set; }
  public bool HasError { get; private set; }
  public bool IsVisible => total is not null || Links.Count > 0 || HasMore;
  public string Heading
  {
    get
    {
      var label = localization.Localize(side == TopicHierarchySide.Parents
          ? UiMessageKey.SharedTopicHierarchyParents : UiMessageKey.SharedTopicHierarchyChildren);
      return total is { } count ? localization.Format(UiMessageKey.NativeDotnetProfileProfileTabCount,
          ("label", label), ("count", ProfileMetricCount.Format(count, minimum, localization))) : label;
    }
  }

  internal void OnUiLocaleChanged() => OnPropertyChanged(nameof(Heading));

  internal void Reset()
  {
    generation++;
    topic = id = after = null;
    consumed.Clear();
    total = null;
    minimum = IsLoading = HasError = false;
    Links = [];
    Notify();
  }

  internal void Begin(string topicIdOrSlug, TopicResponse response)
  {
    topic = topicIdOrSlug;
    id = response.Topic.Id;
    Append(response);
    Notify();
  }

  public async Task ContinueAsync(CancellationToken cancellationToken = default)
  {
    if (IsLoading || topic is null || after is not { } cursor) return;
    var current = generation;
    IsLoading = true;
    HasError = false;
    Notify();
    try
    {
      var response = await service.FetchTopicHierarchyAsync(topic, side, cursor, cancellationToken).ConfigureAwait(true);
      if (generation != current || cancellationToken.IsCancellationRequested) return;
      if (response.Topic.Id != id ||
          (side == TopicHierarchySide.Parents ? response.TopicParents : response.TopicChildren) is null)
      {
        HasError = true;
        return;
      }
      consumed.Add(cursor);
      Append(response);
    }
    catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or NotSupportedException)
    {
      if (generation == current && !cancellationToken.IsCancellationRequested) HasError = true;
    }
    finally
    {
      if (generation == current)
      {
        IsLoading = false;
        Notify();
      }
    }
  }

  private void Append(TopicResponse response)
  {
    var parents = side == TopicHierarchySide.Parents;
    var page = parents ? response.TopicParentsPageInfo : response.TopicChildrenPageInfo;
    var rows = parents ? response.TopicParents : response.TopicChildren;
    var next = page?.EndCursor;
    after = page?.HasMorePages == true && !string.IsNullOrWhiteSpace(next) && !consumed.Contains(next) ? next : null;
    total = (parents ? response.TopicParentsTotalCount : response.TopicChildrenTotalCount) ?? total;
    minimum = response.CountsAreMinimum ?? minimum;
    Links = Links.Concat((rows ?? []).Where(row => !string.IsNullOrWhiteSpace(row.Id)).Select(Link))
        .DistinctBy(link => link.Id, StringComparer.Ordinal).ToArray();
  }

  private static TopicHierarchyLink Link(Topic topic)
  {
    var slug = string.IsNullOrWhiteSpace(topic.Slug) ? null : topic.Slug;
    var path = NativeEntityDetailPaths.TopicPath(topic.Id, slug, topic.TopicType);
    if (topic.DefaultSubpage is "posts" or "reviews" or "experiences" or "news" or "latest" or "referral-links")
    {
      var target = NativeEntityDetailPaths.TopicPath(topic.Id, slug, topic.TopicType, topic.DefaultSubpage);
      if (NativeRouteCatalog.MatchingRoute(target.Value) is not null) path = target;
    }
    return new(topic.Id, UiText.UserContent(topic.Name), path);
  }

  private void Notify()
  {
    OnPropertyChanged(nameof(Links));
    OnPropertyChanged(nameof(Heading));
    OnPropertyChanged(nameof(IsVisible));
    OnPropertyChanged(nameof(IsLoading));
    OnPropertyChanged(nameof(HasMore));
    OnPropertyChanged(nameof(HasError));
  }
}
