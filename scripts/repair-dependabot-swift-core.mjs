// Stages a core Swift bump into the downstream locks and the Apple privacy inventory, in the
// private index named by GIT_INDEX_FILE. The head is read as inert data and never checked out.
import { execFileSync } from 'node:child_process'
import { resolve } from 'node:path'
import { isDeepStrictEqual } from 'node:util'
import { fileURLToPath } from 'node:url'
import {
  assertion,
  PRIVACY_INVENTORY_PATH,
  REVISION,
  SEMVER,
  SHA1,
  SWIFT_CORE_DOWNSTREAM_RESOLVED_PATHS,
  SWIFT_CORE_RESOLVED_PATH,
} from './swift-repair-common.mjs'

const run = (command, args, input) =>
  execFileSync(command, args, { encoding: 'utf8', input, maxBuffer: 16 * 1024 * 1024 })
const git = (args, input) => run('git', args, input)
const readBlob = (commit, path) => git(['cat-file', 'blob', `${commit}:${path}`])

function pinsByIdentity(source, path) {
  const { pins } = JSON.parse(source)
  assertion(Array.isArray(pins) && pins.length > 0, `${path} has no pins`)
  const result = new Map(pins.map(pin => [pin.identity, pin]))
  assertion(result.size === pins.length, `${path} repeats a package identity`)
  return result
}

function assertVersionPin(pin, path) {
  assertion(
    /^[a-z0-9._-]+$/u.test(pin.identity) &&
      isDeepStrictEqual(Object.keys(pin.state ?? {}).toSorted(), ['revision', 'version']) &&
      REVISION.test(pin.state.revision) &&
      SEMVER.test(pin.state.version),
    `${path} must pin ${pin.identity} to one version and revision`,
  )
}

// Returns the core pins that changed. A bump that adds or removes a package needs a person.
function changedPins(before, after) {
  assertion(
    isDeepStrictEqual([...before.keys()].toSorted(), [...after.keys()].toSorted()),
    'the core bump adds or removes a package identity; repair it by hand',
  )
  return [...after.values()].flatMap(pin => {
    const previous = before.get(pin.identity)
    assertion(previous.location === pin.location, `the core bump moves ${pin.identity}`)
    assertVersionPin(previous, SWIFT_CORE_RESOLVED_PATH)
    assertVersionPin(pin, SWIFT_CORE_RESOLVED_PATH)
    return isDeepStrictEqual(previous.state, pin.state) ? [] : [{ previous, pin }]
  })
}

function upstreamRepository(location) {
  const match =
    /^https:\/\/github\.com\/([A-Za-z0-9-]+\/[A-Za-z0-9_-][A-Za-z0-9_.-]*?)(?:\.git)?$/u.exec(
      location,
    )
  assertion(match, `upstream checks need a GitHub package location: ${location}`)
  return match[1]
}

function privacyManifests(repository, revision) {
  const tree = JSON.parse(
    run('gh', ['api', `repos/${repository}/git/trees/${revision}?recursive=1`]),
  )
  assertion(tree.truncated === false, `the ${repository} file listing is incomplete`)
  return tree.tree
    .filter(entry => /(?:^|\/)PrivacyInfo\.xcprivacy$/u.test(entry.path))
    .map(entry => `${entry.path} ${entry.mode} ${entry.sha}`)
    .toSorted()
}

function verifyUpstream({ previous, pin }) {
  const repository = upstreamRepository(pin.location)
  const tagged = run('gh', [
    'api',
    `repos/${repository}/commits/${pin.state.version}`,
    '--jq',
    '.sha',
  ]).trim()
  assertion(
    tagged === pin.state.revision,
    `${pin.identity} ${pin.state.version} does not resolve to the pinned revision`,
  )
  assertion(
    isDeepStrictEqual(
      privacyManifests(repository, previous.state.revision),
      privacyManifests(repository, pin.state.revision),
    ),
    `${pin.identity} changes its PrivacyInfo.xcprivacy; review the privacy inventory by hand`,
  )
}

