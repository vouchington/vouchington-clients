# Native member MCP facts inventory

This inventory compares the user server in `api-fixtures/v1/mcp.json` with the tool and option
pairs in `api-fixtures/v1/mcp-results.json` at producer `b744b56b9aa429dee17745eed7d7f0169db46acc`.
The server's live catalog determines which calls a member can make. A fixture only establishes an
example result shape.

## Results with native fact readers

The [Swift selector](../../swift-clients/ui/Sources/VouchaFeatures/NativeParity/NativeChatMCPFactSelection.swift)
and [.NET bridge](../../dotnet-clients/src/Voucha.Client.Core/Agent/MemberMcpToolBridge.cs)
select typed facts from validated results. In .NET, feed receipts are handled separately from
[other facts](../../dotnet-clients/src/Voucha.Client.Core/Chat/McpFactReceipt.cs).
These readers alone cannot prove that a provider delivers a receipt to a visible chat turn.

| Tool                       | Options or examples                    | Display boundary                                                                             |
| -------------------------- | -------------------------------------- | -------------------------------------------------------------------------------------------- |
| `read_my_preferences`      | `email`, `general`                     | Show the selected preference group.                                                          |
| `read_my_profile`          | `bio`, `links`                         | Keep profile text and links separate.                                                        |
| `read_feed`                | `posts`, `rss_items`, `referral_links` | Post and RSS deliveries carry identifiers. Referral facts use the program name and URL.      |
| `read_posts`               | `search`, `details`                    | The examples include Hacker News references.                                                 |
| `read_rss_feed_item`       | `list`, `details`                      | The examples include Hacker News references.                                                 |
| `get_story`                | Story members                          | This tool has no option selector.                                                            |
| `get_my_financial_profile` | Null and populated profile             | Keep missing values distinct from a zero amount.                                             |
| `manage_bookmark`          | `set`, `remove`                        | A removal can return success alone. Use the validated call arguments to identify the action. |

The two copyright result examples, `search_copyright_notices_for_association` and
`list_repeat_infringer_accounts`, belong to the legal server. Sharing a reader does not give
a member access to that server.

## Remaining user-catalog families

These calls lack canonical result examples. Before displaying facts, compare each result with
the server response and agree on the wording for that tool.

- `read_my_messages` (`list`, `get`, `messages`, `participants`)
- `manage_my_messages` (`create`, `update`, `send`, `add_participant`, `remove_participant`)
- `read_my_households` (`list`, `get`, `memberships`, `my_individual`, `invitations`, `my_invitations`) — no renderer yet
- `manage_my_households` (`create`, `delete`, `add_member`, `remove_member`, `invite`, `revoke_invitation`, `accept_invitation`, `decline_invitation`) — no renderer yet
- `read_community` (`list_item_counts`, `list_items`, `members`, `pinned_posts`, `details`)
- `read_reference_data` (`membership_plans`, `platform_stats`, `countries`, `currencies`)
- `read_topic` (`compare`, `details`, `metrics`, `experience_insights`)
- `discover_communities`
- `discover_topics` (`trending`, `search`)
- `discover_rss_feeds` (`search`, `recommended`)
- `read_rss_feed` (`details`, `crawls`, `crawl`)
- `read_rss_feed_item` (`follow_context`, `votes`)
- `read_posts` (`ancestors`, `descendants`)
- `read_hostnames`
- `read_users` (`details`, `search`)
- `read_my_review_disputes` (`list`, `get`)
- `read_my_moderation_appeals` (`list`, `get`)
- `read_my_lists` (`containing`, `items`, `get`, `list`)
- `read_my_profile` (`overview`)
- `read_my_notifications` (`list`, `unread`)
- `remove_list_content` (`list`, `item`)
- `remove_referral_link` (`activation`, `link`)
- `mark_notifications_read` (`all`, `one`)
- `edit_my_profile` (`bio`, `display_identity`, `link`)
- `edit_my_preferences` (`email`, `general`)
- `create_post`
- `act_on_post` (`edit`, `add_rating`, `edit_rating`, `delete_rating`, `share`, `send`, `read`, `unread`)
- `delete_post`
- `vote` (`set_post`, `clear_post`, `set_topic`, `clear_topic`, `set_rss_feed_item`, `clear_rss_feed_item`, `set_hostname`, `clear_hostname`, `set_user_vouch`, `clear_user_vouch`)
- `create_community`
- `participate_in_community` (`join`, `open_modmail`, `reply_modmail`)
- `leave_community`
- `apply_to_community`
- `create_content_report`
- `create_review_dispute`
- `create_moderation_appeal`
- `set_rss_feed_item_read` (`read`, `unread`)
- `share_rss_feed_item` (`share`, `send`)
- `submit_rss_feed` (`submit`, `import`, `import_status`)
- `add_entity_relation`
- `remove_entity_relation`
- `withdraw_entity_relation_vote`
- `search_web`
- `activate_referral_link`
- `add_list_item`
- `add_my_profile_link`
- `create_list`
- `create_referral_link`
- `delete_my_profile_link`
- `delete_notification`
- `get_domain_ratings`
- `get_my_cards`
- `get_my_point_valuations`
- `get_my_rewards_statuses`
- `get_my_spending`
- `get_recommended_topics`
- `get_referral_links`
- `manage_my_cards`
- `manage_my_point_valuations`
- `manage_my_rewards_statuses`
- `manage_my_spending`
- `reorder_my_profile_links`
- `request_referral_link_unfurl`
- `update_list`
- `update_my_financial_profile`
- `update_referral_link`

Keep the complete validated envelope for model continuation. Only display a fact on the account,
turn and call that produced it. A persistence retry must not dispatch the tool again.
