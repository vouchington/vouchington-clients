using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

internal sealed class ReviewRatingEditor : VerticalStackLayout
{
  private readonly ReviewRatingEdits model;

  internal ReviewRatingEditor(ReviewRatingEdits model)
  {
    this.model = model;
    Spacing = 8;
    Render();
  }

  private void Render()
  {
    Children.Clear();
    if (!model.CanEdit) return;
    foreach (var row in model.Ratings)
    {
      Add(new Label { Text = UiCopy.Resolve(UiText.Verbatim(row.Topic.Name)), FontAttributes = FontAttributes.Bold });
      var scores = new HorizontalStackLayout { Spacing = 4 };
      var selected = model.Value(row.TopicId);
      foreach (var score in Enumerable.Range(1, 5))
      {
        var button = new Button { Text = score <= selected ? "★" : "☆", MinimumWidthRequest = 44 };
        SemanticProperties.SetDescription(button, UiCopy.Format(UiMessageKey.NativeSwiftReviewDisputesRating, ("rating", score)));
        button.Clicked += (_, _) =>
        {
          model.Select(row.TopicId, score);
          Render();
        };
        scores.Add(button);
      }
      Add(scores);
    }
    var save = UiCopy.Bind(new Button { IsEnabled = model.CanSave }, Button.TextProperty, UiMessageKey.NativeSwiftCommonSave);
    save.Clicked += (_, _) => _ = PageLoadGuard.RunAsync(SaveAsync);
    Add(save);
    if (model.Message is { } message) Add(UiCopy.Bind(new Label(), Label.TextProperty, message));
  }

  private async Task SaveAsync()
  {
    IsEnabled = false;
    try
    {
      await model.SaveAsync().ConfigureAwait(true);
      Render();
    }
    finally
    {
      IsEnabled = true;
    }
  }
}
