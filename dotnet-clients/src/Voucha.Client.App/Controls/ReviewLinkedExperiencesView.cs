using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;

namespace Voucha.Client.App.Controls;

/// <summary>The experiences under a review, each with the latest entries of its series.</summary>
public sealed class ReviewLinkedExperiencesView : VerticalStackLayout
{
  public ReviewLinkedExperiencesView(IReadOnlyList<ReviewLinkedExperienceRow> rows)
  {
    ArgumentNullException.ThrowIfNull(rows);
    Spacing = 4;
    var heading = new Label { FontAttributes = FontAttributes.Bold };
    heading.SetDynamicResource(Label.TextProperty, UiMessageKey.ExtractedPostsReviewLinkedExperiencesTitle.Value);
    SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level2);
    Children.Add(heading);
    foreach (var row in rows)
    {
      Children.Add(ExperienceSeriesLinksView.Entry(row.Link));
      Children.Add(new ExperienceSeriesLinksView { Rows = row.Series });
    }
  }
}
