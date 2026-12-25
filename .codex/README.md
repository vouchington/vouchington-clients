# Codex configuration

Codex reads the checked-in `AGENTS.md` files directly. Do not add a CLAUDE.md fallback. Local skill
overlays live under [`.agents/skills/`](../.agents/skills).

No repository file installs a plugin or registers an MCP server. jongleberry/machines'
`linux/install-dependencies.sh` and `macos/install-dependencies.sh` add the `ratchet-stack`
marketplace for Codex and install its plugins, including `pr-shepherd@ratchet-stack`,
`ratchet-code@ratchet-stack`, `agent-blackboard@ratchet-stack`, and
`agent-journaling@ratchet-stack`. Its `./diagnose-agents.sh --repo <worktree>` checks the
configuration.

Verify the marketplace and plugin names before invoking an overlay:

```sh
codex plugin marketplace list
codex plugin list
```

If a required plugin is unavailable, stop and report it rather than applying the local overlay
alone. Use the local Swift or .NET test-authoring overlay only after its matching
`ratchet-code:test-authoring` skill is available. Machine sandbox, model, approval-mode, and startup
defaults belong in the host setup described by the [agent configuration ownership
contract](https://github.com/jongleberry/machines/blob/main/docs/agent-config.md).
