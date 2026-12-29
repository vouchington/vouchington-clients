import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { mkdir, mkdtemp, readFile, rm, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { dirname, join } from 'node:path'
import { test } from 'node:test'
import { fileURLToPath } from 'node:url'
import { readReusableWorkflow } from './native-workflows.mjs'
import { jobBlock, stepBlock } from './workflow-job-block.mjs'

const action = fileURLToPath(new URL('../.github/actions/android-runtime-sdk/', import.meta.url))
const source = await readFile(join(action, 'action.yml'), 'utf8')
const packages = source
  .match(/default: >-\n((?: {6}\S+\n)+)/u)[1]
  .trim()
  .split(/\s+/u)
  .join(' ')

test('the cookie job restores by exact package inputs and saves only verified SDKs from main', () => {
  const cookie = jobBlock(readReusableWorkflow('native-android'), 'test-swift-android-cookie')
  assert.match(cookie, /ANDROID_HOME: \$\{\{ github.workspace \}\}\/\.android-sdk/u)
  assert.match(cookie, /ANDROID_SDK_ROOT: \$\{\{ github.workspace \}\}\/\.android-sdk/u)
  const restoreName = 'Restore the installed API 35 runtime'
  const restore = stepBlock(cookie, restoreName)
  assert.match(restore, /timeout-minutes: 2\n\s+continue-on-error: true/u)
  assert.match(restore, /uses: actions\/cache\/restore@[0-9a-f]{40}/u)
  assert.ok(
    restore.includes(
      "hashFiles('.github/actions/android-runtime-sdk/action.yml', '.github/actions/android-runtime-sdk/verify.sh')",
    ),
  )
  assert.doesNotMatch(restore, /restore-keys/u)
  assert.match(
    cookie,
    /uses: \.\/\.github\/actions\/android-runtime-sdk\n\s+with:\n\s+cache-hit: \$\{\{ steps.runtime-sdk.outputs.cache-hit \}\}/u,
  )
  assert.ok(
    cookie.indexOf(restoreName) < cookie.indexOf('uses: ./.github/actions/android-runtime-sdk'),
  )
  const save = stepBlock(cookie, 'Save the verified runtime SDK from main')
  assert.ok(cookie.indexOf(save) > cookie.indexOf('uses: ./.github/actions/android-runtime-sdk'))
  assert.ok(
    save.includes(
      "github.event_name == 'push' && github.ref == 'refs/heads/main' && steps.runtime-sdk.outputs.cache-hit != 'true'",
    ),
  )
  assert.ok(save.includes('steps.runtime-sdk.outputs.cache-primary-key'))
  assert.match(save, /uses: actions\/cache\/save@[0-9a-f]{40}/u)
  assert.ok(packages.split(' ').includes('emulator'))
  assert.ok(packages.split(' ').includes('system-images;android-35;google_apis;x86_64'))
  assert.match(source, /if: inputs.cache-hit != 'true'\n\s+uses: android-actions\/setup-android@/u)
})

test('a verified main installation restores offline and rejects damaged runtime files', async t => {
  const root = await mkdtemp(join(tmpdir(), 'android-sdk-test-'))
  t.after(() => rm(root, { force: true, recursive: true }))
  const fixture = async (name, data = 'fixture') => {
    const path = join(root, name)
    await mkdir(dirname(path), { recursive: true })
    await writeFile(path, data, { mode: 0o755 })
  }
  const tools = 'cmdline-tools/22.0/bin'
  const image = 'system-images/android-35/google_apis/x86_64'
  await fixture(
    tools + '/sdkmanager',
    '#!/bin/sh\n[ "$*" = --list_installed ] || exit 10\nprintf "%s | 1\\n" ' +
      packages
        .split(' ')
        .map(name => "'" + name + "'")
        .join(' ') +
      '\n',
  )
  for (const name of [
    tools + '/avdmanager',
    'emulator/emulator',
    'emulator/qemu/linux-x86_64/qemu-system-x86_64',
    'emulator/lib64/library.so',
    'platform-tools/adb',
    'build-tools/36.0.0/aapt',
    'platforms/android-35/android.jar',
    image + '/system.img',
    image + '/ramdisk.img',
  ])
    await fixture(name)
  const verify = (hit, expectedPackages = packages) =>
    spawnSync('bash', [join(action, 'verify.sh')], {
      encoding: 'utf8',
      env: {
        ...process.env,
        ANDROID_HOME: root,
        GITHUB_PATH: join(root, 'path'),
        GITHUB_EVENT_NAME: hit ? 'merge_group' : 'push',
        GITHUB_REF: 'refs/heads/main',
        HIT: String(hit),
        PACKAGES: expectedPackages,
      },
    })
  const pass = (...args) => {
    const result = verify(...args)
    assert.equal(result.status, 0, result.stderr)
  }
  pass(false)
  pass(true)
  assert.ok((await readFile(join(root, 'path'), 'utf8')).includes(join(root, tools)))
  assert.notEqual(verify(true, packages + ' missing').status, 0)
  await fixture(image + '/system.img', 'corrupt')
  assert.notEqual(verify(true).status, 0)
  await fixture(image + '/system.img')
  await rm(join(root, 'emulator/lib64/library.so'))
  assert.notEqual(verify(true).status, 0)
})
