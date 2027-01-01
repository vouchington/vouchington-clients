using AngleSharp.Dom;

namespace Voucha.Client.Core.Content;

public static partial class NativeHtmlRenderer
{
  // A list item owns the first line outside any nested list, even when its prose follows that list.
  private static int? AppendWrapper(
      IElement wrapper,
      List<NativeHtmlBlock> blocks,
      IReadOnlySet<IElement> authoredImageAlts)
  {
    int? firstOwnBlock = null;
    var index = 1;
    var inline = new List<INode>();
    foreach (var child in wrapper.ChildNodes)
    {
      if (child is IElement item && item.LocalName == "li" && IsListElement(wrapper))
      {
        FlushParagraph();
        var marker = wrapper.LocalName == "ol" ? $"{index}. " : "- ";
        if (AppendWrapper(item, blocks, authoredImageAlts) is { } line)
          blocks[line] = new NativeHtmlBlock(NativeHtmlBlockKind.ListItem, [Text(marker), .. blocks[line].Inlines]);
        index++;
      }
      else if (child is IElement element && IsBlockElement(element))
      {
        FlushParagraph();
        if (IsWrapper(element))
        {
          var line = AppendWrapper(element, blocks, authoredImageAlts);
          firstOwnBlock ??= line;
          continue;
        }
        var start = blocks.Count;
        AppendNode(element, blocks, authoredImageAlts);
        if (!IsListElement(element) && blocks.Count > start && blocks[start].Kind != NativeHtmlBlockKind.Rule)
          firstOwnBlock ??= start;
      }
      else
      {
        inline.Add(child);
      }
    }
    FlushParagraph();
    return firstOwnBlock;

    void FlushParagraph()
    {
      if (inline.Count == 0) return;
      var start = blocks.Count;
      AddBlock(blocks, Paragraph(InlineChildren(inline)));
      if (blocks.Count > start) firstOwnBlock ??= start;
      inline.Clear();
    }
  }

  private static void AppendTable(
      IElement table,
      List<NativeHtmlBlock> blocks,
      IReadOnlySet<IElement> authoredImageAlts)
  {
    foreach (var child in table.Children)
    {
      switch (child.LocalName)
      {
        case "caption":
          AppendWrapper(child, blocks, authoredImageAlts);
          break;
        case "thead":
        case "tbody":
        case "tfoot":
          AppendTable(child, blocks, authoredImageAlts);
          break;
        case "tr":
          var runs = new List<NativeHtmlInline>();
          foreach (var cell in child.Children.Where(IsTableCell))
          {
            if (runs.Count > 0) runs.Add(Text(" | "));
            runs.AddRange(StructuredInlines(cell, authoredImageAlts));
          }
          AddBlock(blocks, Paragraph(runs));
          break;
      }
    }
  }

  private static string PreformattedText(INode node) =>
      string.Concat(node.ChildNodes.Select(child => child switch
      {
        IText text => text.Data,
        IElement element when IsUnsafeElement(element) => string.Empty,
        IElement { LocalName: "br" } => "\n",
        IElement { LocalName: "img" } image => $"[{image.GetAttribute("alt")}]",
        IElement element => PreformattedText(element),
        _ => string.Empty,
      }));

  private static bool IsWrapper(IElement element) =>
      element.LocalName is "div" or "section" or "article" or "main" or "header" or "footer" or
          "aside" or "figure" or "figcaption";

  private static bool IsBlockElement(IElement element) =>
      IsWrapper(element) || IsListElement(element) || element.LocalName is "p" or "table" or
          "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "blockquote" or "pre" or "hr";
}
