using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

internal sealed class ReviewRatingHost(ContentView host, ISessionStore session, VouchaApiClient client)
{
  private ReviewRatingEditor? editor;

  public void Show(PostDetailPageRow? row)
  {
    if (row is not { CanEdit: true, Post: { PostType: "review", ReviewTopicRatings.Count: > 0 } post }
        || post.CreatedById is null || post.CreatedById != session.Current.Identity?.Id)
    {
      // A thread load temporarily clears RootRow before the new detail arrives.
      if (row is not null || editor?.CanEdit != true) editor = null;
      host.Content = null;
      return;
    }

    if (editor is null || !editor.Refresh(post))
      editor = new ReviewRatingEditor(new ReviewRatingEdits(post, session, client));
    host.Content = editor;
  }
}

internal sealed class ReviewRatingEditor : VerticalStackLayout
{
  private static readonly BindableProperty LocaleVersionProperty = BindableProperty.Create(
      "LocaleVersion", typeof(int), typeof(ReviewRatingEditor), 0,
      propertyChanged: static (view, _, _) => ((ReviewRatingEditor)view).Render());
  private readonly ReviewRatingEdits model;
  private bool submitting;
  internal bool CanEdit => model.CanEdit;

  internal ReviewRatingEditor(ReviewRatingEdits model)
  {
    this.model = model;
    Spacing = 8;
    if (UiCopy.LocaleVersion is { } version)
      SetBinding(LocaleVersionProperty, new Binding(nameof(UiLocaleVersion.Version), source: version));
    Render();
  }

  internal bool Refresh(Post post)
  {
    if (!model.TryRefresh(post)) return false;
    Render();
    return true;
  }

  private void Render()
  {
    Children.Clear();
    if (!model.CanEdit) return;
    foreach (var row in model.Ratings)
    {
      Add(new Label { Text = UiCopy.Resolve(UiText.Verbatim(row.Topic.Name)), FontAttributes = FontAttributes.Bold });
      if (model.HasConflict(row.TopicId))
      {
        Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.SharedRequestErrorPostWriteConflict));
        Add(new Label { Text = UiCopy.Format(UiMessageKey.NativeSwiftReviewDisputesRating, ("rating", row.Rating)) });
      }
      var scores = new HorizontalStackLayout { Spacing = 4 };
      var selected = model.Value(row.TopicId);
      foreach (var score in Enumerable.Range(1, 5))
      {
        var button = new Button { Text = score <= selected ? "★" : "☆", MinimumWidthRequest = 44 };
        var name = UiText.Joined(" · ", [
            UiText.UserContent(row.Topic.Name),
            UiText.Localized(UiMessageKey.NativeSwiftReviewDisputesRating, ("rating", score)),
        ]);
        SemanticProperties.SetDescription(button, score == selected
            ? UiCopy.Format(UiMessageKey.NativeDotnetProfileSelectedAccessibility, ("label", name))
            : UiCopy.Resolve(name));
        button.Clicked += (_, _) =>
        {
          model.Select(row.TopicId, score);
          Render();
        };
        scores.Add(button);
      }
      Add(scores);
    }
    if (submitting)
    {
      Add(new ActivityIndicator { IsRunning = true });
      Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.NativeTaxonomyDataRequestProcessing));
      return;
    }
    var refresh = model.NeedsRefresh;
    var action = UiCopy.Bind(new Button { IsEnabled = refresh || model.CanSave }, Button.TextProperty,
        refresh ? UiMessageKey.NativeDotnetCommonRefresh : UiMessageKey.NativeSwiftCommonSave);
    action.Clicked += (_, _) => _ = PageLoadGuard.RunAsync(() => SubmitAsync(refresh));
    Add(action);
    if (model.RetryAt is { } retryAt)
    {
      var wait = retryAt.ToLocalTime().ToString("G", UiCopy.CurrentLocalization.Culture);
      Add(new Label { Text = UiCopy.Format(UiMessageKey.SharedContributionRetryAt, ("wait", wait)) });
    }
    else if (model.Message is { } message) Add(UiCopy.Bind(new Label(), Label.TextProperty, message));
  }

  private async Task SubmitAsync(bool refresh)
  {
    if (submitting) return;
    submitting = true;
    IsEnabled = false;
    try
    {
      Render();
      if (refresh) await model.RefreshAsync().ConfigureAwait(true);
      else await model.SaveAsync().ConfigureAwait(true);
    }
    finally
    {
      submitting = false;
      try { Render(); }
      finally { IsEnabled = true; }
    }
  }
}
