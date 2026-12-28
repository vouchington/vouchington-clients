# Native media parity audit

This inventory records the supported media surfaces audited for
[clients #400](https://github.com/vouchington/vouchington-clients/issues/400). It is scoped to the
producer contract selected by [contracts/vouchington.json](../../contracts/vouchington.json), obtained
with `pnpm run contracts:pull`. It does not introduce another contract source or pin.

## Prior delivery

Placement consumers already landed for communities (#285), public topics (#290), friends and
profiles (#293), post/comment authors (#294), community members (#295), direct-message participants
(#297), followed topics (#298), follower-distribution recipients (#305), and moderator statistics
(#307). Profile links and avatar previews followed in #416. The later #455 slice fixed topic-logo
preview fallback visibility; #466 and #472 added absent-placement rendering evidence for members
and moderator statistics. The #406 profile-preview lifecycle tests and #284 Windows decoder tests
are separate kinds of evidence.

## Placement consumers

The following names identify test files in the owning client's UI/App test directory. Fixture names
are relative to the pulled contract's `api-fixtures/v1/responses` directory.

| Surface                                  | Representative producer fixture                                                                     | Swift evidence                                                          | .NET evidence                                                       |
| ---------------------------------------- | --------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------- | ------------------------------------------------------------------- |
| Community images and members             | `web.communities.show.default.json`, `web.communities.members.default.json`                         | `CommunityPlacementSurfaceTests`, `CommunityMemberAvatarRenderingTests` | `CommunityPlacementRenderingTests`                                  |
| Community moderator statistics           | `native.communities.moderator-stats.placement.json`, `web.communities.moderator-stats.default.json` | `CommunityModeratorStatsAvatarTests`                                    | `CommunityModeratorStatsAvatarRenderingTests`                       |
| Direct-message participants              | `native.messages.participants.default.json`                                                         | `DirectMessagesParticipantAvatarTests`                                  | `DirectMessageParticipantRenderingTests`                            |
| Friends and recommendations              | `native.users.followers.search.json`, `native.friend-recommendations.default.json`                  | `FriendsAvatarPlacementTests`, `FriendRecommendationsViewTests`         | `FriendAvatarPlacementRenderingTests`                               |
| Post/comment authors                     | `native.comments.descendants.default.json`                                                          | `PostAuthorAvatarRenderingTests`                                        | `PostAuthorAvatarRenderingTests`                                    |
| Topic lists, details and followed topics | `web.topics.show.default.json`, `native.users.profile.topics-following.first-page.json`             | `PublicTopicImageRenderingTests`, `NativeUserProfileTopicHostTests`     | `PublicTopicImageRenderingTests`, `ProfileTopicImageRenderingTests` |
| Profile links                            | `native.users.profile.default.json`                                                                 | `NativeProfileLinkPlacementTests`                                       | `FriendAvatarPlacementRenderingTests`                               |
| Follower-distribution recipients         | `swift.users.followers.default.json`                                                                | `FollowerDistributionActionsTests`                                      | `FollowerDistributionRecipientAvatarTests`                          |
| Sensitive review-queue images            | `native.moderation.review-queue.default.json`                                                       | `NativeReviewQueueMediaSurfaceTests`                                    | `ReviewQueuePageTests`                                              |

Profile community memberships use the same community placement as browse. The membership
fixture `native.users.profile.communities-member.first-page.json` has no photo. The Swift
`NativeUserProfileAvatarHostTests` combine its page with the community in
`web.communities.show.default.json`. On .NET, `ProfileViewModelScopeCollectionTests` check
the populated community and the same ID with its placement withheld. The
`ProfileTopicImageRenderingTests` check the membership row's image, name and navigation.

Topic followers and voters use public users from the same producer projection.
`NativeTopicFollowContextTests` and `TopicFollowersRenderingTests` use the user from
`swift.users.followers.default.json` in the topic context. The vote counts and membership stay
as reported on the first page. A later follower page can withdraw the avatar from both rows.
The user's name and profile link remain available.

When a follower appears again, the latest result replaces the earlier profile in both the
search results and the selected recipients. The follower tests start with the placement in
`swift.users.followers.default.json` and withhold it on a later page while retaining the image ID.
They check that the old avatar disappears and stays gone after deselection. A filtered search
that omits a selected follower keeps that selection.

The review-queue fixture supplies direct `image_id`, `placement_id`, and `placement_revision`
fields under `media_reveal.images`, rather than a nested `*_placement` object. Its reveal gate must
remain effective before any placement image is mounted. Revealed images must use the current
client's configured image host, including a custom image host.

Missing and withheld placements use the same null/absent descriptor shape at this contract. A
legacy image ID can still be present; it is not permission to construct a display URL. Anonymous
and deleted author/member cases retain their existing identity and fallback behavior. Those states
are not invented for unrelated topic or community image descriptors.

`ModerationActorSummary` exposes only a legacy profile image ID. Copyright staff-queue placements,
standalone post-image candidates, and copyright image-similarity candidates have Core contract
coverage. Their copyright workflows have no corresponding native image consumer.

The populated moderator-statistics case decodes the producer's endpoint fixture directly. The
default response still covers a moderator without an image placement. The rendered tests also
exercise withheld placement and missing-user cases.

## Selected-byte previews

| Surface               | Swift evidence                                                        | .NET evidence                                                          |
| --------------------- | --------------------------------------------------------------------- | ---------------------------------------------------------------------- |
| Profile avatar        | `ProfileViewModelImageUploadTests`, shared `LocalImagePreviewTests`   | `ProfilePageLocalAvatarPreviewTests`, `AvatarPreviewCancellationTests` |
| Topic logo/hero field | `NativeTopicLogoLocalPreviewTests`, `NativeTopicHeldImageUploadTests` | `TopicLogoLocalPreviewTests`                                           |
| Post compose          | `NativePostComposePendingImagePreviewTests`                           | `PostComposeLocalPreviewPageTests`                                     |

On Android, signed-in **Profile** uses the system picker for one image. The picker holds the
original bytes in memory and makes a bounded PNG thumbnail. A decode failure shows the localized
preview fallback. Save uploads the original file, then applies the returned image ID to the
identity. `AndroidAvatarTests` covers selection, save and session changes. `AvatarPickerBridgeTest`
covers the native stream, thumbnail and cancellation paths. Real picker and visible preview
acceptance still require an Android device or emulator.

Selected bytes and bounded thumbnails belong to the owning UI session. Replacement, cancellation,
navigation and session teardown must clear them and prevent late completion from restoring them.
Unavailable or malformed bytes retain the existing localized, accessible fallback. A successful
upload's returned ready image ID is a mutation input; persisted rendering uses the returned
placement descriptor, not that ID or the upload URL.

## Authored post attachments

Post detail, the feed, and profile post rows consume `post.images` from the viewer's post response.
The producer's `view_posts` projection joins each attachment to its live public placement and
aggregates the placement ID, revision, image ID, order and caption as `images`. A post with no
eligible attachments has an empty array. [Pinned post projection](https://github.com/vouchington/vouchington/blob/d40e1f37431ab626dba6e3fdde707bdc78b15162/backend/data-stores/psql/views/2026-03-03-posts.sql#L128-L155)

Both the authenticated batch lookup and the anonymous snapshot read the complete view row. Detail
spreads the masked row and the feed indexes the masked rows. Profile collections hydrate their
viewer-filtered IDs with the same view. A successful post edit re-reads that view before returning.
[Authenticated lookup](https://github.com/vouchington/vouchington/blob/d40e1f37431ab626dba6e3fdde707bdc78b15162/backend/services/posts/get-with-roots-batch.mts#L40-L49) ·
[Anonymous snapshot](https://github.com/vouchington/vouchington/blob/d40e1f37431ab626dba6e3fdde707bdc78b15162/backend/services/posts/anonymous-snapshot-query.mts#L67-L77) ·
[Detail response](https://github.com/vouchington/vouchington/blob/d40e1f37431ab626dba6e3fdde707bdc78b15162/backend/api/v1/posts/post-routes/post-detail-route.mts#L135-L158) ·
[Feed response](https://github.com/vouchington/vouchington/blob/d40e1f37431ab626dba6e3fdde707bdc78b15162/backend/api/v1/posts/posts-routes/posts-get.mts#L89-L120) ·
[Profile projection](https://github.com/vouchington/vouchington/blob/d40e1f37431ab626dba6e3fdde707bdc78b15162/backend/services/posts/get-batch.mts#L52-L60) ·
[Edit re-read](https://github.com/vouchington/vouchington/blob/d40e1f37431ab626dba6e3fdde707bdc78b15162/backend/services/posts/update.mts#L170-L188)

Swift and .NET use the returned placements on detail and the first thumbnail on post cards.
Staff use the separate review-queue reveal for in-review media. The current detail fixture has
no inline attachment example. The rendering tests combine its envelope with the producer's
placement fixture to exercise the native views and keep coverage for absent placements.

## Evidence limits

Portable .NET App tests inspect real control properties and preview streams, with a selected-byte
decoder seam where the portable target has no native decoder. They do not establish native bitmap
decoding or visible device pixels. `WindowsLocalImagePreviewDecoderTests` exercise the production
Windows decoder separately and must run on the supported Windows runner. Native bitmap/visible
thumbnail and device acceptance must remain explicit when reporting #400; passing portable tests
alone does not complete that acceptance.

Local verification results, unavailable platform/toolchain checks and hosted build outcomes belong
in the implementing PR's verification record. Do not infer all-surface acceptance from one earlier
merged slice or from the closure of producer #805.