// Edits the state block in place so SwiftPM's own formatting survives.
export function syncResolved(source, corePins, path) {
  const expected = JSON.parse(source)
  let result = source
  for (const pin of expected.pins) {
    const core = corePins.get(pin.identity)
    if (core?.location !== pin.location || isDeepStrictEqual(core.state, pin.state)) continue
    assertVersionPin(pin, path)
    const block = new RegExp(
      `("identity"\\s*:\\s*"${pin.identity.replaceAll('.', '\\.')}"[^{}]*"state"\\s*:\\s*)(\\{[^{}]*\\})`,
      'u',
    )
    result = result.replace(block, (_, prefix, state) => {
      const next = state
        .replace(pin.state.revision, core.state.revision)
        .replace(`"${pin.state.version}"`, `"${core.state.version}"`)
      return `${prefix}${next}`
    })
    pin.state = { ...pin.state, ...core.state }
  }
  assertion(
    isDeepStrictEqual(JSON.parse(result), expected),
    `could not rewrite the pins in ${path}`,
  )
  return result
}

const cells = line => line.split('|').slice(1, -1)

// Keeps the Markdown table aligned the way the formatter requires when a version changes length.
function alignVersionColumn(lines, row) {
  let start = row
  while (lines[start - 1]?.startsWith('|')) start -= 1
  let end = row
  while (lines[end + 1]?.startsWith('|')) end += 1
  const table = lines.slice(start, end + 1).map(cells)
  const isRule = value => /^ *-+ *$/u.test(value)
  const width = Math.max(...table.filter(c => !isRule(c[1])).map(c => c[1].trim().length))
  for (const [offset, columns] of table.entries()) {
    const value = isRule(columns[1]) ? '-'.repeat(width) : columns[1].trim().padEnd(width)
    columns[1] = ` ${value} `
    lines[start + offset] = `|${columns.join('|')}|`
  }
}

export function syncPrivacyInventory(source, changes) {
  let lines = source.split('\n')
  for (const { previous, pin } of changes) {
    const rows = lines.flatMap((line, index) =>
      line.startsWith('|') && cells(line)[0]?.trim().toLowerCase() === pin.identity ? [index] : [],
    )
    assertion(rows.length === 1, `the privacy inventory needs exactly one ${pin.identity} row`)
    const columns = cells(lines[rows[0]])
    const value = state => `${state.version} / \`${state.revision}\``
    assertion(
      [value(previous.state), value(pin.state)].includes(columns[1].trim()),
      `the privacy inventory ${pin.identity} row does not match the previous core pin`,
    )
    columns[1] = ` ${value(pin.state)} `
    lines[rows[0]] = `|${columns.join('|')}|`
    alignVersionColumn(lines, rows[0])
    const link = revision =>
      `https://github.com/${upstreamRepository(pin.location)}/blob/${revision}/`
    lines = lines
      .join('\n')
      .replaceAll(link(previous.state.revision), link(pin.state.revision))
      .split('\n')
  }
  return lines.join('\n')
}

function stage(path, source) {
  assertion(
    git(['ls-files', '--stage', '--', path]).startsWith('100644 '),
    `invalid mode for ${path}`,
  )
  const blob = git(['hash-object', '-w', '--stdin'], source).trim()
  git(['update-index', '--cacheinfo', `100644,${blob},${path}`])
}

export function stageCoreRepair(baseSha, headSha) {
  assertion(process.env.GIT_INDEX_FILE, 'repair requires a private index')
  assertion(SHA1.test(baseSha) && SHA1.test(headSha), 'base and head must be full commit SHAs')
  // The merge base is what Dependabot bumped from, even after the default branch moves.
  const mergeBase = git(['merge-base', baseSha, headSha]).trim()
  const before = pinsByIdentity(readBlob(mergeBase, SWIFT_CORE_RESOLVED_PATH), 'trusted core lock')
  const after = pinsByIdentity(readBlob(headSha, SWIFT_CORE_RESOLVED_PATH), 'core lock')
  const changes = changedPins(before, after)
  changes.forEach(verifyUpstream)
  for (const path of SWIFT_CORE_DOWNSTREAM_RESOLVED_PATHS)
    stage(path, syncResolved(readBlob(headSha, path), after, path))
  stage(
    PRIVACY_INVENTORY_PATH,
    syncPrivacyInventory(readBlob(headSha, PRIVACY_INVENTORY_PATH), changes),
  )
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    stageCoreRepair(...process.argv.slice(2))
  } catch (error) {
    process.stderr.write(`::error::${error.message}\n`)
    process.exitCode = 1
  }
}
