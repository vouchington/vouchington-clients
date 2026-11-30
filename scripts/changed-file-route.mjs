import { appendFileSync } from 'node:fs'
import { execFileSync } from 'node:child_process'

const fullCommitSha = /^[a-f0-9]{40}$/u

export function matchesAnyChangedPath(paths, prefixes) {
  return paths.some(path =>
    prefixes.some(prefix => (prefix.endsWith('/') ? path.startsWith(prefix) : path === prefix)),
  )
}

export function requireFullCommitSha(value, label) {
  if (!fullCommitSha.test(value ?? '')) throw new Error(`${label} must be a full commit SHA`)
  return value
}

const defaultGit = (repositoryRoot, args) =>
  execFileSync('git', args, {
    cwd: repositoryRoot,
    encoding: 'utf8',
    stdio: ['ignore', 'pipe', 'inherit'],
  })

// A merge-group entry's base_sha is the previous entry's group commit, so base_sha..head_sha is
// only that entry's diff. The queue is the last gate, so route on everything the queued ref adds
// over main: merge-base(origin/main, revision)..revision.
export function mergeGroupChangedPaths({ repositoryRoot, revision, git = defaultGit }) {
  requireFullCommitSha(revision, 'revision SHA')
  git(repositoryRoot, [
    'fetch',
    '--no-tags',
    '--depth=100',
    'origin',
    '+refs/heads/main:refs/remotes/origin/main',
  ])
  git(repositoryRoot, ['fetch', '--no-tags', '--depth=100', 'origin', revision])
  const base = git(repositoryRoot, ['merge-base', 'origin/main', revision]).trim()
  requireFullCommitSha(base, 'merge base')
  return git(repositoryRoot, ['diff', '--no-renames', '--name-only', '-z', base, revision])
    .split('\0')
    .filter(Boolean)
}

// A pull request or push diff: fetch the base into the shallow checkout, then diff base..revision.
function baseRevisionChangedPaths({ repositoryRoot, base, revision }) {
  execFileSync('git', ['fetch', '--no-tags', '--depth=1', 'origin', base], {
    cwd: repositoryRoot,
    stdio: 'inherit',
  })
  return execFileSync('git', ['diff', '--no-renames', '--name-only', '-z', base, revision], {
    cwd: repositoryRoot,
    encoding: 'utf8',
  })
    .split('\0')
    .filter(Boolean)
}

export function writeRoute(logLabel, outputs, note = '') {
  const entries = Object.entries(outputs)
  console.log(`${logLabel}: ${entries.map(([key, value]) => `${key}=${value}`).join(' ')}${note}`)
  if (process.env.GITHUB_OUTPUT) {
    appendFileSync(
      process.env.GITHUB_OUTPUT,
      entries.map(([key, value]) => `${key}=${value}\n`).join(''),
    )
  }
}

// `fallback` is the output written when the diff cannot be computed (a missing base, or a
// transient fetch refusal); it must be the value that runs the guarded jobs, so a routing failure
// costs extra jobs instead of a red run. A route with one output sets `outputKey` and a boolean
// `select`; a route with several returns an object of outputs from `select` and sets `fallback` to
// the object written when the diff cannot be computed.
export function runChangedFileRoute({
  repositoryRoot,
  select,
  logLabel,
  outputKey,
  fallback = true,
  eventName = process.env.EVENT_NAME,
  argv = process.argv,
}) {
  const [, , baseArgument, revisionArgument] = argv
  const base = requireFullCommitSha(baseArgument, 'base SHA')
  const revision = requireFullCommitSha(revisionArgument, 'revision SHA')
  let changed
  try {
    changed =
      eventName === 'merge_group'
        ? mergeGroupChangedPaths({ repositoryRoot, revision })
        : baseRevisionChangedPaths({ repositoryRoot, base, revision })
  } catch (error) {
    writeRoute(
      logLabel,
      typeof fallback === 'object' ? fallback : { [outputKey]: fallback },
      ` (diff unavailable: ${error.message})`,
    )
    return
  }
  const selected = select(changed)
  writeRoute(logLabel, typeof selected === 'object' ? selected : { [outputKey]: selected })
}
