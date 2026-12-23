import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { mkdirSync, mkdtempSync, readFileSync, rmSync, symlinkSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import test from 'node:test'

const script = new URL('../scripts/resolve-swift-packages.sh', import.meta.url).pathname
const stub = new URL('./fixtures/resolve-swift-packages/xcodebuild-stub.sh', import.meta.url)
  .pathname

function run({ output, failCalls }) {
  const root = mkdtempSync(join(tmpdir(), 'resolve-swift-packages-'))
  try {
    const bin = join(root, 'bin')
    mkdirSync(bin)
    symlinkSync(stub, join(bin, 'xcodebuild'))
    const counter = join(root, 'calls')
    const result = spawnSync('bash', [script, 'Voucha.xcodeproj', join(root, 'clones')], {
      encoding: 'utf8',
      env: {
        ...process.env,
        PATH: `${bin}:${process.env.PATH}`,
        RESOLVE_SWIFT_PACKAGES_RETRY_DELAY_SECONDS: '0',
        STUB_COUNTER: counter,
        STUB_FAIL_CALLS: String(failCalls),
        STUB_FAIL_OUTPUT: output,
      },
    })
    const calls = readFileSync(counter, 'utf8').split('\n').filter(Boolean).length
    return { status: result.status, calls }
  } finally {
    rmSync(root, { recursive: true, force: true })
  }
}

test('retries an HTTP 5xx binary artifact download and then succeeds', () => {
  const { status, calls } = run({ output: 'badResponseStatusCode(504)', failCalls: 1 })
  assert.equal(status, 0)
  assert.equal(calls, 2)
})

test('fails on the first attempt for an HTTP 4xx download', () => {
  const { status, calls } = run({ output: 'badResponseStatusCode(404)', failCalls: 99 })
  assert.equal(status, 1)
  assert.equal(calls, 1)
})
