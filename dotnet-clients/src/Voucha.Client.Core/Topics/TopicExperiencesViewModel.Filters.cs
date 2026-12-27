namespace Voucha.Client.Core.Topics;

public sealed partial class TopicExperiencesViewModel
{
  private string? query;
  private string? searchText;
  private bool hot;

  public string? SearchText
  {
    get => searchText;
    set => SetProperty(ref searchText, value);
  }

  public bool Hot
  {
    get => hot;
    private set => SetProperty(ref hot, value);
  }

  public Task ApplyFiltersAsync(bool sortByHot, CancellationToken cancellationToken = default)
  {
    var text = string.IsNullOrWhiteSpace(SearchText) ? null : SearchText.Trim();
    if (text == query && sortByHot == Hot) return Task.CompletedTask;
    query = text;
    Hot = sortByHot;
    ResetList();
    return LoadMoreAsync(cancellationToken);
  }

  private void ResetFilters()
  {
    query = null;
    SearchText = null;
    Hot = false;
  }
}
