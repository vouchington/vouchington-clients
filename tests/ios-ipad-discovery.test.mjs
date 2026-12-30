import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { mkdtempSync, readFileSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { it } from 'node:test'
import { readReusableWorkflow } from './native-workflows.mjs'
import { jobBlock, stepBlock } from './workflow-job-block.mjs'

const job = jobBlock(readReusableWorkflow('native-apple-apps'), 'build-ios-ipad')
const step = stepBlock(job, 'Start iPad Simulator for root-shell launch')
const script = step.split('run: |\n')[1]
const ipad = { name: 'iPad Air', udid: 'fixture-ipad', isAvailable: true, state: 'Shutdown' }

function discover(t, devices) {
  const dir = mkdtempSync(join(tmpdir(), 'ipad-inventory-'))
  t.after(() => rmSync(dir, { recursive: true, force: true }))
  const inventory = JSON.stringify({
    devices: {
      'com.apple.CoreSimulator.SimRuntime.iOS-26-4': [{ ...ipad, udid: 'older' }],
      'com.apple.CoreSimulator.SimRuntime.iOS-26-5': devices,
    },
  })
  const result = spawnSync(
    'bash',
    [
      '-c',
      `
    xcrun() {
      case "$*" in
        "--sdk iphonesimulator --show-sdk-version") echo 26.5 ;;
        "simctl list devices available -j")
          echo list >> "$RUNNER_TEMP/calls"
          [[ -n "$INVENTORY" ]] || return 17
          echo "$INVENTORY" ;;
        "simctl boot "*) echo "$*" >> "$RUNNER_TEMP/calls" ;;
        *) return 18 ;;
      esac
    }
    ${script}
  `,
    ],
    {
      env: {
        PATH: process.env.PATH,
        RUNNER_TEMP: dir,
        INVENTORY: devices === null ? '' : inventory,
      },
      encoding: 'utf8',
    },
  )
  assert.ifError(result.error)
  const read = name => readFileSync(join(dir, name), 'utf8').trim()
  assert.doesNotMatch(result.stdout + result.stderr, /fixture-ipad|iPad Air/u)
  return { ...result, read }
}

for (const state of ['Shutdown', 'Booted']) {
  it(`uses a single inventory for a ${state} iPad and boots only when needed`, t => {
    const result = discover(t, [
      { ...ipad, name: 'iPhone 17', udid: 'iphone' },
      { ...ipad, name: 'iPad', udid: 'bare-ipad' },
      { ...ipad, isAvailable: false, udid: 'unavailable' },
      { ...ipad, state },
    ])
    assert.equal(result.status, 0, result.stderr)
    assert.equal(
      result.read('calls'),
      state === 'Shutdown' ? 'list\nsimctl boot fixture-ipad' : 'list',
    )
    assert.equal(result.read('ipad-launch-destination'), 'platform=iOS Simulator,id=fixture-ipad')
    assert.equal(result.read('ipad-launch-simulator-name'), 'iPad Air')
    assert.match(
      result.stdout,
      /Reading iPad Simulator inventory[\s\S]*Selecting an available iPad[\s\S]*Checking iPad boot state/u,
    )
  })
}

it('distinguishes inventory failure from selection and never retries', t => {
  const result = discover(t, null)
  assert.equal(result.status, 17)
  assert.equal(result.read('calls'), 'list')
  assert.match(result.stdout, /Reading iPad Simulator inventory/u)
  assert.doesNotMatch(result.stdout, /Selecting an available iPad/u)
})

it('fails closed on missing, unavailable, malformed or unbootable devices', t => {
  for (const devices of [
    [],
    [{ ...ipad, name: 'iPhone 17' }],
    [{ ...ipad, isAvailable: false }],
    [{ ...ipad, udid: null }],
    [{ ...ipad, state: 'Creating' }],
  ]) {
    const result = discover(t, devices)
    assert.equal(result.status, 1, result.stderr)
    assert.equal(result.read('calls'), 'list')
    assert.match(result.stdout, /Selecting an available iPad/u)
  }
})
