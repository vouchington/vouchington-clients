using AngleSharp.Dom;

namespace Voucha.Client.Core.Content;

public static partial class NativeHtmlRenderer
{
  private static void AppendWrapper(
      IElement wrapper,
      List<NativeHtmlBlock> blocks,
      IReadOnlySet<IElement> authoredImageAlts)
  {
    var inline = new List<INode>();
    foreach (var child in wrapper.ChildNodes)
    {
      if (child is IElement element && IsBlockElement(element))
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
      AddBlock(blocks, Paragraph(InlineChildren(inline, skipNestedLists: false)));
      inline.Clear();
    }
  }

  private static bool IsBlockElement(IElement element) =>
      IsStructuredChild(element) ||
      element.TagName.ToUpperInvariant() is "H1" or "H2" or "H3" or "H4" or "H5" or "H6" or "BLOCKQUOTE" or "PRE" or "HR";
}
