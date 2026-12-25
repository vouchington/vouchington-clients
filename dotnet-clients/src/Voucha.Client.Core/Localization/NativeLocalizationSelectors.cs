namespace Voucha.Client.Core.Localization;

public static class NativeLocalizationSelectors
{
  public const string Consumer = "dotnet";

  public static readonly IReadOnlyList<string> Chrome =
  [
      "admin.postgresql.*",
      "common.*",
      "extracted.*",
      "engineering.classifierRange.*",
      "engineering.requestRange.*",
      "images.uploadPreviewUnavailable",
      "moderation.communityBans.*",
      "moderation.modlog.*",
      "moderation.notices.*",
      "moderation.penaltyReviews.*",
      "moderation.reinstate.*",
      "moderation.rejectPost.*",
      "moderation.restrictions.*",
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
      "native.landingPages.*",
      "native.language.*",
      "native.legal.*",
      "native.mcpFacts.*",
      "native.moderation.*",
      "native.swift.*",
      "native.taxonomy.*",
  ];

  public static string ChromeJoined { get; } = string.Join(',', Chrome);
}
