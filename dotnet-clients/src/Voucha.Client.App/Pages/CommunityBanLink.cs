using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

internal static class CommunityBanLink
{
  public static Button Create()
  {
    var button = UiCopy.Bind(new Button { AutomationId = "community-personal-bans" },
        Button.TextProperty, UiMessageKey.NativeDotnetModerationBans);
    button.Clicked += (_, _) => AppLinkDispatcher.DispatchFireAndForget(new Uri("voucha://my/bans"));
    return button;
  }
}
