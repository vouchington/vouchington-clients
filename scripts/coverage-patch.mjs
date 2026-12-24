// pnpm run coverage:{dotnet-core,swift}[:local]. `pnpm run` puts `no-mistakes` on PATH.
import { execFileSync } from 'node:child_process'
import { existsSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

import { coveragePatchAreas, coveragePatchConfig } from './coverage-patch-config.mjs'

const [area, mode] = process.argv.slice(2)
if (!Object.hasOwn(coveragePatchAreas, area) || ![undefined, '--advisory'].includes(mode)) {
  throw new Error('Usage: coverage-patch.mjs <dotnet-core|swift> [--advisory]')
}
const advisory = mode === '--advisory'

// The Swift gate never guesses a base: CI must pass the pull request's.
function requiredBaseSha() {
  const sha = process.env.BASE_SHA
  if (!/^[0-9a-f]{40}$/.test(sha ?? '')) {
    throw new Error('BASE_SHA must be the 40-character pull-request base SHA')
  }
  try {
    execFileSync('git', ['cat-file', '-e', `${sha}^{commit}`], { stdio: 'ignore' })
  } catch {
    throw new Error('BASE_SHA must identify a commit in the repository')
  }
  return sha
}

const base =
  area === 'swift' && !advisory ? requiredBaseSha() : process.env.COVERAGE_BASE || 'origin/main'
const head = process.env.COVERAGE_HEAD || 'HEAD'
// A local advisory run reads whichever reports exist; CI requires every one.
const { lcovFiles } = coveragePatchAreas[area]
const reports = advisory ? lcovFiles.filter(path => existsSync(path)) : lcovFiles

if (reports.length === 0) {
  console.log(`coverage-patch: no LCOV report for ${area}; skipping the advisory check.`)
} else {
  const directory = mkdtempSync(join(tmpdir(), 'voucha-coverage-patch-'))
  const config = join(directory, 'no-mistakes.json')
  const options = { advisory, base, head, lcovFiles: reports, root: process.cwd() }
  writeFileSync(config, JSON.stringify(coveragePatchConfig(area, options)))
  try {
    execFileSync(
      'no-mistakes',
      [
        'check',
        '--root',
        '.',
        '--config',
        config,
        '--only',
        'coverage-patch',
        '--timeout',
        '300',
        '--lock-timeout',
        '300',
        '--format',
        process.env.GITHUB_ACTIONS === 'true' ? 'github' : 'human',
      ],
      { stdio: 'inherit' },
    )
  } catch (error) {
    // A numeric status means no-mistakes ran and printed its own output.
    if (typeof error.status !== 'number') throw error
    process.exitCode = error.status
  } finally {
    rmSync(directory, { recursive: true, force: true })
  }
}
