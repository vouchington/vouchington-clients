import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { mkdirSync, mkdtempSync, readFileSync, rmSync, symlinkSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import test from 'node:test'

const script = new URL(
  '../.github/actions/setup-mise-toolchain/install-pinned-tool.sh',
  import.meta.url,
).pathname
const stub = new URL('./fixtures/mise-install-retry/mise-stub.sh', import.meta.url).pathname
const corruptPkg =
  'mise swift@6.4.2 Could not unarchive /x/swift-6.4.2-RELEASE-osx.pkg (cpio read error: bad file format)'

function run({ tool, output, failCalls }) {
  const root = mkdtempSync(join(tmpdir(), 'mise-install-retry-'))
  try {
    const bin = join(root, 'bin')
    mkdirSync(bin)
    symlinkSync(stub, join(bin, 'mise'))
    const counter = join(root, 'calls')
    const result = spawnSync('bash', [script, tool, '6.4.2'], {
      encoding: 'utf8',
      env: {
        ...process.env,
        PATH: `${bin}:${process.env.PATH}`,
        MISE_DATA_DIR: join(root, 'mise-data'),
        STUB_COUNTER: counter,
        STUB_FAIL_CALLS: String(failCalls),
        STUB_FAIL_OUTPUT: output,
      },
    })
    const calls = readFileSync(counter, 'utf8').split('\n').filter(Boolean)
    return { status: result.status, calls }
  } finally {
    rmSync(root, { recursive: true, force: true })
  }
}

test('deletes a corrupt Swift package download and installs once more', () => {
  const { status, calls } = run({ tool: 'swift', output: corruptPkg, failCalls: 1 })
  assert.equal(status, 0)
  assert.deepEqual(calls, ['install swift@6.4.2', 'install swift@6.4.2'])
})

test('fails after the second corrupt download', () => {
  const { status, calls } = run({ tool: 'swift', output: corruptPkg, failCalls: 99 })
  assert.notEqual(status, 0)
  assert.equal(calls.length, 2)
})

test('does not retry any other Swift install failure', () => {
  const { status, calls } = run({ tool: 'swift', output: 'HTTP status 404', failCalls: 99 })
  assert.equal(status, 1)
  assert.equal(calls.length, 1)
})

test('does not retry a .NET install failure', () => {
  const { status, calls } = run({ tool: 'dotnet', output: corruptPkg, failCalls: 99 })
  assert.equal(status, 1)
  assert.equal(calls.length, 1)
})
