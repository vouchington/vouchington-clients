import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { chmodSync, existsSync, mkdtempSync, readFileSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { it } from 'node:test'

const event =
  '2026-12-31 10:05:57.123 Df Voucha[456:9a91] [com.apple.dt.xctest:Default] XCTPerformOnMainRunLoop[not MT]: '
const stall = event + 'MT did not respond in time (lost the race to the busy flag)'
const healthy = event + 'waiting with 30.00s responsiveness timeout'
const app =
  '/Users/runner/Library/Developer/CoreSimulator/Devices/ABC/data/Containers/Bundle/Application/FA01/Voucha.app/Voucha'

function observe({
  events,
  executable = app,
  sampleProcess = 'Voucha [456]',
  thread = '   DispatchQueue_1: com.apple.main-thread  (serial)',
  failures = 0,
  listingExit = 0,
}) {
  const dir = mkdtempSync(join(tmpdir(), 'ipad-stall-'))
  const script = new URL('../scripts/ipad-news-stall.py', import.meta.url)
  // Substitute only the host tools. The observer reads the actual compact XCTest log format.
  const observer = readFileSync(script, 'utf8')
    .replaceAll('/bin/ps', 'ps')
    .replace('/usr/bin/sample', 'sample')
  for (const [name, body] of Object.entries({
    xcrun: 'printf \'%s\\n\' "$EVENTS"',
    ps: `case "$1" in
-Arc) seq 20 | sed 's/.*/ & 99.0 R busy-&/'; echo '456 0.0 S Voucha'; exit "$LISTING_EXIT" ;;
*) printf '%s\\n' "$EXECUTABLE" ;;
esac`,
    sample: `echo "$@" >> calls
[ "$(wc -l < calls)" -gt "$FAILURES" ] || exit 7
cat <<EOF
Process:         $PROCESS
Path:            /private/unrelated
Call graph:
    86 Thread_256888581$THREAD
      86 start  (in dyld) + 6652  [0x181568d7c]
        86 Voucha.Root.body.getter  (in Voucha.debug.dylib) + 222  [0x123]  Root.swift:3
          86 -[UIView(Hierarchy) layoutSubviews]  (in UIKitCore) + 12  [0x456]
          86 /private/unrelated  (in other) + 1  [0x789]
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
      THREAD: thread,
      LISTING_EXIT: String(listingExit),
      FAILURES: String(failures),
    },
    timeout: 10000,
  })
  assert.equal(result.status, 0, result.stderr)
  const read = file => (existsSync(join(dir, file)) ? readFileSync(join(dir, file), 'utf8') : '')
  return {
    calls: read('calls'),
    frames: read('diagnostics/main-thread.txt'),
    log: read('diagnostics/stall-observer.log').replace(/^\d\d:\d\d:\d\d /gm, ''),
  }
}

it('samples one confirmed timeout and keeps only main thread symbols and counts', () => {
  const result = observe({ events: [healthy, stall, stall].join('\n') })
  assert.equal(result.calls, '456 1 10 -file /dev/stdout\n')
  assert.equal(
    result.frames,
    '      86 start  (in dyld)\n        86 Voucha.Root.body.getter  (in Voucha.debug.dylib)\n          86 -[UIView(Hierarchy) layoutSubviews]  (in UIKitCore)\n',
  )
  const busiest = Array.from({ length: 15 }, (_, index) => `  99.0 R busy-${index + 1}\n`).join('')
  assert.equal(
    result.log,
    `stall reported at 2026-12-31 10:05:57.123\nbusiest processes and the app (CPU %, state, name):\n${busiest}  0.0 S Voucha\nsaved main-thread.txt\n`,
  )
})

it('finds the main thread when it ran work from several queues', () => {
  const thread = ': Main Thread   DispatchQueue_<multiple>'
  assert.equal(observe({ events: stall, thread }).frames, observe({ events: stall }).frames)
  assert.equal(observe({ events: stall, thread: '   DispatchQueue_3: other' }).frames, '')
})

it('records why a capture failed and samples the next stall', () => {
  const result = observe({ events: [stall, stall, stall].join('\n'), failures: 1 })
  assert.equal(result.calls.trim().split('\n').length, 2)
  assert.match(result.log, /^failed: sample exited with 7$/m)
  assert.match(result.log, /saved main-thread\.txt\n$/)
  assert.notEqual(result.frames, '')
})

it('saves the stack when the process list is unavailable', () => {
  const result = observe({ events: stall, listingExit: 1 })
  assert.match(result.log, /^process list unavailable: CalledProcessError$/m)
  assert.equal(result.frames, observe({ events: stall }).frames)
  assert.notEqual(result.frames, '')
})

it('ignores healthy waits, another simulator, and mismatched sample identities', () => {
  const quiet = observe({ events: healthy })
  assert.equal(quiet.calls + quiet.log, '')
  const foreign = observe({ events: stall, executable: app.replace('ABC', 'DEF') })
  assert.equal(foreign.calls, '')
  assert.match(foreign.log, /^skipped: the process is not this Simulator's app$/m)
  const mismatched = observe({ events: stall, sampleProcess: 'Another [456]' })
  assert.equal(mismatched.frames, '')
  assert.match(mismatched.log, /^failed: the sample has no main-thread frames for the app$/m)
})
