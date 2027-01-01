using Voucha.Client.Core.Lists;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Auth;

namespace Voucha.Client.App.Pages;

public partial class ListsPage
{
  private ListFollows? returningLibrary;

  internal void LeaveFollows()
  {
    returningLibrary = follows is { HasPendingRemoval: true } ? follows : null;
    follows = null;
    FollowControls.Children.Clear();
  }

  internal async Task LoadFollowsAsync(SessionSnapshot viewer)
  {
    var previous = returningLibrary ?? follows;
    returningLibrary = null;
    follows = viewModel.CreateFollows(session, viewer);
    if (follows is { PublicId: null } && previous is { HasPendingRemoval: true })
    {
      previous.RestartLibrary();
      follows = previous;
    }
    FollowControls.Children.Clear();
    if (follows is { } model) await RefreshAsync(model, model.LoadAsync()).ConfigureAwait(true);
  }

  private async Task RefreshAsync(ListFollows model, Task update)
  {
    if (!update.IsCompleted) RenderFollows(model);
    await update.ConfigureAwait(true);
    RenderFollows(model);
  }

  private void RenderFollows(ListFollows model)
  {
    if (follows != model) return;
    FollowControls.Children.Clear();
    if (!model.Active) return;
    if (model.LoadError is { } error)
      FollowControls.Children.Add(UiCopy.Bind(new Label(), Label.TextProperty, error));
    if (model.PublicId is { } id)
    {
      if (model.Followed is { } followed)
        FollowControls.Children.Add(ChangeButton(model, id, !followed));
      AddActionError(model, id);
    }
    else
    {
      FollowControls.Children.Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.ExtractedListsMyListsListsYouFollow));
      var number = 0;
      foreach (var row in model.Rows)
      {
        if (row.Name is { } name)
        {
          var open = new Button { IsEnabled = !model.Pending(row.Id), Text = UiCopy.Resolve(name), LineBreakMode = LineBreakMode.WordWrap };
          open.Clicked += (_, _) =>
          {
            if (model.Active && follows == model && !model.Pending(row.Id))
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
          remove.IsEnabled = !model.Pending(row.Id);
          remove.Clicked += (_, _) => Change(model, row.Id, false);
          FollowControls.Children.Add(remove);
        }
        AddActionError(model, row.Id);
      }
    }
    if (model.CanLoad)
    {
      var more = UiCopy.Bind(new Button(), Button.TextProperty,
          model.LoadError is null ? UiMessageKey.NativeSwiftCommonLoadMore : UiMessageKey.NativeCommonRetry);
      more.IsEnabled = !model.Loading;
      more.Clicked += (_, _) =>
      {
        if (follows == model && !model.Loading) _ = RefreshAsync(model, model.LoadAsync());
      };
      FollowControls.Children.Add(more);
    }
  }

  private void AddActionError(ListFollows model, string id)
  {
    if (model.ActionError(id) is { } error)
      FollowControls.Children.Add(UiCopy.Bind(new Label(), Label.TextProperty, error));
  }

  private Button ChangeButton(ListFollows model, string id, bool follow)
  {
    var button = UiCopy.Bind(new Button(), Button.TextProperty,
        follow ? UiMessageKey.NativeDotnetDynamicFollow : UiMessageKey.NativeDotnetDynamicUnfollow);
    button.IsEnabled = !model.Pending(id);
    button.Clicked += (_, _) => Change(model, id, follow);
    return button;
  }

  private void Change(ListFollows model, string id, bool follow)
  {
    if (follows == model && !model.Pending(id)) _ = RefreshAsync(model, model.ChangeAsync(id, follow));
  }
}
