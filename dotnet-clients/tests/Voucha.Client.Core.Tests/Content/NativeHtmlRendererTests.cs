using Voucha.Client.Core.Content;
using Xunit;

namespace Voucha.Client.Core.Tests.Content;

public sealed class NativeHtmlRendererTests
{
  [Fact]
  public void ParseDropsUnsafeTagsAndPreservesSafeText()
  {
    var document = NativeHtmlRenderer.Parse("<p>Hello <strong>world</strong><script>alert(1)</script></p>");

    var block = Assert.Single(document.Blocks);
    Assert.Equal(NativeHtmlBlockKind.Paragraph, block.Kind);
    Assert.Equal("Hello world", document.PlainText);
    Assert.Contains(block.Inlines, inline => inline.Text == "world" && inline.Strong);
    Assert.DoesNotContain("alert", document.PlainText, StringComparison.Ordinal);
  }

  [Fact]
  public void ParsePreservesLinksAndLists()
  {
    var document = NativeHtmlRenderer.Parse("<ol><li><a href=\"/posts/abc\">First</a></li><li>Second</li></ol>");

    Assert.Equal(2, document.Blocks.Count);
    Assert.Equal("1. First\n2. Second", document.PlainText);
    var link = Assert.Single(document.Blocks[0].Inlines, inline => inline.Kind == NativeHtmlInlineKind.Link);
    Assert.Equal("/posts/abc", link.Href);
  }

  [Fact]
  public void ParsePreservesWrappedParagraphsAndNestedLists()
  {
    var document = NativeHtmlRenderer.Parse(
        """
        <div><p>First</p><p>Second</p><ul><li>One<ol><li>Child</li></ol></li><li>Two</li></ul></div>
        """);

    Assert.Equal("First\nSecond\n- One\n1. Child\n- Two", document.PlainText);
    Assert.Equal([NativeHtmlBlockKind.Paragraph, NativeHtmlBlockKind.Paragraph, NativeHtmlBlockKind.ListItem,
        NativeHtmlBlockKind.ListItem, NativeHtmlBlockKind.ListItem], document.Blocks.Select(block => block.Kind));
  }

  [Fact]
  public void ParseKeepsInlineRunsTogetherAroundWrappedBlocks()
  {
    var document = NativeHtmlRenderer.Parse(
        """
        <article>See <a href="/posts/abc"><strong>details</strong></a><script>drop</script><section>
          <div><p>Body <img alt="Map"></p><form><p>hidden</p></form></div>
        </section>More <em>text</em> <img src="photo.jpg"></article>
        """, imageLabel: "Photo");

    Assert.Equal("See details\nBody [Map]\nMore text [Photo]", document.PlainText);
    var link = Assert.Single(document.Blocks[0].Inlines, inline => inline.Kind == NativeHtmlInlineKind.Link);
    Assert.Equal("/posts/abc", link.Href);
    Assert.True(link.Strong);
    Assert.Contains(document.Blocks[2].Inlines, inline => inline.Text == "text" && inline.Emphasis);
  }

  [Theory]
  [InlineData("<ol><li><ul><li>Child</li></ul>Parent</li><li>Next</li></ol>", "- Child\n1. Parent\n2. Next")]
  [InlineData("<ol><li><div><ul><li>Child<p>More</p></li></ul>Parent</div></li></ol>", "- Child\nMore\n1. Parent")]
  [InlineData("<ul><li>Parent<div><ul><li>Child</li></ul></div>After</li></ul>", "- Parent\n- Child\nAfter")]
  [InlineData("<ul><li>One</li><ol><li>Child</li></ol><li>Two</li></ul>", "- One\n1. Child\n- Two")]
  [InlineData("<ol>Start<li>One</li><div>Aside</div><li>Two</li></ol>", "Start\n1. One\nAside\n2. Two")]
  [InlineData("<table><caption>Prices</caption><tr><td>Price</td></tr></table>", "Prices\nPrice")]
  [InlineData("<table><tr><td>Outer<table><tr><td>A</td><td>B</td></tr></table></td></tr></table>", "Outer\nA | B")]
  [InlineData("<pre><img alt='Chart'><br>  Note</pre>", "[Chart]\n  Note")]
  [InlineData("<pre>First<br><code>  Second</code><script>drop</script></pre>", "First\n  Second")]
  [InlineData("<blockquote><ul><li>Parent<div><ol><li>Child</li></ol></div></li></ul></blockquote>", "- Parent\n1. Child")]
  public void WrappedStructuresKeepContentInOrderExactlyOnce(string html, string expected)
  {
    Assert.Equal(expected, NativeHtmlRenderer.Parse($"<div>{html}</div>").PlainText);
  }

