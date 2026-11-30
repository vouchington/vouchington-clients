import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { readFileSync } from 'node:fs'
import { join, resolve } from 'node:path'
import test from 'node:test'

const root = resolve(import.meta.dirname, '..')
const helper = join(root, 'dev/lib/toolchain-range.sh')

function bash(script, ...args) {
  return spawnSync('bash', ['-c', `source "$0"; ${script}`, helper, ...args], {
    cwd: root,
    encoding: 'utf8',
  })
}

function satisfies(operator, pin, version) {
  return bash('toolchain_version_satisfies "$1" "$2" "$3"', operator, pin, version).status === 0
}

function parts(version) {
  return version.split('.').map(Number)
}

const swiftPin = readFileSync(join(root, '.mise.toml'), 'utf8').match(
  /^swift = "(\d+\.\d+\.\d+)"$/mu,
)[1]
const dotnetPin = JSON.parse(readFileSync(join(root, 'global.json'), 'utf8')).sdk.version

test('ranges compare each operator against the pin', () => {
  const [major, minor, patch] = parts(dotnetPin)
  const nextPatch = `${major}.${minor}.${patch + 1}`
  const nextBand = `${major}.${minor}.${(Math.floor(patch / 100) + 1) * 100}`
  const nextMinor = `${major}.${minor + 1}.0`
  const nextMajor = `${major + 1}.0.0`
  const older = `${major}.${minor}.${patch - 1}`
  const cases = [
    ['=', dotnetPin, true],
    ['=', nextPatch, false],
    ['band', nextPatch, true],
    ['band', nextBand, false],
    ['~', nextBand, true],
    ['~', nextMinor, false],
    ['^', nextMinor, true],
    ['^', nextMajor, false],
  ]
  for (const [operator, version, expected] of cases) {
    assert.equal(
      satisfies(operator, dotnetPin, version),
      expected,
      `${operator}${dotnetPin} ${version}`,
    )
  }
  for (const operator of ['=', 'band', '~', '^']) {
    assert.equal(satisfies(operator, dotnetPin, older), false, `${operator} rejects ${older}`)
  }
  assert.equal(satisfies('~', dotnetPin, `${dotnetPin}-preview`), false)
  assert.equal(satisfies('?', dotnetPin, dotnetPin), false)
})

test('Swift accepts a two-part version banner and any later patch of the pinned minor', () => {
  const [major, minor, patch] = parts(swiftPin)
  const check = version => bash('toolchain_check swift "$PWD" "$1"', version)
  if (patch === 0) assert.equal(check(`${major}.${minor}`).status, 0)
  assert.equal(check(`${major}.${minor}.${patch + 3}`).status, 0)
  const nextMinor = check(`${major}.${minor + 1}.0`)
  assert.equal(nextMinor.status, 1)
  assert.ok(
    nextMinor.stderr.includes(`requires swift ~${swiftPin}; found ${major}.${minor + 1}.0.`),
  )
})

test('.NET reads its range from global.json rollForward', () => {
  const rollForward = JSON.parse(readFileSync(join(root, 'global.json'), 'utf8')).sdk.rollForward
  assert.equal(rollForward, 'latestFeature', 'the 10.0 LTS channel is declared as ~')
  const [major, minor, patch] = parts(dotnetPin)
  const check = version => bash('toolchain_check dotnet "$PWD" "$1"', version)
  assert.equal(check(`${major}.${minor}.${patch + 3}`).status, 0)
  assert.equal(check(`${major}.${minor}.${(Math.floor(patch / 100) + 1) * 100}`).status, 0)
  const nextMinor = check(`${major}.${minor + 1}.100`)
  assert.equal(nextMinor.status, 1)
  assert.ok(nextMinor.stderr.includes(`requires dotnet ~${dotnetPin};`))
})

test('a host that resolves workloads stays in the workload set feature band', () => {
  const workload = JSON.parse(readFileSync(join(root, 'global.json'), 'utf8')).sdk.workloadVersion
  const [major, minor, patch] = parts(workload)
  const check = version => bash('toolchain_dotnet_workload_check "$PWD" "$1"', version)
  assert.equal(check(`${major}.${minor}.${patch + 3}`).status, 0)
  const nextBand = `${major}.${minor}.${(Math.floor(patch / 100) + 1) * 100}`
  const outside = check(nextBand)
  assert.equal(outside.status, 1)
  assert.ok(
    outside.stderr.includes(
      `workload set ${workload} requires .NET SDK ${workload} (same feature band); found ${nextBand}.`,
    ),
  )
})
