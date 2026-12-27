using Voucha.Client.Core.Fediverse;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.ReferralLinks;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Controls;

/// <summary>The current viewer's prioritized links for one experience, in server order.</summary>
public sealed class ExperienceReferralLinksView : VerticalStackLayout
{
  private readonly ReferralLinksViewModel model;
  private readonly INativeExternalBrowser browser;
  private readonly string program;
  private bool closed;

  public ExperienceReferralLinksView(ReferralLinksViewModel model, INativeExternalBrowser browser, string program)
  {
    this.model = model ?? throw new ArgumentNullException(nameof(model));
    this.browser = browser ?? throw new ArgumentNullException(nameof(browser));
    this.program = program;
    Spacing = 8;
    IsVisible = false;
    model.PropertyChanged += OnChanged;
  }

  public Task LoadAsync(CancellationToken cancellationToken = default) =>
      closed || model.IsLoading ? Task.CompletedTask : model.LoadPrioritizedAsync(program, cancellationToken: cancellationToken);

  public void Close()
  {
    closed = true;
    model.PropertyChanged -= OnChanged;
    model.Dispose();
    Children.Clear();
    IsVisible = false;
  }

  private void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
  {
    if (closed || args.PropertyName is not (nameof(model.State) or nameof(model.Items))) return;
    Children.Clear();
    IsVisible = false;
    if (model.IsLoading) return;
    if (model.HasError)
    {
      var retry = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeCommonRetry);
      retry.Clicked += async (_, _) => await PageLoadGuard.RunAsync(() => LoadAsync()).ConfigureAwait(true);
      Children.Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.NativeDotnetCsharpActionFailed));
      Children.Add(retry);
    }
    foreach (var row in model.Items)
    {
      if (!string.Equals(row.ReferralProgramId, program, StringComparison.Ordinal)) continue;
      if (row.Url is not { IsAbsoluteUri: true, Scheme: "https" or "http", UserInfo.Length: 0 } url) continue;
      if (Children.Count == 0)
      {
        var heading = UiCopy.Bind(new Label { FontAttributes = FontAttributes.Bold },
            Label.TextProperty, UiMessageKey.NativeDotnetReferralLinksTitle);
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level2);
        Children.Add(heading);
      }
      if (row.HasOfficialBadge) Children.Add(new Label { Text = row.LocalizedOfficialBadge });
      var link = new Button { Text = row.Title, AutomationId = $"experience-referral-{row.Id}" };
      var error = UiCopy.Bind(new Label { IsVisible = false }, Label.TextProperty, UiMessageKey.NativeDotnetCsharpActionFailed);
      link.Clicked += async (_, _) =>
      {
        if (closed) return;
        var opened = false;
        await PageLoadGuard.RunAsync(async () =>
        {
          opened = await browser.OpenAsync(url).ConfigureAwait(true);
        }).ConfigureAwait(true);
        error.IsVisible = !opened;
      };
      Children.Add(link);
      Children.Add(new Label { Text = UiCopy.Resolve(UiText.Verbatim(url.AbsoluteUri)), LineBreakMode = LineBreakMode.TailTruncation });
      Children.Add(new Label { Text = row.Detail });
      Children.Add(error);
    }
    IsVisible = Children.Count > 0;
  }
}
