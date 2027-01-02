using Voucha.Client.Core.Lists;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Controls;

public enum ReadingCardMode { Compact, Card, Inline }

public sealed class ReadingCardPicker : VerticalStackLayout
{
  public static readonly BindableProperty ModeProperty = BindableProperty.Create(
      nameof(Mode), typeof(ReadingCardMode), typeof(ReadingCardPicker), ReadingCardMode.Compact);

  public ReadingCardMode Mode
  {
    get => (ReadingCardMode)GetValue(ModeProperty);
    private set => SetValue(ModeProperty, value);
  }

  public ReadingCardPicker()
  {
    Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.ExtractedSharedViewModeDropdownViewDcc839a4));
    var options = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
    var group = $"reading-{Guid.NewGuid():N}";
    void AddOption(ReadingCardMode mode, UiMessageKey key)
    {
      var choice = UiCopy.Bind(new RadioButton { GroupName = group }, RadioButton.ContentProperty, key);
      choice.CheckedChanged += (_, args) => { if (args.Value) Mode = mode; };
      choice.IsChecked = mode == Mode;
      options.Add(choice);
    }
    AddOption(ReadingCardMode.Compact, UiMessageKey.ExtractedFeedFeedViewToggleCompact99452646);
    AddOption(ReadingCardMode.Card, UiMessageKey.ExtractedFeedFeedViewToggleCardBe3702e3);
    AddOption(ReadingCardMode.Inline, UiMessageKey.SharedNewsReadingViewInline);
    Add(options);
  }
}

public sealed class ReadingCardBody : ContentView
{
  private static readonly BindableProperty LocaleVersionProperty = BindableProperty.Create(
      "LocaleVersion", typeof(int), typeof(ReadingCardBody), 0,
      propertyChanged: static (view, _, _) => ((ReadingCardBody)view).Render());

  public ReadingCardBody()
  {
    if (UiCopy.LocaleVersion is { } version)
      SetBinding(LocaleVersionProperty, new Binding(nameof(UiLocaleVersion.Version), source: version));
  }

  public static readonly BindableProperty CardProperty = BindableProperty.Create(
      nameof(Card), typeof(ReadingCard), typeof(ReadingCardBody), null,
      propertyChanged: (view, _, _) => ((ReadingCardBody)view).Render());

  public static readonly BindableProperty ModeProperty = BindableProperty.Create(
      nameof(Mode), typeof(ReadingCardMode), typeof(ReadingCardBody), ReadingCardMode.Compact,
      propertyChanged: (view, _, _) => ((ReadingCardBody)view).Render());

  public ReadingCard? Card
  {
    get => GetValue(CardProperty) as ReadingCard;
    set => SetValue(CardProperty, value);
  }

  public ReadingCardMode Mode
  {
    get => (ReadingCardMode)GetValue(ModeProperty);
    set => SetValue(ModeProperty, value);
  }

  private void Render()
  {
    if (Card is not { } card)
    {
      Content = null;
      return;
    }
    var details = Details(card);
    if (Mode != ReadingCardMode.Compact)
      details.Add(new NativeHtmlContentView { MaxLines = Mode == ReadingCardMode.Inline ? -1 : 3, Html = card.Html, Fallback = card.Summary });
    Content = details;
  }

  internal static VerticalStackLayout Details(ReadingCard row)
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
}
