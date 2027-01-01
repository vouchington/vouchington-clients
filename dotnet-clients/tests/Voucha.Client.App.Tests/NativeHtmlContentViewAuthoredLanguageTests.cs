using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Controls;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class NativeHtmlContentViewAuthoredLanguageTests
{
  [Theory]
  [InlineData("en", FlowDirection.LeftToRight)]
  [InlineData("ar", FlowDirection.RightToLeft)]
  [InlineData(null, FlowDirection.MatchParent)]
  [InlineData("invalid", FlowDirection.MatchParent)]
  public void DetectedBioLanguageControlsRenderedDirection(string? language, FlowDirection expected)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var view = new NativeHtmlContentView { Html = "<p>Biography</p>", DetectedLanguage = language };
    var label = Assert.IsType<Label>(Assert.Single(Assert.IsType<VerticalStackLayout>(view.Content).Children));
    Assert.Equal(expected, label.FlowDirection);
    Assert.Equal("Biography", Assert.Single(label.FormattedText.Spans).Text);
    view.DetectedLanguage = null;
    var resetLabel = Assert.IsType<Label>(Assert.Single(Assert.IsType<VerticalStackLayout>(view.Content).Children));
    Assert.Equal(FlowDirection.MatchParent, resetLabel.FlowDirection);
  }

  [Theory]
  [InlineData("div")]
  [InlineData("main")]
  public void WrappedBlocksKeepTheirLabelsAndOnlySafeLinksAreTappable(string wrapper)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var view = new NativeHtmlContentView
    {
      IsRightToLeft = true,
      Html = $"""
          <{wrapper}><p>First</p><p>Second</p><ul><li>One</li><li>Two</li></ul>
          <a href="https://example.com">Read</a> <a href="javascript:void(0)">Unsafe</a> <img alt="Map">
          </{wrapper}>
          """,
    };

    var labels = Assert.IsType<VerticalStackLayout>(view.Content).Children.Select(child => Assert.IsType<Label>(child)).ToArray();
    Assert.All(labels, label => Assert.Equal(FlowDirection.RightToLeft, label.FlowDirection));
    Assert.Equal(["First", "Second", "- One", "- Two", "Read Unsafe [Map]"],
        labels.Select(label => string.Concat(label.FormattedText.Spans.Select(span => span.Text))));
    var spans = labels[^1].FormattedText.Spans;
    Assert.Single(Assert.Single(spans, span => span.Text == "Read").GestureRecognizers);
    Assert.Empty(Assert.Single(spans, span => span.Text == "Unsafe").GestureRecognizers);
  }

  [Fact]
  public void AppliesAuthoredDirectionToRenderedContent()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var view = new NativeHtmlContentView { Fallback = "محتوى", IsRightToLeft = true };

    var stack = Assert.IsType<VerticalStackLayout>(view.Content);
    var label = Assert.IsType<Label>(Assert.Single(stack.Children));

    Assert.Equal("محتوى", Assert.Single(label.FormattedText.Spans).Text);
    Assert.Equal(FlowDirection.RightToLeft, label.FlowDirection);
  }

  [Fact]
  public void AppliesAuthoredDirectionOnlyToImageAltText()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var authored = new NativeHtmlContentView
    {
      FlowDirection = FlowDirection.LeftToRight,
      IsRightToLeft = true,
      Html = "<img src=\"https://example.com/image.jpg\" alt=\"وصف\">",
    };
    var fallback = new NativeHtmlContentView
    {
      FlowDirection = FlowDirection.LeftToRight,
      IsRightToLeft = true,
      Html = "<img src=\"https://example.com/image.jpg\">",
    };

    var authoredStack = Assert.IsType<VerticalStackLayout>(authored.Content);
    var fallbackStack = Assert.IsType<VerticalStackLayout>(fallback.Content);
    var authoredLabel = Assert.IsType<Label>(Assert.Single(authoredStack.Children));
    var fallbackLabel = Assert.IsType<Label>(Assert.Single(fallbackStack.Children));

    Assert.Equal("وصف", authoredLabel.Text);
    Assert.Equal(FlowDirection.RightToLeft, authoredLabel.FlowDirection);
    Assert.Equal(FlowDirection.MatchParent, fallbackLabel.FlowDirection);
  }
}
