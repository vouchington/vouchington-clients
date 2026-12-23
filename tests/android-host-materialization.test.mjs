import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { createHash } from 'node:crypto'
import { chmod, copyFile, mkdir, mkdtemp, readFile, readdir, rm, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { dirname, join } from 'node:path'
import test from 'node:test'
import { readReusableWorkflow } from './native-workflows.mjs'
import { stepBlock } from './workflow-job-block.mjs'

const repository = new URL('../', import.meta.url)

test('host-only materialization verifies and seeds both Skip URLs without native provisioning', async t => {
  const root = await mkdtemp(join(tmpdir(), 'voucha-host-materialize-'))
  t.after(() => rm(root, { recursive: true, force: true }))
  const tooling = join(root, 'swift-clients/apps/android/tooling')
  const helper = join(root, 'swift-clients/tooling/cached-archive.sh')
  const home = join(root, 'home')
  const downloads = join(root, 'downloads')
  const bin = join(root, 'bin')
  for (const path of [tooling, dirname(helper), home, downloads, bin, join(root, 'skip-home')])
    await mkdir(path, { recursive: true })
  await copyFile(new URL('swift-clients/tooling/cached-archive.sh', repository), helper)
  const payload = 'verified fixture Skip archive'
  const checksum = createHash('sha256').update(payload).digest('hex')
  const source = await readFile(
    new URL('swift-clients/apps/android/tooling/materialize-skip-host.sh', repository),
    'utf8',
  )
  const skipVersion = source.match(/^SKIP_VERSION="([^"]+)"$/mu)[1]
  const archiveName = `skip-macos-${skipVersion}.zip`
  const script = join(tooling, 'materialize-skip-host.sh')
  await writeFile(
    script,
    source.replace(/SKIP_MACOS_ZIP_SHA256="[a-f0-9]+"/u, `SKIP_MACOS_ZIP_SHA256="${checksum}"`),
  )
  for (const tool of ['mise', 'swift', 'unzip', 'curl']) {
    const path = join(bin, tool)
    await writeFile(path, '#!/bin/bash\necho "unexpected native provisioning" >&2\nexit 93\n')
    await chmod(path, 0o755)
  }
  const archive = join(downloads, archiveName)
  await writeFile(archive, payload)
  const env = {
    ...process.env,
    HOME: home,
    PATH: `${bin}:${process.env.PATH}`,
    RUNNER_TEMP: root,
    VOUCHA_SKIP_SWIFT_HOME: join(root, 'skip-home'),
    VOUCHA_SWIFT_ANDROID_DOWNLOAD_DIR: downloads,
  }
  const result = spawnSync('bash', [script], { env, encoding: 'utf8' })
  assert.equal(result.status, 0, result.stderr)
  const artifacts = join(home, 'Library/Caches/org.swift.swiftpm/artifacts')
  const files = await readdir(artifacts)
  assert.equal(files.length, 2)
  assert.ok(files.some(name => name.startsWith('https___source_skip_tools_')))
  assert.ok(files.some(name => name.startsWith('https___github_com_skiptools_')))
  for (const file of files) assert.equal(await readFile(join(artifacts, file), 'utf8'), payload)
  assert.deepEqual(await readdir(downloads), [archiveName])
  assert.deepEqual(await readdir(join(root, 'skip-home')), [])

  await writeFile(archive, 'corrupted archive')
  const corrupted = spawnSync('bash', [script], { env, encoding: 'utf8' })
  assert.notEqual(corrupted.status, 0)
  assert.match(corrupted.stderr, /unexpected native provisioning/u)
  const invalid = spawnSync('bash', [script, '--unknown'], { env, encoding: 'utf8' })
  assert.equal(invalid.status, 64)
})

test('host CI resolves with the verified host compiler and keeps binary cache enforcement', async () => {
  const workflow = readReusableWorkflow('native-android')
  const host = workflow
    .split('  test-swift-android-host:\n')[1]
    .split('  test-swift-android-cookie:\n')[0]
  assert.match(host, /host-only: true/u)
  assert.doesNotMatch(
    host,
    /Verify preinstalled Android SDK|setup-android|sdkmanager|setup-mise-toolchain/u,
  )
  assert.ok(
    host.indexOf('verify-android-host-swift.sh') < host.indexOf('Resolve Android Swift package'),
  )
  assert.match(
    host,
    /MISE_EXEC_AUTO_INSTALL=false mise exec swift@6\.3\.3 -- swift package.*--force-resolved-versions/u,
  )
  assert.match(host, /! grep -E 'Downloading binary artifact'/u)
  assert.match(host, /run-android-host-swift-tests\.sh[\s\S]*--filter VouchaAndroidTests/u)
})

