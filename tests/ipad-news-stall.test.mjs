import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { chmodSync, existsSync, mkdtempSync, readFileSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { it } from 'node:test'

const event = ' Df Voucha[456:9a91] [com.apple.dt.xctest:Default] XCTPerformOnMainRunLoop[not MT]: '
const stall = event + 'MT did not respond in time (lost the race to the busy flag)'
const healthy = event + 'waiting with 30.00s responsiveness timeout'
const app =
  '/Users/runner/Library/Developer/CoreSimulator/Devices/ABC/data/Containers/Bundle/Application/FA01/Voucha.app/Voucha'

function observe({ events, executable = app, sampleProcess = 'Voucha [456]' }) {
  const dir = mkdtempSync(join(tmpdir(), 'ipad-stall-'))
  const script = new URL('../scripts/ipad-news-stall.py', import.meta.url)
  // Substitute only the host tools. The observer reads the actual compact XCTest log format.
  const observer = readFileSync(script, 'utf8')
    .replace('/bin/ps', 'ps')
    .replace('/usr/bin/sample', 'sample')
  for (const [name, body] of Object.entries({
    xcrun: 'printf \'%s\\n\' "$EVENTS"',
    ps: 'printf \'%s\\n\' "$EXECUTABLE"',
    sample: `echo "$@" >> calls
cat <<EOF
Process:         $PROCESS
Path:            /private/unrelated
Call graph:
    86 Thread_256888581   DispatchQueue_1: com.apple.main-thread  (serial)
      86 start  (in dyld) + 6652  [0x181568d7c]
        86 Voucha.Root.body.getter  (in Voucha.debug.dylib) + 222  [0x123]  Root.swift:3
    86 Thread_1111   DispatchQueue_2: private-queue
      86 other  (in other) + 444
Binary Images:
    /private/image
EOF`,
  })) {
    const path = join(dir, name)
    writeFileSync(path, '#!/bin/sh\n' + body)
    chmodSync(path, 0o755)
  }
  const result = spawnSync('python3', ['-c', observer, 'ABC', 'diagnostics'], {
    cwd: dir,
    encoding: 'utf8',
    env: {
      PATH: dir + ':' + process.env.PATH,
      EVENTS: events,
      EXECUTABLE: executable,
      PROCESS: sampleProcess,
    },
    timeout: 10000,
  })
  assert.equal(result.status, 0, result.stderr)
  const read = file => (existsSync(join(dir, file)) ? readFileSync(join(dir, file), 'utf8') : '')
  return { calls: read('calls'), frames: read('diagnostics/main-thread.txt') }
}

it('samples one confirmed timeout and keeps only main thread symbols and counts', () => {
  const result = observe({ events: [healthy, stall, stall].join('\n') })
  assert.equal(result.calls, '456 1 10 -mayDie -file /dev/stdout\n')
  assert.equal(
    result.frames,
    '      86 start  (in dyld)\n        86 Voucha.Root.body.getter  (in Voucha.debug.dylib)\n',
  )
})

it('ignores healthy waits, another simulator, and mismatched sample identities', () => {
  assert.equal(observe({ events: healthy }).calls, '')
  assert.equal(observe({ events: stall, executable: app.replace('ABC', 'DEF') }).calls, '')
  assert.equal(observe({ events: stall, sampleProcess: 'Another [456]' }).frames, '')
})
