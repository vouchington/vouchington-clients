using Voucha.Client.App.Controls;
using Voucha.Client.Core.Lists;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

public partial class ListsPage
{
  internal Button? PendingFeedFocus { get; private set; }
  private bool inlineFeed;
  private FollowedListFeed? expandedFeed;

  private void LayoutFeed(bool available, bool expanded)
  {
    FeedScroll.IsVisible = available;
    LibraryControls.IsVisible = !expanded;
    ListsLayout.RowDefinitions[0].Height = expanded ? GridLength.Star : GridLength.Auto;
    ListsLayout.RowDefinitions[1].Height = expanded ? GridLength.Auto : GridLength.Star;
  }

  private Button FeedToggle(ListFollows model)
  {
    var toggle = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeDotnetNewsFeedsYourFeed);
    toggle.Clicked += (_, _) =>
    {
      if (follows != model || !model.Active) return;
      expandedFeed = expandedFeed is { Active: true } ? null : model.OpenFeed();
      if (expandedFeed is { Started: false } opened) _ = RefreshFeedAsync(model, opened.LoadAsync(inlineFeed));
      else RenderFeed(model);
    };
    return toggle;
  }

  private void RenderFeed(ListFollows model, FollowedFeedRow? marked = null, int? firstNew = null)
  {
    if (follows != model) return;
    PendingFeedFocus = null;
    var controls = FollowedFeedControls.Children;
    var available = model.Active && model.PublicId is null;
    var feed = expandedFeed;
    var expanded = available && feed is { Active: true } && model.Feed == feed;
    LayoutFeed(available, expanded);
    var keep = !available ? 0 : expanded ? 2 : 1;
    while (controls.Count > keep) controls.RemoveAt(controls.Count - 1);
    if (!available) return;
    if (controls.Count == 0) controls.Add(FeedToggle(model));
    if (!expanded || feed is null) return;
    if (controls.Count == 1) controls.Add(ReadingMode(model, feed));
    else if (controls[1] is HorizontalStackLayout { Children: [CheckBox mode, _] })
      SemanticProperties.SetDescription(mode, UiCopy.Localize(UiMessageKey.SharedNewsReadingViewInline));
    var focus = firstNew is int index && index < feed.Rows.Count ? feed.Rows[index] : null;
    foreach (var row in feed.Rows)
    {
      var source = new Button { Text = UiCopy.Resolve(row.ListName), LineBreakMode = LineBreakMode.WordWrap };
      source.Clicked += (_, _) =>
      {
        if (follows == model && feed.Active && !model.Pending(row.ListId))
          _ = Navigation.PushAsync(new ListsPage(viewModel.OpenPublicList(row.ListId), session));
      };
      controls.Add(source);
      var open = new Button { Text = UiCopy.Resolve(row.Title), LineBreakMode = LineBreakMode.WordWrap };
      open.Clicked += (_, _) =>
      {
        if (follows == model && feed.Active) AppLinkDispatcher.DispatchFireAndForget(row.Target);
      };
      if (row == focus || (row == marked && !feed.IsRead(row)))
      {
        PendingFeedFocus = open;
        void FocusOnce(object? sender, EventArgs args)
        {
          open.Loaded -= FocusOnce;
          if (PendingFeedFocus != open) return;
          PendingFeedFocus = null;
          if (expandedFeed != feed || !feed.Active || !controls.Contains(open)) return;
          open.Focus();
          open.SetSemanticFocus();
        }
        open.Loaded += FocusOnce;
      }
      controls.Add(open);
      if (row.Html is not null || row.Summary is not null)
        controls.Add(new NativeHtmlContentView { MaxLines = inlineFeed ? -1 : 3, Html = row.Html, Fallback = row.Summary });
      if (row.Post is not null || row.ArticleElection is not null || row.ArticleChoice is not null)
        controls.Add(FeedDetails(row));
      if (feed.IsRead(row))
      {
        var unread = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.SharedReadBookmarkMarkUnread);
        unread.IsEnabled = !feed.Pending(row);
        unread.Clicked += (_, _) =>
        {
          if (follows == model && expandedFeed == feed) _ = RefreshFeedAsync(model, feed.MarkUnreadAsync(row), row);
        };
        controls.Add(unread);
      }
      if (feed.Error(row) is { } error) controls.Add(new Label { Text = UiCopy.Resolve(error) });
    }
    if (feed.LoadError is { } failure) controls.Add(new Label { Text = UiCopy.Resolve(failure) });
    if (feed.Loading) controls.Add(new ActivityIndicator { IsRunning = true });
    else if (feed.HasMore)
    {
      var more = UiCopy.Bind(new Button(), Button.TextProperty,
          feed.LoadError is null ? UiMessageKey.NativeSwiftCommonLoadMore : UiMessageKey.NativeCommonRetry);
      more.Clicked += (_, _) =>
      {
        if (follows == model && expandedFeed == feed) _ = LoadMoreAsync(model, feed);
      };
      controls.Add(more);
    }
    else if (feed.Rows.Count == 0)
      controls.Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.NativeDotnetListsEmptyItems));
    else controls.Add(new Label { Text = "✓" });
  }

  private HorizontalStackLayout ReadingMode(ListFollows model, FollowedListFeed feed)
  {
    var inline = new CheckBox { IsChecked = inlineFeed };
    inline.CheckedChanged += (_, args) =>
    {
      if (expandedFeed != feed || follows != model) return;
      inlineFeed = args.Value;
      RenderFeed(model);
    };
    var caption = UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.SharedNewsReadingViewInline);
    SemanticProperties.SetDescription(inline, UiCopy.Localize(UiMessageKey.SharedNewsReadingViewInline));
    return new HorizontalStackLayout { Children = { inline, caption } };
  }

  private async Task LoadMoreAsync(ListFollows model, FollowedListFeed feed)
  {
    var before = feed.Rows.Count;
    var load = feed.LoadAsync(inlineFeed);
    if (!load.IsCompleted) RenderFeed(model);
    await load.ConfigureAwait(true);
    if (expandedFeed == feed) RenderFeed(model, firstNew: before);
  }

  private static VerticalStackLayout FeedDetails(FollowedFeedRow row)
  {
    var details = new VerticalStackLayout();
    if (row.Post is { } post) details.Add(new Label { Text = UiCopy.Resolve(post.SubtitleText) });
    void AddMetric(UiMessageKey name, string value)
    {
      var line = new HorizontalStackLayout { Spacing = 6 };
      line.Add(UiCopy.Bind(new Label(), Label.TextProperty, name));
      line.Add(new Label { Text = value });
      details.Add(line);
    }
    if (row.Comments is { } comments)
    {
      var count = UiCopy.CurrentLocalization.PostCount(comments, row.CommentsCapped, "comment");
      if (row.CommentsCapped) details.Add(new Label { Text = count });
      else AddMetric(UiMessageKey.NativeSwiftCommentThreadComments, count);
    }
    if ((row.Post?.VoteCountUp ?? row.ArticleElection?.VotesCountUp) is { } up) AddMetric(UiMessageKey.NativeDotnetCsharpUp, UiCopy.FormatNumber(up));
    if ((row.Post?.VoteCountDown ?? row.ArticleElection?.VotesCountDown) is { } down) AddMetric(UiMessageKey.NativeDotnetCsharpDown, UiCopy.FormatNumber(down));
    if ((row.Post?.CurrentVoteChoice ?? row.ArticleChoice) is { } choice)
      AddMetric(UiMessageKey.ExtractedVotesSemanticVoteVote, SemanticVoteActionSheet.Label(choice));
    return details;
  }

  private async Task RefreshFeedAsync(ListFollows model, Task update, FollowedFeedRow? marked = null)
  {
    if (!update.IsCompleted) RenderFeed(model);
    await update.ConfigureAwait(true);
    RenderFeed(model, marked);
  }
}