test('native test-library CI retains cross-compilation without APK or emulator setup', async () => {
  const workflow = readReusableWorkflow('native-android')
  const libs = workflow
    .split('  test-swift-android-libs:\n')[1]
    .split('  test-swift-android-host:\n')[0]
  assert.doesNotMatch(
    libs,
    /Resolve Java|Verify preinstalled Android SDK|setup-android|sdkmanager|select-xcode/u,
  )
  assert.match(libs, /build-android-core\.sh --test-libs/u)
  const script = await readFile(
    new URL('swift-clients/tooling/build-android-core.sh', repository),
    'utf8',
  )
  assert.match(script, /resolve --force-resolved-versions/u)
  assert.match(script, /VOUCHA_SKIP_ANDROID_HOST_SWIFT_TEST=1 .*--phase test-libs/u)
})

test('host and library shards skip Node dependencies while preserving contract identity', async () => {
  const workflow = readReusableWorkflow('native-android')
  for (const [name, next] of [
    ['test-swift-android-libs', 'test-swift-android-host'],
    ['test-swift-android-host', 'test-swift-android-cookie'],
  ]) {
    const job = workflow.split(`  ${name}:\n`)[1].split(`  ${next}:\n`)[0]
    assert.match(
      job,
      /prepare-native-contract[\s\S]*candidate-revision-sha:.*inputs\.revision-sha/u,
    )
    assert.match(job, /producer-run-attempt:.*inputs\.contract-run-attempt/u)
    assert.match(job, /producer-run-id:.*github\.run_id/u)
    assert.match(job, /skip-candidate-install: true/u)
    if (name === 'test-swift-android-host') assert.match(job, /--force-resolved-versions/u)
    assert.doesNotMatch(job, /(?:pnpm|npm) (?:run|exec|install) /u)
  }
  const action = await readFile(
    new URL('.github/actions/prepare-native-contract/action.yml', repository),
    'utf8',
  )
  for (const name of [
    'Verify artifact and candidate identity',
    'Check out exact candidate revision',
  ]) {
    const step = stepBlock(action, name, `missing step ${name}`, 4)
    assert.doesNotMatch(step, /skip-candidate-install/u)
  }
})

test('host-only archive preparation never transfers the unused SDK and NDK cache', async () => {
  const action = await readFile(
    new URL('.github/actions/prepare-android-archives/action.yml', repository),
    'utf8',
  )
  assert.match(
    action,
    /name: Restore checksummed Swift Android archives\n\s+if: \$\{\{ inputs\.host-only != 'true' \}\}/u,
  )
  assert.match(action, /inputs\.host-only != 'true' && inputs\.save-cache == 'true'/u)
})

// Keep the small host helper independent while enforcing the canonical Skip pin.
test('host materializer pins match the full Android materializer', async () => {
  const load = name =>
    readFile(new URL(`swift-clients/apps/android/tooling/${name}`, repository), 'utf8')
  const full = await load('materialize-skip-sdk.sh')
  const host = await load('materialize-skip-host.sh')
  for (const key of [
    'SKIP_VERSION',
    'SKIP_MACOS_ZIP_URL',
    'SKIP_MACOS_GITHUB_ZIP_URL',
    'SKIP_MACOS_ZIP_SHA256',
  ]) {
    const assignment = new RegExp(`^${key}="([^"\\n]+)"$`, 'mu')
    assert.equal(host.match(assignment)?.[1], full.match(assignment)?.[1], key)
    assert.ok(host.match(assignment), `${key} must remain explicit`)
  }
  assert.doesNotMatch(host, /ANDROID_NDK|SWIFT_ANDROID_SDK|resolve-mise|mise which|sdk install/u)
  assert.doesNotMatch(full, /host.only/u)
  const action = await readFile(
    new URL('.github/actions/prepare-android-archives/action.yml', repository),
    'utf8',
  )
  assert.match(action, /bash swift-clients\/apps\/android\/tooling\/materialize-skip-host\.sh/u)
})
