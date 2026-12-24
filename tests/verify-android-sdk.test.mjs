import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { chmod, mkdir, mkdtemp, readFile, rm, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import test from 'node:test'
import { readReusableWorkflow } from './native-workflows.mjs'
import { jobBlock, stepBlock } from './workflow-job-block.mjs'

const read = path => readFile(new URL(`../${path}`, import.meta.url), 'utf8')
const readAction = () => read('.github/actions/verify-android-sdk/action.yml')

test('both macOS APK build jobs verify the runner image SDK and download nothing', async () => {
  const paired = await read('.github/workflows/paired-native-contract-attestation.yml')
  for (const job of [
    jobBlock(readReusableWorkflow('native-android'), 'build-swift-android'),
    jobBlock(paired, 'native-android-build'),
  ]) {
    // Pointing ANDROID_HOME at an empty directory hides the image's preinstalled packages (#983).
    assert.doesNotMatch(job, /ANDROID_(HOME|SDK_ROOT)\s*[=:]/u)
    assert.doesNotMatch(job, /setup-android|sdkmanager/u)
    const verify = stepBlock(job, 'Verify preinstalled Android SDK')
    assert.match(verify, /uses: \.\/\.github\/actions\/verify-android-sdk\n/u)
    assert.match(verify, /timeout-minutes: 1(?:\n|$)/u)
    // Both jobs take the action's default package list.
    assert.doesNotMatch(verify, /packages:/u)
  }
})

test('the Android SDK check lists local packages only and names a missing one', async t => {
  const action = await readAction()
  // Every sdkmanager call lists local packages; an install or update would reach Google.
  assert.deepEqual(action.match(/sdkmanager"[^|)]*/gu), ['sdkmanager" --list_installed '])
  const defaults = action
    .match(/default: >-\n((?: {6}\S+\n)+)/u)[1]
    .trim()
    .split(/\s+/u)
  assert.deepEqual(defaults, ['platform-tools', 'platforms;android-36', 'build-tools;36.0.0'])
  const script = action.split('      run: |\n')[1].replace(/^ {8}/gmu, '')

  const root = await mkdtemp(join(tmpdir(), 'voucha-verify-android-sdk-'))
  t.after(() => rm(root, { recursive: true, force: true }))
  const bin = join(root, 'cmdline-tools/latest/bin')
  await mkdir(bin, { recursive: true })
  const rows = defaults.map(name => `  ${name} | 1.0.0 | description`).join('\n')
  await writeFile(join(bin, 'sdkmanager'), `#!/bin/bash\ncat <<'ROWS'\n${rows}\nROWS\n`)
  await chmod(join(bin, 'sdkmanager'), 0o755)
  const githubPath = join(root, 'github-path')
  const run = packages =>
    spawnSync('bash', ['-c', script], {
      env: { ...process.env, ANDROID_HOME: root, GITHUB_PATH: githubPath, PACKAGES: packages },
      encoding: 'utf8',
    })

  const present = run(defaults.join(' '))
  assert.equal(present.status, 0, present.stderr)
  assert.equal(await readFile(githubPath, 'utf8'), `${root}/platform-tools\n`)
  const missing = run('platform-tools platforms;android-99')
  assert.equal(missing.status, 1)
  assert.match(missing.stderr, /::error::.*platforms;android-99/u)
})
