import assert from 'node:assert/strict'
import { existsSync, readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, it } from 'node:test'

// jongleberry/machines registers plugins, marketplaces, and MCP servers per machine, including the
// `agent-blackboard` plugin from `ratchet-stack`. No tracked repository file does.
const root = resolve(import.meta.dirname, '..')
const removedConfigs = [
  '.mcp.json',
  '.cursor/mcp.json',
  '.claude/settings.json',
  '.codex/config.toml',
  '.grok/config.toml',
]
const harnessFiles = [
  'AGENTS.md',
  '.claude/README.md',
  '.codex/README.md',
  '.cursor/README.md',
  '.cursor/cli.json',
  '.cursor/permissions.json',
  '.grok/README.md',
]

function read(path) {
  return readFileSync(resolve(root, path), 'utf8')
}

describe('machine-owned agent host configuration', () => {
  it('keeps no repository-level MCP registration, plugin, marketplace, or settings file', () => {
    for (const path of [
      ...removedConfigs,
      '.cursor/hooks.json',
      '.cursor/sandbox.json',
      '.grok/sandbox.toml',
      '.grok/hooks',
    ])
      assert.equal(existsSync(resolve(root, path)), false, `${path} must stay absent`)
  })

  it('keeps no agent-blackboard registration, credential, or tool grant in harness files', () => {
    // Naming the plugin is documentation; any other mention would be host wiring.
    const pluginMention = /`agent-blackboard`\s+plugin|agent-blackboard@ratchet-stack/gu
    for (const path of harnessFiles) {
      const text = read(path)
      const remainder = path.endsWith('.json') ? text : text.replace(pluginMention, '')
      // AGENTS.md keeps the fail-closed client-credential rule; host config must not wire it.
      const wiring =
        path === 'AGENTS.md' ? /agent-blackboard/u : /agent-blackboard|AGENT_BLACKBOARD/u
      assert.doesNotMatch(remainder, wiring, `${path} names it`)
      assert.doesNotMatch(
        text,
        /mcp__|mcpServers|mcp_servers|enabledMcpjsonServers|extraKnownMarketplaces|enabledPlugins/u,
        `${path} wires a server or plugin`,
      )
    }
  })

  it('names no retired MCP server, plugin, marketplace, or provisioning repository', () => {
    const retired =
      /vouchington-(?:machines|workflow)|`vouchington-tooling`|jonathanong|skills:test-authoring/u
    for (const path of [
      ...harnessFiles,
      '.agents/skills/swift-test-authoring/SKILL.md',
      '.agents/skills/dotnet-test-authoring/SKILL.md',
    ])
      assert.doesNotMatch(read(path), retired, path)
  })

  it('keeps Cursor approvals limited to native-client shell tools', () => {
    assert.deepEqual(JSON.parse(read('.cursor/cli.json')), {
      permissions: {
        allow: ['Shell(no-mistakes)', 'Shell(swift)', 'Shell(xcodebuild)', 'Shell(dotnet)'],
        deny: ['Shell(sudo)'],
      },
    })
    const permissions = JSON.parse(read('.cursor/permissions.json'))
    assert.deepEqual(Object.keys(permissions), ['autoRun'])
    assert.equal(
      permissions.autoRun.block_instructions.some(rule => rule.includes('~/')),
      false,
    )
  })

  it('requires fail-closed journaling with an explicit own session id through the machine-enabled plugin', () => {
    const instructions = read('AGENTS.md').replace(/\s+/gu, ' ')
    for (const rule of [
      /`agent-blackboard` plugin and the `agent-journaling` skills from the `ratchet-stack` marketplace/u,
      /No repository file registers an MCP server, plugin, marketplace, or MCP tool approval\./u,
      /Pass your session id explicitly: the one your harness gives you/u,
      /generate once and reuse for the whole session\. A missing id is never a reason to skip an entry\./u,
      /A subagent never uses its parent's id, which its shell can show:/u,
      /Use only the client credential supplied by `AGENT_BLACKBOARD_TOKEN` with `AGENT_BLACKBOARD_URL`;/u,
      /fail closed when either credential is missing, malformed, or unavailable, and never substitute an admin credential\./u,
    ])
      assert.match(instructions, rule)
  })

  it('points machine defaults and provisioning at the ownership contract', () => {
    for (const path of [
      '.claude/README.md',
      '.codex/README.md',
      '.cursor/README.md',
      '.grok/README.md',
    ])
      assert.match(read(path), /jongleberry\/machines\/blob\/main\/docs\/agent-config\.md/u)
  })

  it('documents user-scope plugin provisioning and reads AGENTS.md without a CLAUDE fallback', () => {
    const claude = read('.claude/README.md')
    for (const plugin of ['ratchet-code', 'agent-blackboard', 'agent-journaling'])
      assert.match(claude, new RegExp(`${plugin}@ratchet-stack`, 'u'))
    assert.doesNotMatch(claude, /vouchington-testing/u)
    assert.match(claude, /pr-shepherd@ratchet-stack/u)
    assert.match(claude, /canonical plugin is unavailable, stop/iu)
    assert.doesNotMatch(claude, /--scope project/u)
    const codex = read('.codex/README.md')
    assert.match(codex, /ratchet-code@ratchet-stack/u)
    assert.doesNotMatch(codex, /vouchington-testing/u)
    assert.match(codex, /Do not add a CLAUDE\.md fallback/u)
  })

  it('keeps native test overlays dependent on canonical testing skills', () => {
    for (const [name, canonical, guidance] of [
      ['swift-test-authoring', 'references/swift.md', 'swift-clients/AGENTS.md'],
      ['dotnet-test-authoring', 'references/dotnet.md', 'dotnet-clients/AGENTS.md'],
    ]) {
      const skill = read(`.agents/skills/${name}/SKILL.md`)
      const escapeRegExp = value => value.replace(/[.*+?^${}()|[\]\\]/gu, '\\$&')
      assert.match(skill, /ratchet-code:test-authoring/u)
      assert.match(skill, new RegExp(escapeRegExp(canonical), 'u'))
      assert.doesNotMatch(skill, /node_modules\/vouchington-tooling\/skills|vouchington-testing/u)
      assert.match(skill, new RegExp(escapeRegExp(guidance), 'u'))
      assert.match(skill, /stop and report the missing prerequisite/iu)
    }
  })

  it('keeps client-owned architecture links local and Vouchington-owned links explicit', () => {
    const swift = read('swift-clients/AGENTS.md')
    const dotnet = read('dotnet-clients/AGENTS.md')
    for (const instructions of [swift, dotnet]) {
      assert.match(
        instructions,
        /github\.com\/vouchington\/vouchington\/blob\/main\/docs\/overview\/architecture\/pagination\.md/u,
      )
      assert.match(
        instructions,
        /github\.com\/vouchington\/vouchington\/blob\/main\/docs\/overview\/architecture\/native-clients\.md/u,
      )
    }
    assert.match(dotnet, /docs\/overview\/architecture\/dotnet-deep-linking\.md/u)
    assert.match(
      dotnet,
      /github\.com\/vouchington\/vouchington\/blob\/main\/docs\/runbooks\/native-tls-pinning\.md/u,
    )
    assert.equal(
      existsSync(
        resolve(root, 'docs/overview/architecture/reference-native-clients-current-footprint.md'),
      ),
      true,
    )
    assert.equal(
      existsSync(resolve(root, 'docs/overview/architecture/dotnet-deep-linking.md')),
      true,
    )
  })

  it('ignores provider worktree state without ignoring checked-in configuration', () => {
    const gitignore = read('.gitignore')
    for (const path of [
      '.claude/worktrees/',
      '.codex/worktrees/',
      '.cursor/worktrees/',
      '.grok/worktrees/',
      '.worktrees/',
    ])
      assert.match(gitignore, new RegExp(`^${path.replaceAll('.', '\\.')}$`, 'mu'))
  })
})
