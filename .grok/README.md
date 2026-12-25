# Grok configuration

Grok is a supported local assistant for this repository. It reads checked-in `AGENTS.md` files
and shared skills from [`.agents/skills/`](../.agents/skills); it does not receive copied
`AGENTS.md`, hooks, skills, or provider-specific permission files.

- No repository file registers an MCP server or grants an MCP tool. Grok imports the MCP servers
  and plugins that jongleberry/machines sets up for Claude Code, including `agent-blackboard`
  plugin journaling.
- Sandbox profiles, host-specific cache paths, and machine defaults belong in the host setup
  described by the [agent configuration ownership contract](https://github.com/jongleberry/machines/blob/main/docs/agent-config.md).
- Follow the Swift and .NET `AGENTS.md` files for native commands and boundaries. Use the
  [pr-shepherd plugin guidance](../.claude/README.md#review-workflow) when PR iteration is in
  scope.

`.grok/worktrees/` is ignored runtime state. No Vouchington web, tmux, or session hooks are part of
this client repository.