  [Theory]
  [InlineData("<main><div><ul><li>One</li></ul></div></main>", "- One")]
  [InlineData("<article><header><p>First</p><p>Second</p></header></article>", "First\nSecond")]
  [InlineData("<footer><p>Sources</p><ol><li>Report</li></ol></footer>", "Sources\n1. Report")]
  [InlineData("<ol><li><aside><ul><li>Child</li></ul>Parent</aside></li></ol>", "- Child\n1. Parent")]
  [InlineData("<figure><img alt='Map'><figcaption>Route<script>drop</script></figcaption></figure>", "[Map]\nRoute")]
  [InlineData("<blockquote><aside><p>Note</p><p>Details</p></aside></blockquote>", "Note\nDetails")]
  public void SemanticContainersPreserveArticleBlocks(string html, string expected)
  {
    Assert.Equal(expected, NativeHtmlRenderer.Parse(html).PlainText);
  }

  [Fact]
  public void ParseCoversNativeBlockKinds()
  {
    var document = NativeHtmlRenderer.Parse(
        """
        <h3>Heading</h3>
        <blockquote>Quoted <em>line</em></blockquote>
        <pre>let x = 1</pre>
        <hr>
        <img src="/images/a.png" alt="Alt text">
        <section><span>Nested text</span></section>
        """);

    Assert.Equal(NativeHtmlBlockKind.Heading, document.Blocks[0].Kind);
    Assert.Equal(3, document.Blocks[0].Level);
    Assert.Equal(NativeHtmlBlockKind.Quote, document.Blocks[1].Kind);
    Assert.Contains(document.Blocks[1].Inlines, inline => inline.Text == "line" && inline.Emphasis);
    Assert.Equal(NativeHtmlBlockKind.Code, document.Blocks[2].Kind);
    Assert.Equal("let x = 1", document.Blocks[2].Inlines[0].Text);
    Assert.Equal(NativeHtmlBlockKind.Rule, document.Blocks[3].Kind);
    Assert.Equal(NativeHtmlBlockKind.Image, document.Blocks[4].Kind);
    Assert.Equal("/images/a.png", document.Blocks[4].ImageSource);
    Assert.Equal("Alt text", document.Blocks[4].ImageAlt);
    Assert.True(document.Blocks[4].HasAuthoredImageAlt);
    Assert.Equal(NativeHtmlBlockKind.Paragraph, document.Blocks[5].Kind);
    Assert.Equal("Nested text", document.Blocks[5].Inlines[0].Text);
  }

  [Fact]
  public void ParseDistinguishesLocalizedImageFallbackFromAuthoredAltText()
  {
    var block = Assert.Single(NativeHtmlRenderer.Parse("<img src=\"image.png\">", imageLabel: "Image").Blocks);

    Assert.Equal("Image", block.ImageAlt);
    Assert.False(block.HasAuthoredImageAlt);
  }

  [Fact]
  public void ParseCoversInlineVariants()
  {
    var document = NativeHtmlRenderer.Parse(
        """
        <p>
          <b>Bold</b><br>
          <i>Soft</i>
          <code>Code</code>
          <img alt="Logo">
          <span>Nested <strong>strong</strong></span>
          <button>Drop</button>
        </p>
        """);

    var block = Assert.Single(document.Blocks);
    Assert.Contains(block.Inlines, inline => inline.Text == "Bold" && inline.Strong);
    Assert.Contains(block.Inlines, inline => inline.Text == "\n");
    Assert.Contains(block.Inlines, inline => inline.Text == "Soft" && inline.Emphasis);
    Assert.Contains(block.Inlines, inline => inline.Kind == NativeHtmlInlineKind.Code && inline.Text == "Code");
    Assert.Contains(block.Inlines, inline => inline.Text.Contains("[Logo]", StringComparison.Ordinal));
    Assert.Contains(block.Inlines, inline => inline.Text.Contains("Nested", StringComparison.Ordinal));
    Assert.Contains(block.Inlines, inline => inline.Text == "strong" && inline.Strong);
    Assert.DoesNotContain("Drop", document.PlainText, StringComparison.Ordinal);
  }

