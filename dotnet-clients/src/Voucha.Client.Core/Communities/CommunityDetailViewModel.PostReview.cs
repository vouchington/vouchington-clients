using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  private const string PostContentChangedCode = "COMMUNITY_POST_CONTENT_CHANGED";

  /// <summary>A post that changed or was already decided is said so, after the section is read again.</summary>
  private async Task<bool> ReviewPostAsync(
      string postId, ReviewCommunityPostRequest request, CancellationToken cancellationToken)
  {
    var community = communityIdOrSlug;
    UiMessageKey? refusal = null;
    var reviewed = await MutateAndReloadSectionAsync(
        async () =>
        {
          try
          {
            await service.ReviewPostAsync(community, postId, request, cancellationToken).ConfigureAwait(true);
          }
          catch (VouchaApiException exception) when (exception.StatusCode == HttpStatusCode.Conflict)
          {
            refusal = exception.ErrorCode switch
            {
              PostContentChangedCode when request.Status == "rejected" => UiMessageKey.ModerationRejectPostChangedNotRejected,
              PostContentChangedCode => UiMessageKey.ExtractedCommunitiesModQueuePostChangedReviewAgain5b2e9d14,
              _ => UiMessageKey.NativeCommunitiesPostAlreadyDecided,
            };
          }
        },
        cancellationToken).ConfigureAwait(true);
    if (refusal is not { } key || !string.Equals(communityIdOrSlug, community, StringComparison.Ordinal))
    {
      return reviewed;
    }

    ErrorMessage = localization.Localize(key);
    capErrorKey = key;
    return false;
  }
}
