#if DEBUG
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace Voucha.Client.App;

internal static partial class CatalystGuiPreflight
{
  internal const string SharedIdentityFixtureId = "swift.my.identity.default";
  internal const string EmailPreferencesFixtureId = "native.my.email-preferences.default";
  internal const string SessionFixtureId = "native.auth.session.refresh.rotated";
  internal static bool IsActive() => TryReadFixtures(out _, out _, out _);

  internal static bool TryReadFixtures(out string identityBody, out string emailPreferencesBody, out string sessionBody)
  {
    identityBody = string.Empty;
    emailPreferencesBody = string.Empty;
    sessionBody = string.Empty;
    if (!CatalystGuiLaunchOptions.FromArguments(Environment.GetCommandLineArgs()).IsActive) return false;
    var root = Environment.GetEnvironmentVariable("VOUCHA_CONTRACT_ROOT");
    if (!IsAbsoluteFixtureRoot(root)) return false;
    var fixtureRoot = Path.Combine(root!, "api-fixtures", "v1");
    try
    {
      using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(fixtureRoot, "manifest.json")));
      if (!document.RootElement.TryGetProperty("fixtures", out var fixtures)) return false;
      return TryReadFixtureBody(fixtures, fixtureRoot, SharedIdentityFixtureId, "/api/v1/my/identity", out identityBody) &&
          TryReadFixtureBody(fixtures, fixtureRoot, EmailPreferencesFixtureId, "/api/v1/my/email-preferences", out emailPreferencesBody) &&
          TryReadFixtureBody(fixtures, fixtureRoot, SessionFixtureId, "/api/v1/session", out sessionBody, "PATCH");
    }
    catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
    {
      return false;
    }
  }

  internal static Window CreateProductionWindow(IServiceProvider services)
  {
    DisablePreflightAnimations();
    return new Window(services.GetRequiredService<AppShell>());
  }

  private static void DisablePreflightAnimations()
  {
#if MACCATALYST
    UIKit.UIView.AnimationsEnabled = false;
    foreach (var window in UIKit.UIApplication.SharedApplication.Windows)
      window.Layer.RemoveAllAnimations();
#endif
  }

  private static bool TryReadFixtureBody(
      JsonElement fixtures, string fixtureRoot, string id, string path, out string body, string method = "GET")
  {
    body = string.Empty;
    foreach (var fixture in fixtures.EnumerateArray())
    {
      if (Text(fixture, "id") != id) continue;
      if (Text(fixture, "method") != method || Text(fixture, "path") != path) return false;
      if (!fixture.TryGetProperty("status", out var status) || !status.TryGetInt32(out var code) || code != 200)
        return false;
      var relative = Text(fixture, "bodyFile");
      if (relative is null || !relative.StartsWith("responses/", StringComparison.Ordinal) ||
          relative.Contains("..", StringComparison.Ordinal)) return false;
      var bodyPath = Path.GetFullPath(Path.Combine(fixtureRoot, relative));
      var rootPrefix = Path.GetFullPath(fixtureRoot) + Path.DirectorySeparatorChar;
      if (!bodyPath.StartsWith(rootPrefix, StringComparison.Ordinal) || !File.Exists(bodyPath)) return false;
      body = File.ReadAllText(bodyPath);
      return body.Length > 0;
    }

    return false;
  }

  private static bool IsAbsoluteFixtureRoot(string? root) =>
      !string.IsNullOrEmpty(root) && root.StartsWith('/') && !root.Contains("$(") && !root.Contains("..");

  private static string? Text(JsonElement fixture, string name) =>
      fixture.TryGetProperty(name, out var value) ? value.GetString() : null;
}
#endif
