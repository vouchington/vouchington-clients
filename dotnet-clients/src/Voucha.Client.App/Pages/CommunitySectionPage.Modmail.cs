using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

public abstract partial class CommunitySectionPage
{
  private readonly VerticalStackLayout modmailHeaderPanel = new() { Spacing = 3, IsVisible = false };

  private Action? updateModmailSend;

  private void RenderModmailHeader()
  {
    updateModmailSend?.Invoke();
    modmailHeaderPanel.Children.Clear();
    modmailHeaderPanel.IsVisible = viewModel.ModmailThreadHeader is not null;
    if (viewModel.ModmailThreadHeader is not { } header) return;
    modmailHeaderPanel.Children.Add(PersonView(header.Subject));
    if (header.Assignee is { } assignee) modmailHeaderPanel.Children.Add(PersonView(assignee));
  }

  private View PersonView(CommunityModmailPersonLabel person)
  {
    var text = UiCopy.Resolve(person.Text);
    return person.ProfilePath is { } path ? LinkButton(text, path) : new Label { Text = text };
  }

  private Button LinkButton(string text, string path)
  {
    var button = new Button { Text = text, HorizontalOptions = LayoutOptions.Start };
    button.Clicked += async (_, _) => await OpenRowPathAsync(path).ConfigureAwait(true);
    return button;
  }

  private Task OpenRowPathAsync(string path) =>
      serviceProvider?.GetService(typeof(AppShell)) is AppShell shell
          ? shell.OpenNativePathAsync(path)
          : Task.CompletedTask;

  // Thread rows carry two actions (profile and thread), so each target gets its own button.
  private View ModmailRowTemplate()
  {
    var row = new VerticalStackLayout { Spacing = 3 };
    row.BindingContextChanged += (_, _) => RenderModmailRow(row);
    return row;
  }

  private void RenderModmailRow(VerticalStackLayout view)
  {
    view.Children.Clear();
    if (view.BindingContext is not CommunitySummaryRow row) return;
    view.Children.Add(row.Modmail?.SubjectPath is { } subjectPath
        ? LinkButton(row.Title, subjectPath)
        : new Label { Text = row.Title, FontAttributes = FontAttributes.Bold });
    var status = new HorizontalStackLayout { Spacing = 4, Children = { new Label { Text = row.Subtitle } } };
    view.Children.Add(status);
    if (row.Modmail is not { } modmail)
    {
      view.Children.Add(new Label { Text = row.Detail });
      return;
    }

    if (modmail.Assignee is { } assignee) status.Children.Add(PersonView(assignee));
    var open = LinkButton(UiCopy.Resolve(modmail.ThreadLabel), modmail.ThreadPath);
    SemanticProperties.SetDescription(open, UiCopy.Resolve(modmail.ThreadDescription));
    view.Children.Add(open);
  }
}
