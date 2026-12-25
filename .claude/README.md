# Claude Code configuration

No repository file registers an MCP server, plugin, marketplace, or MCP tool approval.
Journal through the `agent-blackboard` plugin and the `agent-journaling` skills, which
[jongleberry/machines](https://github.com/jongleberry/machines/blob/main/docs/agent-config.md) enables in user settings.

Use Claude Code v2.1.281 or later for this repository's `AGENTS.md` instructions. Direct
`AGENTS.md` loading began in v2.1.277, but earlier versions could miss it in some sessions,
including Amazon Bedrock or sessions with telemetry disabled. Check `claude --version` and confirm
the repository's `AGENTS.md` appears in `/context` before working. See the
[Claude Code instruction-file guide](https://code.claude.com/docs/en/memory#when-agents-md-support-is-unavailable).

If you keep a local `CLAUDE.local.md`, Claude Code's default instruction setting loads that file
instead of `AGENTS.md`. Remove the local file or set Project instructions to
`claude-md-and-agents-md` in `/config`, then confirm that `/context` includes the root and scoped
native-client `AGENTS.md` files as you work in those directories.

## Workflow plugins

jongleberry/machines registers the `ratchet-stack` marketplace in each machine's user settings and
enables its plugins, including `pr-shepherd@ratchet-stack`, `ratchet-code@ratchet-stack`,
`agent-blackboard@ratchet-stack`, and `agent-journaling@ratchet-stack` (run `./configure-agents.sh`
there, then `./diagnose-agents.sh --repo <worktree>`). If a plugin is missing, rerun the machine
configuration or install it by hand into user scope, never project scope, which would write a
declaration into this repository:

```sh
claude plugin marketplace add jongleberry/ratchet-stack --scope user
claude plugin install pr-shepherd@ratchet-stack --scope user
claude plugin install ratchet-code@ratchet-stack --scope user
claude plugin install agent-blackboard@ratchet-stack --scope user
claude plugin install agent-journaling@ratchet-stack --scope user
```

Confirm with `claude plugin marketplace list`, `claude plugin list`, and
`claude plugin details <plugin>@<marketplace>`. The local Swift and .NET test-authoring files are
thin overlays: they must load the `ratchet-code:test-authoring` skill and read its matching
`references/swift.md` or `references/dotnet.md` first, then apply the client's `AGENTS.md` and
README guidance. If the canonical plugin is unavailable, stop and report
the prerequisite instead of using the overlay alone.

### Review workflow

Use `pr-shepherd@ratchet-stack` for PR creation or iteration only when the user requests that review
workflow. Its repository guidance is portable; it does not install Vouchington web, tmux, session,
or post-edit hooks in this client checkout.

`/shepherd`, `/plan` and `/fix` comments now go to the owner's triage loop.

Session ids, agent names, and parent-session ids remain explicit journal inputs; the server must
not infer them. Plugins, marketplaces, MCP servers, MCP tool approvals, and machine sandbox, model,
permission-mode, and startup defaults belong in the host setup described by the [agent
configuration ownership contract](https://github.com/jongleberry/machines/blob/main/docs/agent-config.md).
