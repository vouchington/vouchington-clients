using Voucha.Client.Core.Lists;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Auth;

namespace Voucha.Client.App.Pages;

public partial class ListsPage
{
  private ListFollows? returningLibrary;
  private readonly Dictionary<string, View> removalRows = new(StringComparer.Ordinal);
  private readonly Dictionary<string, Label> removalErrors = new(StringComparer.Ordinal);

  private void ClearLibraryControls()
  {
    removalRows.Clear();
    removalErrors.Clear();
    FollowControls.Children.Clear();
  }

  private void ClearFollowControls()
  {
    ClearLibraryControls();
    PendingFeedFocus = null;
    FollowedFeedControls.Children.Clear();
    LayoutFeed(available: false, expanded: false);
  }

  internal void LeaveFollows()
  {
    returningLibrary = follows is { ShouldResumeLibrary: true } ? follows : null;
    inlineFeed = false;
    expandedFeed = null;
    follows = null;
    ClearFollowControls();
  }

  internal async Task LoadFollowsAsync(SessionSnapshot viewer)
  {
    expandedFeed = null;
    inlineFeed = false;
    var previous = returningLibrary ?? follows;
    returningLibrary = null;
    follows = viewModel.CreateFollows(session, viewer);
    if (follows is { PublicId: null } && previous is { ShouldResumeLibrary: true })
    {
      previous.RestartLibrary();
      follows = previous;
    }
    ClearFollowControls();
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
    if (!model.Active)
    {
      ClearFollowControls();
      return;
    }
    ClearLibraryControls();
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
          removalRows[row.Id] = line;
          FollowControls.Children.Add(line);
        }
        else
        {
          var remove = new Button { Text = UiCopy.Format(UiMessageKey.ExtractedListsMyListsUnfollowUnavailable, ("number", ++number)) };
          remove.IsEnabled = !model.Pending(row.Id);
          remove.Clicked += (_, _) => { if (follows == model) _ = ChangeAsync(row.Id, false); };
          removalRows[row.Id] = remove;
          FollowControls.Children.Add(remove);
        }
        AddActionError(model, row.Id);
      }
    }
    RenderFeed(model);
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

  private void AddActionError(ListFollows model, string id, View? after = null)
  {
    if (model.ActionError(id) is { } error)
    {
      var label = UiCopy.Bind(new Label(), Label.TextProperty, error);
      removalErrors[id] = label;
      if (after is null) FollowControls.Children.Add(label);
      else FollowControls.Children.Insert(FollowControls.Children.IndexOf(after) + 1, label);
    }
  }

  private Button ChangeButton(ListFollows model, string id, bool follow)
  {
    var button = UiCopy.Bind(new Button(), Button.TextProperty,
        follow ? UiMessageKey.NativeDotnetDynamicFollow : UiMessageKey.NativeDotnetDynamicUnfollow);
    button.IsEnabled = !model.Pending(id);
    button.Clicked += (_, _) => { if (follows == model) _ = ChangeAsync(id, follow); };
    return button;
  }

  internal async Task ChangeAsync(string id, bool follow)
  {
    if (follows is not { Active: true } model || model.Pending(id)) return;
    var update = model.ChangeAsync(id, follow);
    if (model.PublicId is not null)
    {
      await RefreshAsync(model, update).ConfigureAwait(true);
      return;
    }
    if (!update.IsCompleted) RefreshRemoval(model, id);
    await update.ConfigureAwait(true);
    RefreshRemoval(model, id);
  }

  private void RefreshRemoval(ListFollows model, string id)
  {
    if (follows != model) return;
    if (!model.Active)
    {
      ClearFollowControls();
      return;
    }
    if (!removalRows.TryGetValue(id, out var row)) return;
    if (removalErrors.Remove(id, out var old)) FollowControls.Children.Remove(old);
    if (!model.Rows.Any(item => item.Id == id))
    {
      RenderFeed(model);
      removalRows.Remove(id);
      FollowControls.Children.Remove(row);
      var number = 0;
      foreach (var item in model.Rows)
      {
        if (removalRows.TryGetValue(item.Id, out var view) && view is Button button)
          button.Text = UiCopy.Format(UiMessageKey.ExtractedListsMyListsUnfollowUnavailable, ("number", ++number));
      }
      return;
    }
    row.IsEnabled = !model.Pending(id);
    if (row is Grid line)
    {
      foreach (var child in line.Children.OfType<Button>()) child.IsEnabled = row.IsEnabled;
    }
    AddActionError(model, id, row);
  }
}
