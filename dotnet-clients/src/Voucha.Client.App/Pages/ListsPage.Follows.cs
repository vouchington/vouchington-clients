using Voucha.Client.Core.Lists;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Auth;

namespace Voucha.Client.App.Pages;

public partial class ListsPage
{
  internal async Task LoadFollowsAsync(SessionSnapshot viewer)
  {
    follows = viewModel.CreateFollows(session, viewer);
    FollowControls.Children.Clear();
    if (follows is { } model) await RefreshAsync(model, model.LoadAsync()).ConfigureAwait(true);
  }

  private async Task RefreshAsync(ListFollows model, Task update)
  {
    FollowControls.IsEnabled = false;
    await update.ConfigureAwait(true);
    if (follows != model) return;
    FollowControls.IsEnabled = true;
    FollowControls.Children.Clear();
    if (!model.Active) return;
    if (model.Error is { } error)
      FollowControls.Children.Add(UiCopy.Bind(new Label(), Label.TextProperty, error));
    if (model.PublicId is { } id)
    {
      if (model.Followed is { } followed)
        FollowControls.Children.Add(ChangeButton(model, id, !followed));
    }
    else
    {
      FollowControls.Children.Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.ExtractedListsMyListsListsYouFollow));
      var number = 0;
      foreach (var row in model.Rows)
      {
        if (row.Name is { } name)
        {
          var open = new Button { Text = UiCopy.Resolve(name), LineBreakMode = LineBreakMode.WordWrap };
          open.Clicked += (_, _) =>
          {
            if (model.Active && follows == model && !model.Busy)
              _ = Navigation.PushAsync(new ListsPage(viewModel.OpenPublicList(row.Id), session));
          };
          var line = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
          line.Add(open);
          line.Add(ChangeButton(model, row.Id, false), 1);
          FollowControls.Children.Add(line);
        }
        else
        {
          var remove = new Button { Text = UiCopy.Format(UiMessageKey.ExtractedListsMyListsUnfollowUnavailable, ("number", ++number)) };
          remove.Clicked += (_, _) => Change(model, row.Id, false);
          FollowControls.Children.Add(remove);
        }
      }
    }
    if (model.CanLoad)
    {
      var more = UiCopy.Bind(new Button(), Button.TextProperty,
          model.Error is null ? UiMessageKey.NativeSwiftCommonLoadMore : UiMessageKey.NativeCommonRetry);
      more.Clicked += (_, _) =>
      {
        if (follows == model && !model.Busy) _ = RefreshAsync(model, model.LoadAsync());
      };
      FollowControls.Children.Add(more);
    }
  }

  private Button ChangeButton(ListFollows model, string id, bool follow)
  {
    var button = UiCopy.Bind(new Button(), Button.TextProperty,
        follow ? UiMessageKey.NativeDotnetDynamicFollow : UiMessageKey.NativeDotnetDynamicUnfollow);
    button.Clicked += (_, _) => Change(model, id, follow);
    return button;
  }

  private void Change(ListFollows model, string id, bool follow)
  {
    if (follows == model && !model.Busy) _ = RefreshAsync(model, model.ChangeAsync(id, follow));
  }
}
