namespace Voucha.Client.Core.Localization;

public static class NativeLocalizationSelectors
{
  public const string Consumer = "dotnet";

  public static readonly IReadOnlyList<string> Chrome =
  [
      "admin.postgresql.*",
      "common.*",
      "evals.*",
      "extracted.*",
      "engineering.classifierRange.*",
      "engineering.requestRange.*",
      "images.uploadPreviewUnavailable",
      "moderation.*",
      "nav.*",
      "notifications.kind.*",
      "settings.*",
      "shared.*",
      "native.common.*",
      "native.communities.*",
      "native.copyrightNotices.*",
      "native.auth.*",
      "native.authoredPost.*",
      "native.apiKeys.*",
      "native.credentials.*",
      "native.dotnet.*",
      "native.followerDistribution.*",
      "native.landingPages.*",
      "native.language.*",
      "native.legal.*",
      "native.mcpFacts.*",
      "native.membership.*",
      "native.moderation.*",
      "native.personalEvals.*",
      "native.swift.*",
      "native.taxonomy.*",
  ];

  public static string ChromeJoined { get; } = string.Join(',', Chrome);
}