  [Fact]
  public void ParsePreservesCollapsedWhitespaceBetweenInlineRuns()
  {
    var document = NativeHtmlRenderer.Parse("<p><strong>Bold</strong> <em>soft</em></p>");

    Assert.Equal("Bold soft", document.PlainText);
  }

  [Fact]
  public void ParsePreservesSoftBreakWhitespaceBetweenInlineRuns()
  {
    var document = NativeHtmlRenderer.Parse("<p><strong>Bold</strong>\n<em>soft</em></p>");

    Assert.Equal("Bold soft", document.PlainText);
  }

  [Fact]
  public void ParseFiltersUnsafeChildrenInsideLinks()
  {
    var document = NativeHtmlRenderer.Parse("<p><a href=\"https://example.test\"><script>alert(1)</script>safe</a></p>");

    var block = Assert.Single(document.Blocks);
    var link = Assert.Single(block.Inlines);
    Assert.Equal(NativeHtmlInlineKind.Link, link.Kind);
    Assert.Equal("safe", link.Text);
    Assert.Equal("https://example.test", link.Href);
  }

  [Fact]
  public void ParseDropsResourceLoadingUnsafeTags()
  {
    var document = NativeHtmlRenderer.Parse(
        "<p>safe</p><svg><text>drop</text></svg><object>drop</object><template>drop</template>");

    Assert.Equal("safe", document.PlainText);
  }

  [Fact]
  public void ParsePreservesBlockquoteParagraphBreaks()
  {
    var document = NativeHtmlRenderer.Parse("<blockquote><p>one</p><p>two</p></blockquote>");

    Assert.Equal("one\ntwo", document.PlainText);
  }

  [Fact]
  public void ParsePreservesBlockquoteListStructure()
  {
    var document = NativeHtmlRenderer.Parse("<blockquote><ul><li>one</li><li>two</li></ul></blockquote>");

    Assert.Equal("- one\n- two", document.PlainText);
  }

  [Fact]
  public void ParsePreservesNestedListItemBoundaries()
  {
    var document = NativeHtmlRenderer.Parse("<ul><li>parent<ul><li>child</li></ul></li></ul>");

    Assert.Equal("- parent\n- child", document.PlainText);
  }

  [Fact]
  public void ParsePreservesTableCellBoundaries()
  {
    var document = NativeHtmlRenderer.Parse("<table><tr><th>A</th><th>B</th></tr><tr><td>1</td><td>2</td></tr></table>");

    Assert.Equal("A | B\n1 | 2", document.PlainText);
  }

  [Fact]
  public void ParsePreservesCodeBlockIndentation()
  {
    var document = NativeHtmlRenderer.Parse("<pre><code>  first\n    second\n</code></pre>");

    var block = Assert.Single(document.Blocks);
    Assert.Equal("  first\n    second", block.Inlines[0].Text);
  }

  [Fact]
  public void ParseWrapsLooseTextAndUsesFallbackWhenAllHtmlIsUnsafe()
  {
    var loose = NativeHtmlRenderer.Parse("loose text");
    var unsafeOnly = NativeHtmlRenderer.Parse("<script>alert(1)</script>", "fallback text");
    var blank = NativeHtmlRenderer.Parse(" ");

    Assert.Equal("loose text", loose.PlainText);
    Assert.Equal("fallback text", unsafeOnly.PlainText);
    Assert.Empty(blank.Blocks);
  }

  [Fact]
  public void ParseUsesFallbackWhenHtmlIsBlank()
  {
    var document = NativeHtmlRenderer.Parse("", "raw markdown");

    var block = Assert.Single(document.Blocks);
    Assert.Equal(NativeHtmlBlockKind.Paragraph, block.Kind);
    Assert.Equal("raw markdown", document.PlainText);
  }

  [Fact]
  public void ParseUsesFallbackWhenSafeWrapperHasNoVisibleContent()
  {
    var document = NativeHtmlRenderer.Parse("<p><script>alert(1)</script></p>", "raw markdown");

    var block = Assert.Single(document.Blocks);
    Assert.Equal(NativeHtmlBlockKind.Paragraph, block.Kind);
    Assert.Equal("raw markdown", document.PlainText);
  }
}
