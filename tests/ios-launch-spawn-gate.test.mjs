import assert from 'node:assert/strict'
import { chmodSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { spawn, spawnSync } from 'node:child_process'
import { describe, it } from 'node:test'

function run({
  terminate = 'exit 0',
  recoveryUninstall = 'exit 0',
  launch = 'true',
  pid = 4242,
  runnerUninstall = 'exit 0',
  initialUninstall = 'exit 0',
  bundleId = 'ai.voucha.ios',
} = {}) {
  const dir = mkdtempSync(join(tmpdir(), 'spawn-gate-'))
  const bin = join(dir, 'bin')
  mkdirSync(bin)
  const app = join(dir, 'Voucha.app')
  mkdirSync(app)
  writeFileSync(join(app, 'Info.plist'), '')
  const log = join(dir, 'calls.log')
  writeFileSync(log, '')
  writeFileSync(
    join(bin, 'xcrun'),
    `#!/bin/sh
if [ "$2" = uninstall ]; then
  case "$3:$4" in
    SIM:ai.voucha.ios.launch-smoke-tests.xctrunner)
      echo 'uninstall-runner' >> "${log}"
      echo 'runner uninstall diagnostic' >&2
      ${runnerUninstall}
      exit 0 ;;
    SIM:ai.voucha.ios) ;;
    *) echo "Unexpected uninstall: $*" >&2; exit 9 ;;
  esac
fi
echo "$2" >> "${log}"
case "$2" in
  launch) ${launch}; echo "ai.voucha.ios: ${pid}" ;;
  terminate) ${terminate} ;;
  uninstall)
    if [ ! -f "${dir}/uninstalled" ]; then
      touch "${dir}/uninstalled"
      echo 'initial uninstall boom' >&2
      ${initialUninstall}
    else
      echo 'uninstall boom' >&2
      ${recoveryUninstall}
    fi ;;
esac
exit 0
`,
  )
  writeFileSync(join(bin, 'PlistBuddy'), `#!/bin/sh\necho ${bundleId}\n`)
  chmodSync(join(bin, 'xcrun'), 0o755)
  chmodSync(join(bin, 'PlistBuddy'), 0o755)
  const source = new URL('../scripts/ios-launch-spawn-gate.py', import.meta.url).pathname
  // Shrink the budgets and redirect PlistBuddy so the gate runs without Xcode.
  const patched = join(dir, 'gate.py')
  writeFileSync(
    patched,
    `import runpy, sys, re
text = open(${JSON.stringify(source)}).read()
text = text.replace("BUDGET_SECONDS = 150", "BUDGET_SECONDS = 3")
text = text.replace("TERMINATE_SECONDS = 60", "TERMINATE_SECONDS = 3")
text = text.replace("RECOVERY_SECONDS = 120", "RECOVERY_SECONDS = 3")
text = text.replace("/usr/libexec/PlistBuddy", ${JSON.stringify(join(bin, 'PlistBuddy'))})
exec(compile(text, "gate", "exec"))
`,
  )
  const result = spawnSync('python3', [patched, 'SIM', app], {
    encoding: 'utf8',
    env: { ...process.env, PATH: `${bin}:${process.env.PATH}` },
  })
  return { ...result, calls: readFileSync(log, 'utf8').trim().split('\n').filter(Boolean) }
}

function startChild() {
  return spawn('sleep', ['60'], { stdio: 'ignore' })
}

function deadPid() {
  const child = spawnSync('true')
  return child.pid
}

describe('ios launch spawn gate', () => {
  const throughLaunch = ['uninstall-runner', 'uninstall', 'install', 'launch']

  it('removes the prior XCTest runner and app before a single launch and stop', () => {
    const result = run()
    assert.equal(result.status, 0, result.stderr)
    assert.match(result.stdout, /stopped/u)
    assert.deepEqual(result.calls, [...throughLaunch, 'terminate'])
  })

  it('rejects an unexpected bundle before changing the simulator', () => {
    const result = run({ bundleId: 'unexpected.bundle' })
    assert.equal(result.status, 1)
    assert.deepEqual(result.calls, [])
  })

  it('blocks the shard when runner removal fails or times out', () => {
    for (const [runnerUninstall, status] of [
      ['exit 7', 7],
      ['exec sleep 30', 1],
    ]) {
      const result = run({ runnerUninstall })
      assert.equal(result.status, status, result.stderr)
      assert.match(result.stderr, /runner uninstall diagnostic/u)
      assert.deepEqual(result.calls, ['uninstall-runner'])
    }
  })

  it('fails before installation when initial uninstall is rejected', () => {
    const result = run({ initialUninstall: 'exit 1' })
    assert.equal(result.status, 1)
    assert.match(result.stderr, /initial uninstall boom/u)
    assert.deepEqual(result.calls, ['uninstall-runner', 'uninstall'])
  })

  it('fails before installation when initial uninstall times out', () => {
    const result = run({ initialUninstall: 'exec sleep 30' })
    assert.equal(result.status, 1)
    assert.match(result.stderr, /initial uninstall boom/u)
    assert.deepEqual(result.calls, ['uninstall-runner', 'uninstall'])
  })

  it('allows xcodebuild to start after the existing launch deadline expires', () => {
    const result = run({ launch: 'echo launch-stalled >&2; exec sleep 30' })
    assert.equal(result.status, 0, result.stderr)
    assert.match(result.stderr, /continuing to xcodebuild after launch timed out: launch-stalled/u)
    assert.deepEqual(result.calls, throughLaunch)
  })

  it('propagates a rejected launch after one attempt', () => {
    const result = run({ launch: 'echo preflight-denied >&2; exit 7' })
    assert.equal(result.status, 7)
    assert.match(result.stderr, /preflight-denied/u)
    assert.deepEqual(result.calls, throughLaunch)
  })

  it('resets the app when terminate hangs and the host process is still alive', () => {
    const child = startChild()
    try {
      const result = run({ terminate: 'exec sleep 30', pid: child.pid })
      assert.equal(result.status, 0, result.stderr)
      assert.match(result.stdout, /terminate-budget-exhausted/u)
      assert.match(result.stdout, new RegExp(`alive pid=${child.pid}`, 'u'))
      assert.match(result.stdout, /reset-install/u)
      assert.deepEqual(result.calls, [...throughLaunch, 'terminate', 'uninstall', 'install'])
    } finally {
      child.kill()
    }
  })

  it('continues when terminate hangs but the host process is gone', () => {
    const result = run({ terminate: 'exec sleep 30', recoveryUninstall: 'exit 1', pid: deadPid() })
    assert.equal(result.status, 0, result.stderr)
    assert.match(result.stdout, /stopped-late/u)
    assert.deepEqual(result.calls, [...throughLaunch, 'terminate'])
  })

  it('uses spare preflight time to reinstall after a slow recovery uninstall', () => {
    const source = new URL('../scripts/ios-launch-spawn-gate.py', import.meta.url).pathname
    const simulation = `
import runpy
import subprocess
import sys
from unittest.mock import patch

now = 0
operations = iter([
    (0, "ai.voucha.ios"),  # bundle ID
    (10, ""),             # previous test runner
    (0, ""),              # initial uninstall
    (21, ""),             # initial install
    (int(sys.argv[2]), "ai.voucha.ios: 4242"),
    (61, ""),             # terminate times out
    (112, ""),            # recovery uninstall
    (31, ""),             # recovery install
])

def run(args, *, timeout, **kwargs):
    global now
    duration, stdout = next(operations)
    if duration > timeout:
        now += timeout
        raise subprocess.TimeoutExpired(args, timeout)
    now += duration
    return subprocess.CompletedProcess(args, 0, stdout, "")

sys.argv = [sys.argv[1], "SIM", "Voucha.app"]
with patch("time.monotonic", side_effect=lambda: now), \
     patch("subprocess.run", side_effect=run), patch("os.kill"):
    runpy.run_path(sys.argv[0], run_name="__main__")
`
    const result = spawnSync('python3', ['-c', simulation, source, '27'], { encoding: 'utf8' })
    assert.equal(result.status, 0, result.stderr)
    assert.match(result.stdout, /reset-uninstall 112s/u)
    assert.match(result.stdout, /reset-install 31s/u)

    const exhausted = spawnSync('python3', ['-c', simulation, source, '118'], { encoding: 'utf8' })
    assert.equal(exhausted.status, 1)
    assert.match(exhausted.stdout, /reset install timed out after 9s of the 9s budget/u)
  })

  it('fails closed when the process cannot be signalled', { skip: process.getuid() === 0 }, () => {
    // pid 1 exists but an unprivileged caller gets EPERM, which must count as alive.
    const result = run({ terminate: 'exec sleep 30', recoveryUninstall: 'exit 1', pid: 1 })
    assert.equal(result.status, 1)
    assert.doesNotMatch(result.stdout, /stopped-late/u)
    assert.deepEqual(result.calls, [...throughLaunch, 'terminate', 'uninstall'])
  })

  it('fails closed and logs the failing command when recovery fails', () => {
    const child = startChild()
    try {
      const result = run({
        terminate: 'exec sleep 30',
        recoveryUninstall: 'exit 1',
        pid: child.pid,
      })
      assert.equal(result.status, 1)
      assert.match(result.stderr, /Could not stop the pre-launched app/u)
      assert.match(
        result.stdout,
        /::warning::spawn-gate reset uninstall failed exit=1 after \ds: uninstall boom/u,
      )
      assert.deepEqual(result.calls, [...throughLaunch, 'terminate', 'uninstall'])
      assert.doesNotMatch(result.stdout, /erase/u)
    } finally {
      child.kill()
    }
  })

  it('keeps the stderr a reset command wrote before it hung', () => {
    const child = startChild()
    try {
      const result = run({
        terminate: 'exec sleep 30',
        recoveryUninstall: 'exec sleep 30',
        pid: child.pid,
      })
      assert.equal(result.status, 1)
      assert.match(
        result.stdout,
        /::warning::spawn-gate reset uninstall timed out after \ds of the 3s budget: uninstall boom/u,
      )
      assert.deepEqual(result.calls, [...throughLaunch, 'terminate', 'uninstall'])
    } finally {
      child.kill()
    }
  })

  it('gives terminate its own budget when install and launch used the shared one', () => {
    const result = run({ terminate: 'sleep 2', launch: 'sleep 2' })
    assert.equal(result.status, 0, result.stderr)
    assert.match(result.stdout, /stopped/u)
    assert.doesNotMatch(result.stdout, /terminate-budget-exhausted/u)
  })
})
