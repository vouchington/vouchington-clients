using AngleSharp.Dom;

namespace Voucha.Client.Core.Content;

public static partial class NativeHtmlRenderer
{
  private static void AppendWrapper(
      IElement wrapper,
      List<NativeHtmlBlock> blocks,
      IReadOnlySet<IElement> authoredImageAlts)
  {
    var index = 1;
    var inline = new List<INode>();
    foreach (var child in wrapper.ChildNodes)
    {
      if (child is IElement item && item.LocalName == "li" && IsListElement(wrapper))
      {
        FlushParagraph();
        var marker = wrapper.LocalName == "ol" ? $"{index}. " : "- ";
        AppendListItem(item, marker, blocks, authoredImageAlts);
        index++;
      }
      else if (child is IElement element && IsBlockElement(element))
      {
        FlushParagraph();
        AppendNode(element, blocks, authoredImageAlts);
      }
      else
      {
        inline.Add(child);
      }
    }
    FlushParagraph();

    void FlushParagraph()
    {
      if (inline.Count == 0) return;
      AddBlock(blocks, Paragraph(InlineChildren(inline)));
      inline.Clear();
    }
  }

  private static void AppendListItem(
      IElement item,
      string marker,
      List<NativeHtmlBlock> blocks,
      IReadOnlySet<IElement> authoredImageAlts)
  {
    var start = blocks.Count;
    AppendWrapper(item, blocks, authoredImageAlts);
    if (start == blocks.Count || blocks[start].Kind is NativeHtmlBlockKind.ListItem or NativeHtmlBlockKind.Rule) return;
    blocks[start] = new NativeHtmlBlock(NativeHtmlBlockKind.ListItem, [Text(marker), .. blocks[start].Inlines]);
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

  private static bool IsBlockElement(IElement element) =>
      element.LocalName is "p" or "div" or "section" or "article" or "ul" or "ol" or "table" or
          "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "blockquote" or "pre" or "hr";
}
